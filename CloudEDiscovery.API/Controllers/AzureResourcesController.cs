using Azure;
using Azure.Core;
using Azure.Identity;
using Microsoft.AspNetCore.Mvc;
using System.Net.Http.Headers;
using System.Text.Json;
using Azure.ResourceManager;
using Azure.ResourceManager.Compute;
using Azure.ResourceManager.Compute.Models;

namespace CloudEDiscovery.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class AzureResourcesController : ControllerBase
    {
        private readonly HttpClient _httpClient;

        public AzureResourcesController(IHttpClientFactory httpClientFactory)
        {
            _httpClient = httpClientFactory.CreateClient();
        }

       
        [HttpGet("resource-groups")]
        public async Task<IActionResult> GetResourceGroups(
            [FromQuery] string tenantId,
            [FromQuery] string clientId,
            [FromQuery] string clientSecret,
            [FromQuery] string subscriptionId)
        {
            try
            {
                var token = await GetAccessToken(tenantId, clientId, clientSecret);

                var request = new HttpRequestMessage(
                    HttpMethod.Get,
                    $"https://management.azure.com/subscriptions/{subscriptionId}/resourcegroups?api-version=2021-04-01");

                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

                var response = await _httpClient.SendAsync(request);
                response.EnsureSuccessStatusCode();

                var content = await response.Content.ReadAsStringAsync();
                var json = JsonDocument.Parse(content);
                return Ok(json);
            }
            catch (Exception ex)
            {
                return StatusCode(500, ex.Message);
            }
        }

        [HttpGet("resource-groups/{resourceGroupName}/vmsdetails")]
        public async Task<IActionResult> GetVirtualMachinesWithDetails(
            [FromQuery] string tenantId,
            [FromQuery] string clientId,
            [FromQuery] string clientSecret,
            [FromQuery] string subscriptionId,
            [FromRoute] string resourceGroupName)
        {
            try
            {
                var token = await GetAccessToken(tenantId, clientId, clientSecret);

                var listRequest = new HttpRequestMessage(
                    HttpMethod.Get,
                    $"https://management.azure.com/subscriptions/{subscriptionId}/resourceGroups/{resourceGroupName}/providers/Microsoft.Compute/virtualMachines?api-version=2025-04-01");

                listRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                var listResponse = await _httpClient.SendAsync(listRequest);
                listResponse.EnsureSuccessStatusCode();

                var listJson = JsonDocument.Parse(await listResponse.Content.ReadAsStringAsync());
                var finalList = new List<object>();

                if (listJson.RootElement.GetProperty("value").GetArrayLength() == 0)
                {
                    return Ok(new { value = finalList });
                }

                string location = listJson.RootElement.GetProperty("value")[0].GetProperty("location").GetString();

                var sizeRequest = new HttpRequestMessage(
                    HttpMethod.Get,
                    $"https://management.azure.com/subscriptions/{subscriptionId}/providers/Microsoft.Compute/locations/{location}/vmSizes?api-version=2025-04-01");

                sizeRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                var sizeResponse = await _httpClient.SendAsync(sizeRequest);
                sizeResponse.EnsureSuccessStatusCode();

                var sizeJson = JsonDocument.Parse(await sizeResponse.Content.ReadAsStringAsync()).RootElement;

                var sizeMap = sizeJson.GetProperty("value")
                    .EnumerateArray()
                    .ToDictionary(
                        x => x.GetProperty("name").GetString(),
                        x => new
                        {
                            cores = x.GetProperty("numberOfCores").GetInt32(),
                            memory = x.GetProperty("memoryInMB").GetInt32()
                        });

                foreach (var vm in listJson.RootElement.GetProperty("value").EnumerateArray())
                {
                    string vmName = vm.GetProperty("name").GetString();
                    string vmId = vm.GetProperty("id").GetString();
                    location = vm.GetProperty("location").GetString();

                    var vmDetailRequest = new HttpRequestMessage(
                        HttpMethod.Get,
                        $"https://management.azure.com/subscriptions/{subscriptionId}/resourceGroups/{resourceGroupName}/providers/Microsoft.Compute/virtualMachines/{vmName}?api-version=2025-04-01");

                    vmDetailRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                    var vmDetailResponse = await _httpClient.SendAsync(vmDetailRequest);
                    vmDetailResponse.EnsureSuccessStatusCode();

                    var vmDetailJson = JsonDocument.Parse(await vmDetailResponse.Content.ReadAsStringAsync()).RootElement;

                    string size = vmDetailJson.GetProperty("properties")
                                              .GetProperty("hardwareProfile")
                                              .GetProperty("vmSize")
                                              .GetString();

                    string networkProfileId = vmDetailJson.GetProperty("properties")
                                                           .GetProperty("networkProfile")
                                                           .GetProperty("networkInterfaces")[0]
                                                           .GetProperty("id")
                                                           .GetString();

                    int faultDomain = -1;
                    int updateDomain = -1;

                    
                    var instanceViewRequest = new HttpRequestMessage(
                        HttpMethod.Get,
                        $"https://management.azure.com/subscriptions/{subscriptionId}/resourceGroups/{resourceGroupName}/providers/Microsoft.Compute/virtualMachines/{vmName}/instanceView?api-version=2025-04-01");

                    instanceViewRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                    var instanceViewResponse = await _httpClient.SendAsync(instanceViewRequest);
                    if (instanceViewResponse.IsSuccessStatusCode)
                    {
                        var instanceViewJson = JsonDocument.Parse(await instanceViewResponse.Content.ReadAsStringAsync()).RootElement;

                        if (instanceViewJson.TryGetProperty("platformFaultDomain", out var fd))
                            faultDomain = fd.GetInt32();
                        if (instanceViewJson.TryGetProperty("platformUpdateDomain", out var ud))
                            updateDomain = ud.GetInt32();
                    }

                  
                    var nicRequest = new HttpRequestMessage(
                        HttpMethod.Get,
                        $"https://management.azure.com{networkProfileId}?api-version=2025-03-01");

                    nicRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                    var nicResponse = await _httpClient.SendAsync(nicRequest);
                    nicResponse.EnsureSuccessStatusCode();
                    var nicJson = JsonDocument.Parse(await nicResponse.Content.ReadAsStringAsync()).RootElement;

                    int cpuCores = sizeMap.ContainsKey(size) ? sizeMap[size].cores : 0;
                    int memoryMb = sizeMap.ContainsKey(size) ? sizeMap[size].memory : 0;

                    finalList.Add(new
                    {
                        vmName = vmName,
                        vmId = vmId,
                        size = size,
                        faultDomain = faultDomain,
                        updateDomain = updateDomain,
                        networkProfileId = networkProfileId,
                        cpuCores = cpuCores,
                        memoryMb = memoryMb  
                    });

                }

                return Ok(new { value = finalList });
            }
            catch (Exception ex)
            {
                return StatusCode(500, ex.Message);
            }
        }

        //[HttpGet("vm-drives")]
        //public async Task<IActionResult> GetVmDriveDetails(
        //    [FromQuery] string tenantId,
        //    [FromQuery] string clientId,
        //    [FromQuery] string clientSecret,
        //    [FromQuery] string subscriptionId,
        //    [FromQuery] string resourceGroupName,
        //    [FromQuery] string vmName)
        //{
        //    try
        //    {
        //        if (string.IsNullOrEmpty(resourceGroupName) || string.IsNullOrEmpty(vmName))
        //        {
        //            return BadRequest("Both resourceGroupName and vmName are required parameters");
        //        }

        //        var credential = new ClientSecretCredential(tenantId, clientId, clientSecret);
        //        var armClient = new ArmClient(credential);
        //        var subscription = armClient.GetSubscriptionResource(new ResourceIdentifier($"/subscriptions/{subscriptionId}"));

        //        try
        //        {
        //            var rg = await subscription.GetResourceGroupAsync(resourceGroupName);
        //            var vmResource = await rg.Value.GetVirtualMachineAsync(vmName);
        //            var vm = vmResource.Value;
        //            var osType = vm.Data.StorageProfile.OSDisk.OSType.ToString();

        //            string script = @"
        //    $drives = Get-PSDrive -PSProvider 'FileSystem' | 
        //        Select-Object Name, Free, Used, @{Name='Total';Expression={$_.Used + $_.Free}}

        //    $driveList = foreach ($d in $drives) {
        //        [PSCustomObject]@{
        //            Drive = $d.Name
        //            TotalGB = [Math]::Round($d.Total / 1GB, 2)
        //            FreeGB = [Math]::Round($d.Free / 1GB, 2)
        //        }
        //    }

        //    $software = Get-ItemProperty HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\* |
        //        Select-Object DisplayName, DisplayVersion, Publisher

        //    [PSCustomObject]@{
        //        Drives = $driveList
        //        Software = $software
        //    } | ConvertTo-Json -Depth 5
        //    ";

        //            var runCommand = new RunCommandInput("RunPowerShellScript")
        //            {
        //                Script = { script }
        //            };

        //            var result = await vm.RunCommandAsync(WaitUntil.Completed, runCommand);
        //            string output = result.Value.Value.FirstOrDefault()?.Message ?? "{}";

        //            var parsed = System.Text.Json.JsonSerializer.Deserialize<JsonElement>(output);

        //            var drives = parsed.GetProperty("Drives");
        //            var software = parsed.GetProperty("Software");

        //            var response = new
        //            {
        //                VMName = vmName,
        //                ResourceGroup = resourceGroupName,
        //                OSType = osType,
        //                Location = vm.Data.Location,
        //                drivesCount = drives.GetArrayLength(),
        //                softwareCount = software.GetArrayLength(),
        //                drives = drives,
        //                software = software,
        //            };

        //            return Ok(response);
        //        }
        //        catch (RequestFailedException ex) when (ex.Status == 404)
        //        {
        //            return NotFound($"VM '{vmName}' not found in resource group '{resourceGroupName}'");
        //        }
        //    }
        //    catch (Exception ex)
        //    {
        //        return StatusCode(500, $"Error fetching VM drives: {ex.Message}");
        //    }
        //}

        [HttpGet("vm-drives")]
        public async Task<IActionResult> GetVmDriveDetails(
             [FromQuery] string tenantId,
             [FromQuery] string clientId,
             [FromQuery] string clientSecret,
             [FromQuery] string subscriptionId,
             [FromQuery] string resourceGroupName,
             [FromQuery] string vmName)
        {
            try
            {
                if (string.IsNullOrEmpty(resourceGroupName) || string.IsNullOrEmpty(vmName))
                {
                    return BadRequest("Both resourceGroupName and vmName are required parameters");
                }

                var credential = new ClientSecretCredential(tenantId, clientId, clientSecret);
                var armClient = new ArmClient(credential);
                var subscription = armClient.GetSubscriptionResource(new ResourceIdentifier($"/subscriptions/{subscriptionId}"));

                try
                {
                    var rg = await subscription.GetResourceGroupAsync(resourceGroupName);
                    var vmResource = await rg.Value.GetVirtualMachineAsync(vmName);
                    var vm = vmResource.Value;
                    var osType = vm.Data.StorageProfile.OSDisk.OSType.ToString();
                    var isWindows = osType.Equals("Windows", StringComparison.OrdinalIgnoreCase);

                    string script, commandId;

                    if (isWindows)
                    {
                        commandId = "RunPowerShellScript";
                        script = @"
                        $drives = Get-PSDrive -PSProvider 'FileSystem' | 
                            Select-Object Name, Free, Used, @{Name='Total';Expression={$_.Used + $_.Free}}

                        $driveList = foreach ($d in $drives) {
                            [PSCustomObject]@{
                                Drive = $d.Name
                                TotalGB = [Math]::Round($d.Total / 1GB, 2)
                                FreeGB = [Math]::Round($d.Free / 1GB, 2)
                            }
                        }

                        $software = Get-ItemProperty HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\* |
                            Select-Object DisplayName, DisplayVersion, Publisher

                        [PSCustomObject]@{
                            Drives = $driveList
                            Software = $software
                        } | ConvertTo-Json -Depth 5
                        ";
                    }
                    else
                    {
                     commandId = "RunShellScript";
                     script = @"#!/bin/bash
                echo '===JSON_START==='
                df -h | awk '
                NR==1 {next}
                {
                    if (NR>2) printf "",\n""
                    printf ""  {\""filesystem\"": \""%s\"", \""size\"": \""%s\"", \""used\"": \""%s\"", \""available\"": \""%s\"", \""use_percent\"": \""%s\"", \""mounted_on\"": \""%s\""}"", $1, $2, $3, $4, $5, $6
                }' | awk 'BEGIN {print ""[""} {print} END {print ""]""}'
                echo '===JSON_END==='";
                     }




                    var runCommand = new RunCommandInput(commandId)
                    {
                        Script = { script }
                    };

                    var result = await vm.RunCommandAsync(WaitUntil.Completed, runCommand);
                    string output = result.Value.Value.FirstOrDefault()?.Message ?? "[]";

                    
                    string ExtractJson(string rawOutput)
                    {
                        var startIndex = rawOutput.IndexOf("===JSON_START===");
                        var endIndex = rawOutput.IndexOf("===JSON_END===");

                        if (startIndex >= 0 && endIndex > startIndex)
                        {
                            startIndex += "===JSON_START===".Length;
                            return rawOutput.Substring(startIndex, endIndex - startIndex).Trim();
                        }
                        return "[]";
                    }

                    string jsonContent = ExtractJson(output);

                    if (string.IsNullOrWhiteSpace(jsonContent))
                    {
                        jsonContent = "[]";
                    }

                    var drives = System.Text.Json.JsonSerializer.Deserialize<JsonElement>(jsonContent);

                    var response = new
                    {
                        VMName = vmName,
                        ResourceGroup = resourceGroupName,
                        OSType = osType,
                        Location = vm.Data.Location,
                        drivesCount = drives.GetArrayLength(),
                        drives = drives
                    };

                    return Ok(response);
                }
                catch (RequestFailedException ex) when (ex.Status == 404)
                {
                    return NotFound($"VM '{vmName}' not found in resource group '{resourceGroupName}'");
                }
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Error fetching VM drives: {ex.Message}");
            }
        }
        private async Task<string> GetAccessToken(string tenantId, string clientId, string clientSecret)
        {
            var credential = new ClientSecretCredential(tenantId, clientId, clientSecret);
            var tokenRequest = new TokenRequestContext(new[] { "https://management.azure.com/.default" });
            var token = await credential.GetTokenAsync(tokenRequest);
            return token.Token;
        }
    }
}