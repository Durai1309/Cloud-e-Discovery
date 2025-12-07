using Microsoft.AspNetCore.Mvc;
using Renci.SshNet;
using System.Management.Automation;
using System.Management.Automation.Runspaces;
using System.Net.Http;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;

namespace AwsRawApi.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class Ec2RawController : ControllerBase
    {
        private readonly ILogger<Ec2RawController> _logger;
        private readonly HttpClient _httpClient;

        public Ec2RawController(ILogger<Ec2RawController> logger, IHttpClientFactory httpClientFactory)
        {
            _logger = logger;
            _httpClient = httpClientFactory.CreateClient("AwsApi");
        }


        [HttpGet("regions-with-vms")]
        public async Task<IActionResult> GetRegionsWithVms([FromQuery] string accessKey, [FromQuery] string secretKey)
        {
            if (string.IsNullOrEmpty(accessKey) || string.IsNullOrEmpty(secretKey))
                return BadRequest("Please provide accessKey and secretKey");

            try
            {
                var allRegions = await GetRegionsAsync(accessKey, secretKey);
                var regionsWithVms = new List<string>();

                foreach (var region in allRegions)
                {
                    try
                    {
                        var instances = await GetInstancesForRegion(accessKey, secretKey, region);
                        if (instances.Count > 0)
                            regionsWithVms.Add(region);
                    }
                    catch
                    {
                        continue;
                    }
                }

                return Ok(regionsWithVms);
            }
            catch (TaskCanceledException ex)
            {
                return StatusCode(504, $"Request timed out after 5 minutes: {ex.Message}");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching regions with VMs");
                return StatusCode(500, new { error = ex.Message });
            }
        }

        [HttpGet("instances/{region}")]
        public async Task<IActionResult> GetInstancesByRegion(string region, [FromQuery] string accessKey, [FromQuery] string secretKey)
        {
            if (string.IsNullOrEmpty(accessKey) || string.IsNullOrEmpty(secretKey))
                return BadRequest("Please provide accessKey and secretKey");

            try
            {
                var instances = await GetInstancesForRegion(accessKey, secretKey, region);
                return Ok(new { region, instances, count = instances.Count });
            }
            catch (TaskCanceledException ex)
            {
                return StatusCode(504, $"Request timed out after 5 minutes: {ex.Message}");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching instances for region {Region}", region);
                return StatusCode(500, new { error = ex.Message, region });
            }
        }

      
        [HttpGet("system-info-ssh")]
        public async Task<IActionResult> GetSystemInfoSsh([FromQuery] string ip, [FromQuery] string username, [FromQuery] string password)
        {
            if (string.IsNullOrEmpty(ip) || string.IsNullOrEmpty(username) || string.IsNullOrEmpty(password))
                return BadRequest("Please provide IP, username, and password");

            try
            {
                using var client = new SshClient(ip, 22, username, password);
                client.ConnectionInfo.Timeout = TimeSpan.FromSeconds(30);
                client.Connect();

                if (!client.IsConnected)
                    return StatusCode(500, new { error = "Failed to connect via SSH" });

        
                string osType = "unknown";
                try
                {
                    var unameCmd = client.CreateCommand("uname");
                    osType = unameCmd.Execute().Trim().ToLower();
                }
                catch
                {
                    osType = "windows";
                }


                if (osType.Contains("linux"))
                {
                    var results = new
                    {
                        connection = "SSH:22",
                        software = new List<Dictionary<string, object>>(),
                        drives = new List<Dictionary<string, object>>(),
                        errors = new List<string>()
                    };

                    try
                    {
                        var softwareCmd = client.CreateCommand("dpkg -l 2>/dev/null || rpm -qa --qf '%{NAME} %{VERSION}\\n' 2>/dev/null");
                        var softwareResult = softwareCmd.Execute();

                        if (!string.IsNullOrWhiteSpace(softwareResult))
                        {
                            var lines = softwareResult.Split('\n', StringSplitOptions.RemoveEmptyEntries);
                            foreach (var line in lines)
                            {
                                var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                                if (parts.Length >= 2)
                                {
                                    results.software.Add(new Dictionary<string, object>
                                    {
                                        ["DisplayName"] = parts[0],
                                        ["DisplayVersion"] = parts[1]
                                    });
                                }
                            }
                        }

                        var driveCmd = client.CreateCommand("df -h --output=source,fstype,size,used,avail,pcent,target");
                        var driveResult = driveCmd.Execute();

                        if (!string.IsNullOrWhiteSpace(driveResult))
                        {
                            var lines = driveResult.Split('\n', StringSplitOptions.RemoveEmptyEntries).Skip(1);
                            foreach (var line in lines)
                            {
                                var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                                if (parts.Length >= 7)
                                {
                                    results.drives.Add(new Dictionary<string, object>
                                    {
                                        ["Device"] = parts[0],
                                        ["Type"] = parts[1],
                                        ["Size"] = parts[2],
                                        ["Used"] = parts[3],
                                        ["Available"] = parts[4],
                                        ["Use%"] = parts[5],
                                        ["MountPoint"] = parts[6]
                                    });
                                }
                            }
                        }
                    }
                    catch (TaskCanceledException ex)
                    {
                        return StatusCode(504, $"Request timed out after 5 minutes: {ex.Message}");
                    }
                    catch (Exception ex)
                    {
                        results.errors.Add(ex.Message);
                    }

                    client.Disconnect();

                    return Ok(new
                    {
                        softwareCount = results.software.Count,
                        drivesCount = results.drives.Count,
                        software = results.software,
                        drives = results.drives
                    });
                }

                string EncodePowerShellCommand(string command)
                {
                    var bytes = Encoding.Unicode.GetBytes(command);
                    return Convert.ToBase64String(bytes);
                }

                var resultsWin = new
                {
                    connection = "SSH:22",
                    software = new List<Dictionary<string, object>>(),
                    drives = new List<Dictionary<string, object>>(),
                    errors = new List<string>(),
                    debugInfo = new Dictionary<string, string>()
                };

                try
                {
                    string softwareScript = @"
                                        Get-ItemProperty 'HKLM:\Software\Wow6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*', 
                                                         'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*' | 
                                        Where-Object { $_.DisplayName -ne $null } | 
                                        Select-Object DisplayName, DisplayVersion, Publisher, InstallDate | 
                                        ConvertTo-Json -Depth 2";

                    string getSoftwareCmd = $"powershell -EncodedCommand {EncodePowerShellCommand(softwareScript)}";

                    var softwareCmd = client.CreateCommand(getSoftwareCmd);
                    softwareCmd.Execute();

                    var softwareResult = softwareCmd.Result;
                    var softwareError = softwareCmd.Error;

                    resultsWin.debugInfo.Add("softwareResultLength", softwareResult?.Length.ToString() ?? "null");
                    resultsWin.debugInfo.Add("softwareError", softwareError ?? "null");

                    if (!string.IsNullOrWhiteSpace(softwareResult) && softwareResult.Trim() != "[]")
                    {
                        try
                        {
                            var softwareList = JsonSerializer.Deserialize<List<Dictionary<string, object>>>(softwareResult);
                            if (softwareList != null)
                                resultsWin.software.AddRange(softwareList);
                        }
                        catch (JsonException jsonEx)
                        {
                            resultsWin.errors.Add($"Software JSON parse error: {jsonEx.Message}");
                            try
                            {
                                var single = JsonSerializer.Deserialize<Dictionary<string, object>>(softwareResult);
                                if (single != null)
                                    resultsWin.software.Add(single);
                            }
                            catch
                            {
                                resultsWin.errors.Add("Software data format unrecognized");
                            }
                        }
                    }
                }
                catch (Exception softwareEx)
                {
                    resultsWin.errors.Add($"Software command failed: {softwareEx.Message}");
                }

                try
                {
                    string drivesScript = @"
                            $ErrorActionPreference = 'Stop'
                            $ProgressPreference = 'SilentlyContinue'

                            try {
                                $drives = Get-PSDrive -PSProvider FileSystem | Where-Object { $_.Name -in 'C','D' }
                                $result = @()

                                foreach ($drive in $drives) {
                                    $path = $drive.Root
                                    if (Test-Path $path) {
                                        $items = Get-ChildItem -Path $path -ErrorAction SilentlyContinue | 
                                                Select-Object Name, FullName, 
                                                            @{Name='IsDirectory';Expression={$_.PSIsContainer}},
                                                            Length,
                                                            @{Name='LastWriteTime';Expression={$_.LastWriteTime.ToString('yyyy-MM-dd HH:mm:ss')}} | 
                                                Select-Object -First 50
                                        $result += [PSCustomObject]@{
                                            Drive = $drive.Name
                                            Root = $drive.Root
                                            Items = $items
                                        }
                                    }
                                }

                                if ($result.Count -eq 0) {
                                    '[]'
                                } else {
                                    $result | ConvertTo-Json -Depth 3 -Compress
                                }
                            } catch {
                                '[]'
                            }";

                    string getDrivesCmd = $"powershell -EncodedCommand {EncodePowerShellCommand(drivesScript)}";

                    var driveCmd = client.CreateCommand(getDrivesCmd);
                    driveCmd.Execute();

                    var driveResult = driveCmd.Result;
                    var driveError = driveCmd.Error;

                    resultsWin.debugInfo.Add("driveResultLength", driveResult?.Length.ToString() ?? "null");
                    resultsWin.debugInfo.Add("driveError", driveError ?? "null");
                    resultsWin.debugInfo.Add("driveResultPreview", driveResult?.Substring(0, Math.Min(100, driveResult.Length)) ?? "null");

                    if (!string.IsNullOrWhiteSpace(driveResult) && driveResult.Trim() != "[]")
                    {
                        try
                        {
                            var driveList = JsonSerializer.Deserialize<List<Dictionary<string, object>>>(driveResult);
                            if (driveList != null)
                            {
                                resultsWin.drives.AddRange(driveList);
                            }
                        }
                        catch (JsonException)
                        {
                            try
                            {
                                var singleDrive = JsonSerializer.Deserialize<Dictionary<string, object>>(driveResult);
                                if (singleDrive != null)
                                {
                                    resultsWin.drives.Add(singleDrive);
                                }
                            }
                            catch (JsonException jsonEx2)
                            {
                                resultsWin.errors.Add($"Drives JSON parse error (both array and object failed): {jsonEx2.Message}");
                                if (driveResult.Contains("Drive") && driveResult.Contains("Items"))
                                {
                                    resultsWin.errors.Add("Drive data appears to be present but in unexpected format");
                                }
                            }
                        }
                    }
                }
                catch (Exception driveEx)
                {
                    resultsWin.errors.Add($"Drives command failed: {driveEx.Message}");
                }

                client.Disconnect();

                foreach (var drive in resultsWin.drives)
                {
                    if (drive.TryGetValue("Items", out var itemsObj))
                    {
                        try
                        {
                            var itemsJson = JsonSerializer.Serialize(itemsObj);
                            var itemList = JsonSerializer.Deserialize<List<Dictionary<string, object>>>(itemsJson);
                            if (itemList != null)
                            {
                                foreach (var item in itemList)
                                {
                                    item.Remove("IsDirectory");
                                    item.Remove("Length");
                                    item.Remove("LastWriteTime");
                                }
                                drive["Items"] = itemList;
                            }
                        }
                        catch { }
                    }
                }

                return Ok(new
                {
                    softwareCount = resultsWin.software.Count,
                    drivesCount = resultsWin.drives.Count,
                    software = resultsWin.software,
                    drives = resultsWin.drives
                });
            }
            catch (TaskCanceledException ex)
            {
                return StatusCode(504, $"Request timed out after 5 minutes: {ex.Message}");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching system info for {IP}", ip);
                return StatusCode(500, new { error = ex.Message });
            }
        }

        private async Task<List<string>> GetRegionsAsync(string accessKey, string secretKey)
        {
            string service = "ec2";
            string region = "us-east-1";
            string host = $"ec2.{region}.amazonaws.com";
            string endpoint = $"https://{host}";
            string query = "Action=DescribeRegions&Version=2016-11-15";
            string url = $"{endpoint}/?{query}";

            var request = new HttpRequestMessage(HttpMethod.Get, url);
            SignRequest(request, query, accessKey, secretKey, region, service, host);

            using var client = new HttpClient();
            var response = await client.SendAsync(request);
            var content = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
                throw new Exception($"Failed to get regions: {response.StatusCode} - {content}");

            var regions = new List<string>();
            var xml = XDocument.Parse(content);
            var ns = xml.Root.GetDefaultNamespace();

            foreach (var item in xml.Descendants(ns + "item"))
            {
                var regionName = item.Element(ns + "regionName")?.Value;
                if (!string.IsNullOrEmpty(regionName))
                    regions.Add(regionName);
            }

            return regions;
        }

        private async Task<List<Dictionary<string, object>>> GetInstancesForRegion(string accessKey, string secretKey, string region)
        {
            string service = "ec2";
            string host = $"ec2.{region}.amazonaws.com";
            string endpoint = $"https://{host}";
            string query = "Action=DescribeInstances&Version=2016-11-15";
            string url = $"{endpoint}/?{query}";

            var request = new HttpRequestMessage(HttpMethod.Get, url);
            SignRequest(request, query, accessKey, secretKey, region, service, host);

            using var client = new HttpClient();
            var response = await client.SendAsync(request);
            var content = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
                throw new Exception($"AWS API error: {response.StatusCode} - {content}");

            return ParseInstancesXml(content);
        }

        private List<Dictionary<string, object>> ParseInstancesXml(string xmlString)
        {
            var instances = new List<Dictionary<string, object>>();

            try
            {
                var doc = XDocument.Parse(xmlString);
                var ns = doc.Root.GetDefaultNamespace();

                var reservationItems = doc.Descendants(ns + "reservationSet").Descendants(ns + "item");

                foreach (var reservation in reservationItems)
                {
                    var instanceItems = reservation.Descendants(ns + "instancesSet").Descendants(ns + "item");

                    foreach (var instance in instanceItems)
                    {
                        var instanceDict = new Dictionary<string, object>
                        {
                            ["instanceId"] = instance.Element(ns + "instanceId")?.Value ?? "",
                            ["instanceType"] = instance.Element(ns + "instanceType")?.Value ?? "",
                            ["imageId"] = instance.Element(ns + "imageId")?.Value ?? "",
                            ["state"] = instance.Element(ns + "instanceState")?.Element(ns + "name")?.Value ?? "",
                            ["launchTime"] = instance.Element(ns + "launchTime")?.Value ?? "",
                            ["availabilityZone"] = instance.Element(ns + "placement")?.Element(ns + "availabilityZone")?.Value ?? "",
                            ["privateIp"] = instance.Element(ns + "privateIpAddress")?.Value ?? "",
                            ["publicIp"] = instance.Element(ns + "ipAddress")?.Value ?? "",
                            ["platform"] = instance.Element(ns + "platform")?.Value ?? "linux"
                        };

                        if (!string.IsNullOrWhiteSpace(instanceDict["instanceId"].ToString()))
                            instances.Add(instanceDict);
                    }
                }
            }
            catch (Exception ex)
            {
                throw new Exception($"Failed to parse XML: {ex.Message}");
            }

            return instances;
        }

        private void SignRequest(HttpRequestMessage request, string query, string accessKey, string secretKey, string region, string service, string host)
        {
            var t = DateTime.UtcNow;
            string amzDate = t.ToString("yyyyMMddTHHmmssZ");
            string dateStamp = t.ToString("yyyyMMdd");
            string canonicalUri = "/";

            string canonicalQueryString = string.Join("&",
                query.Split('&')
                     .Select(p => p.Split('='))
                     .Select(kv => $"{Uri.EscapeDataString(kv[0])}={Uri.EscapeDataString(kv[1])}")
                     .OrderBy(p => p)
            );

            string canonicalHeaders = $"host:{host}\n" + $"x-amz-date:{amzDate}\n";
            string signedHeaders = "host;x-amz-date";
            string payloadHash = Hash("");

            string canonicalRequest =
                "GET\n" +
                canonicalUri + "\n" +
                canonicalQueryString + "\n" +
                canonicalHeaders + "\n" +
                signedHeaders + "\n" +
                payloadHash;

            string algorithm = "AWS4-HMAC-SHA256";
            string credentialScope = $"{dateStamp}/{region}/{service}/aws4_request";

            string stringToSign =
                algorithm + "\n" +
                amzDate + "\n" +
                credentialScope + "\n" +
                Hash(canonicalRequest);

            byte[] signingKey = GetSignatureKey(secretKey, dateStamp, region, service);
            string signature = ToHexString(HmacSHA256(stringToSign, signingKey));

            string authorizationHeader =
                $"{algorithm} Credential={accessKey}/{credentialScope}, SignedHeaders={signedHeaders}, Signature={signature}";

            request.Headers.TryAddWithoutValidation("x-amz-date", amzDate);
            request.Headers.TryAddWithoutValidation("Authorization", authorizationHeader);
        }

        private static string Hash(string data)
        {
            using var sha256 = SHA256.Create();
            var bytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(data));
            return ToHexString(bytes);
        }

        private static byte[] HmacSHA256(string data, byte[] key)
        {
            using var hmac = new HMACSHA256(key);
            return hmac.ComputeHash(Encoding.UTF8.GetBytes(data));
        }

        private static byte[] GetSignatureKey(string key, string dateStamp, string regionName, string serviceName)
        {
            byte[] kDate = HmacSHA256(dateStamp, Encoding.UTF8.GetBytes("AWS4" + key));
            byte[] kRegion = HmacSHA256(regionName, kDate);
            byte[] kService = HmacSHA256(serviceName, kRegion);
            byte[] kSigning = HmacSHA256("aws4_request", kService);
            return kSigning;
        }

        private static string ToHexString(byte[] bytes) =>
            string.Concat(bytes.Select(b => b.ToString("x2")));
    }
}
