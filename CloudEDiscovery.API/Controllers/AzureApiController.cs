using Azure;
using Azure.Core;
using Azure.Identity;
using Azure.ResourceManager;
using Azure.ResourceManager.Compute;
using Azure.ResourceManager.Compute.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Graph;
using System.Net.Http.Headers;
using System.Text.Json;

namespace CloudEDiscovery.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class AzureApiController : ControllerBase
    {
        private readonly HttpClient _httpClient;
        private readonly ILogger<AzureApiController> _logger;


        public AzureApiController(IHttpClientFactory httpClientFactory, ILogger<AzureApiController> logger)
        {
            _httpClient = httpClientFactory.CreateClient();
            _httpClient = httpClientFactory.CreateClient("AzureApi");
            _logger = logger;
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
            catch (TaskCanceledException ex)
            {
                return StatusCode(504, $"Request timed out after 5 minutes: {ex.Message}");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching resource groups for subscription {SubscriptionId}", subscriptionId);
                return StatusCode(500, ex.Message);
            }
        }


        //resource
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
            catch (TaskCanceledException ex)
            {
                return StatusCode(504, $"Request timed out after 5 minutes: {ex.Message}");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching VMs for resource group {ResourceGroup}", resourceGroupName);
                return StatusCode(500, ex.Message);
            }
        }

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

                    string script = @"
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

                    var runCommand = new RunCommandInput("RunPowerShellScript")
                    {
                        Script = { script }
                    };

                    var result = await vm.RunCommandAsync(WaitUntil.Completed, runCommand);
                    string output = result.Value.Value.FirstOrDefault()?.Message ?? "{}";

                    var parsed = System.Text.Json.JsonSerializer.Deserialize<JsonElement>(output);

                    var drives = parsed.GetProperty("Drives");
                    var software = parsed.GetProperty("Software");

                    var response = new
                    {
                        VMName = vmName,
                        ResourceGroup = resourceGroupName,
                        OSType = osType,
                        Location = vm.Data.Location,
                        drivesCount = drives.GetArrayLength(),
                        softwareCount = software.GetArrayLength(),
                        drives = drives,
                        software = software,
                    };

                    return Ok(response);
                }
                catch (RequestFailedException ex) when (ex.Status == 404)
                {
                    return NotFound($"VM '{vmName}' not found in resource group '{resourceGroupName}'");
                }
            }
            catch (TaskCanceledException ex)
            {
                return StatusCode(504, $"Request timed out after 5 minutes: {ex.Message}");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching VM drives for {VMName}", vmName);
                return StatusCode(500, $"Error fetching VM drives: {ex.Message}");
            }
        }


        [HttpGet("vm-roles")]
        public async Task<IActionResult> GetVmRoleAssignments(
          [FromQuery] string tenantId,
          [FromQuery] string clientId,
          [FromQuery] string clientSecret,
          [FromQuery] string subscriptionId,
          [FromQuery] string resourceGroupName,
          [FromQuery] string vmName)
        {
            try
            {

                var graphClient = CreateGraphClient(tenantId, clientId, clientSecret);

                string rootUserObjectId = await GetRootUserObjectId(graphClient);

                if (string.IsNullOrEmpty(rootUserObjectId))
                    return StatusCode(500, "Error: Global Administrator / Company Administrator not found.");

                var token = await GetAccessToken(tenantId, clientId, clientSecret);

                string vmResourceId =
                    $"/subscriptions/{subscriptionId}/resourceGroups/{resourceGroupName}/providers/Microsoft.Compute/virtualMachines/{vmName}";

                var request = new HttpRequestMessage(
                    HttpMethod.Get,
                    $"https://management.azure.com{vmResourceId}/providers/Microsoft.Authorization/roleAssignments?api-version=2022-04-01");

                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                var response = await _httpClient.SendAsync(request);
                response.EnsureSuccessStatusCode();

                var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

                if (!json.TryGetProperty("value", out var rolesArray))
                    return Ok(new List<object>());

                var finalRoles = new List<object>();

                foreach (var role in rolesArray.EnumerateArray())
                {
                    var properties = role.GetProperty("properties");

                    string principalType = properties.GetProperty("principalType").GetString();

                    string principalId = properties.GetProperty("principalId").GetString();

                    if (principalId != rootUserObjectId)
                        continue;

                    string roleDefinitionId = properties.GetProperty("roleDefinitionId").GetString();

                    var roleDefRequest = new HttpRequestMessage(
                        HttpMethod.Get,
                        $"https://management.azure.com{roleDefinitionId}?api-version=2022-04-01");

                    roleDefRequest.Headers.Authorization =
                        new AuthenticationHeaderValue("Bearer", token);

                    var roleDefResponse = await _httpClient.SendAsync(roleDefRequest);
                    roleDefResponse.EnsureSuccessStatusCode();

                    var roleDefJson = JsonDocument.Parse(await roleDefResponse.Content.ReadAsStringAsync()).RootElement;

                    string roleName = roleDefJson.GetProperty("properties")
                                                 .GetProperty("roleName")
                                                 .GetString();

                    finalRoles.Add(new
                    {
                        principalId,
                        roleName,
                        principalType,
                        scope = vmResourceId
                    });
                }

                return Ok(finalRoles);
            }
            catch (TaskCanceledException ex)
            {
                return StatusCode(504, $"Request timed out after 5 minutes: {ex.Message}");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching VM roles for {VMName}", vmName);
                return StatusCode(500, $"Error: {ex.Message}");
            }
        }

        private async Task<string?> GetRootUserObjectId(GraphServiceClient graphClient)
        {
            try
            {
                var roles = await graphClient.DirectoryRoles.GetAsync();

                if (roles?.Value == null || roles.Value.Count == 0)
                    return null;

                var adminRole = roles.Value.FirstOrDefault(r =>
                    r.DisplayName.Equals("Global Administrator", StringComparison.OrdinalIgnoreCase) ||
                    r.DisplayName.Equals("Company Administrator", StringComparison.OrdinalIgnoreCase));

                if (adminRole == null)
                    return null;


                var members = await graphClient.DirectoryRoles[adminRole.Id].Members.GetAsync();

                if (members?.Value == null || members.Value.Count == 0)
                    return null;


                var user = members.Value.FirstOrDefault();

                return user?.Id;
            }
            catch
            {
                return null;
            }
        }

        [HttpGet("vm-managed-identity")]
        public async Task<IActionResult> GetVmManagedIdentity(
    [FromQuery] string tenantId,
    [FromQuery] string clientId,
    [FromQuery] string clientSecret,
    [FromQuery] string subscriptionId,
    [FromQuery] string resourceGroupName,
    [FromQuery] string vmName)
        {
            try
            {
                var token = await GetAccessToken(tenantId, clientId, clientSecret);

                string vmUrl =
                    $"https://management.azure.com/subscriptions/{subscriptionId}" +
                    $"/resourceGroups/{resourceGroupName}" +
                    $"/providers/Microsoft.Compute/virtualMachines/{vmName}?api-version=2024-07-01";

                var request = new HttpRequestMessage(HttpMethod.Get, vmUrl);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                var response = await _httpClient.SendAsync(request);
                response.EnsureSuccessStatusCode();

                var vmJson = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

                JsonElement identity;
                bool hasIdentity = vmJson.TryGetProperty("identity", out identity);

                if (!hasIdentity || identity.ValueKind == JsonValueKind.Null)
                {
                    return Ok(new
                    {
                        vmName,
                        systemAssigned = (object?)null,
                        userAssignedIdentities = (object?)null,
                        hasManagedIdentity = false
                    });
                }

                return Ok(new
                {
                    vmName,
                    systemAssigned = new
                    {
                        principalId = identity.GetProperty("principalId").GetString(),
                        tenantId = identity.GetProperty("tenantId").GetString()
                    },
                    userAssignedIdentities = identity.TryGetProperty("userAssignedIdentities", out var uai),

                    hasManagedIdentity = true
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching VM managed identity for {VMName}", vmName);
                return StatusCode(500, $"Error: {ex.Message}");
            }
        }


        [HttpGet("vm-extensions")]
        public async Task<IActionResult> GetVmExtensions(
            [FromQuery] string tenantId,
            [FromQuery] string clientId,
            [FromQuery] string clientSecret,
            [FromQuery] string subscriptionId,
            [FromQuery] string resourceGroupName,
            [FromQuery] string vmName)
        {
            try
            {
                var token = await GetAccessToken(tenantId, clientId, clientSecret);

                string vmExtensionsUrl =
                    $"https://management.azure.com/subscriptions/{subscriptionId}" +
                    $"/resourceGroups/{resourceGroupName}" +
                    $"/providers/Microsoft.Compute/virtualMachines/{vmName}" +
                    $"/extensions?api-version=2024-07-01";

                var request = new HttpRequestMessage(HttpMethod.Get, vmExtensionsUrl);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                var response = await _httpClient.SendAsync(request);
                response.EnsureSuccessStatusCode();

                var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

                if (!json.TryGetProperty("value", out var extensionsArray))
                    return Ok(new { vmName, extensions = new List<object>() });

                var finalList = new List<object>();

                foreach (var ext in extensionsArray.EnumerateArray())
                {
                    var properties = ext.GetProperty("properties");

                    string name = ext.GetProperty("name").GetString();
                    string publisher = properties.GetProperty("publisher").GetString();
                    string type = properties.GetProperty("type").GetString();
                    string typeHandlerVersion = properties.GetProperty("typeHandlerVersion").GetString();
                    bool autoUpgradeMinorVersion = properties.TryGetProperty("autoUpgradeMinorVersion", out var auto)
                                                    ? auto.GetBoolean()
                                                    : false;

                    object settingsObj = null;
                    if (properties.TryGetProperty("settings", out var settings))
                    {
                        settingsObj = JsonSerializer.Deserialize<object>(settings.GetRawText());
                    }

                    finalList.Add(new
                    {
                        extensionName = name,
                        publisher = publisher,
                        type = type,
                        version = typeHandlerVersion,
                        autoUpgradeMinorVersion = autoUpgradeMinorVersion,
                        settings = settingsObj,
                    });
                }

                return Ok(new
                {
                    vmName,
                    extensions = finalList
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching VM extensions for {VMName}", vmName);
                return StatusCode(500, $"Error: {ex.Message}");
            }
        }

        //resource
        [HttpGet("storage-accounts")]
        public async Task<IActionResult> GetStorageAccounts(
        [FromQuery] string tenantId,
        [FromQuery] string clientId,
        [FromQuery] string clientSecret,
        [FromQuery] string subscriptionId,
        [FromQuery] string resourceGroupName)
        {
            try
            {
                var token = await GetAccessToken(tenantId, clientId, clientSecret);

                string url =
                    $"https://management.azure.com/subscriptions/{subscriptionId}" +
                    $"/resourceGroups/{resourceGroupName}" +
                    $"/providers/Microsoft.Storage/storageAccounts?api-version=2023-01-01";

                var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                var response = await _httpClient.SendAsync(request);
                response.EnsureSuccessStatusCode();

                var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

                // Prepare clean output
                var accounts = new List<object>();

                if (json.TryGetProperty("value", out var items))
                {
                    foreach (var sa in items.EnumerateArray())
                    {
                        string name = sa.GetProperty("name").GetString();
                        string id = sa.GetProperty("id").GetString();
                        string location = sa.GetProperty("location").GetString();

                        var sku = sa.GetProperty("sku").GetProperty("name").GetString();
                        var kind = sa.GetProperty("kind").GetString();

                        accounts.Add(new
                        {
                            storageAccountName = name,
                            storageAccountId = id,
                            location,
                            sku,
                            kind
                        });
                    }
                }

                return Ok(new { value = accounts });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching storage accounts");
                return StatusCode(500, ex.Message);
            }
        }

        [HttpGet("storage-details")]
        public async Task<IActionResult> GetStorageDetails(
        [FromQuery] string tenantId,
        [FromQuery] string clientId,
        [FromQuery] string clientSecret,
        [FromQuery] string subscriptionId,
        [FromQuery] string resourceGroupName,
        [FromQuery] string storageAccountName)
        {
            try
            {
                var token = await GetAccessToken(tenantId, clientId, clientSecret);

                // File Shares API
                string fileShareUrl =
                    $"https://management.azure.com/subscriptions/{subscriptionId}" +
                    $"/resourceGroups/{resourceGroupName}" +
                    $"/providers/Microsoft.Storage/storageAccounts/{storageAccountName}" +
                    $"/fileServices/default/shares?api-version=2023-01-01";

                var req1 = new HttpRequestMessage(HttpMethod.Get, fileShareUrl);
                req1.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                var res1 = await _httpClient.SendAsync(req1);
                var fileSharesJson = JsonDocument.Parse(await res1.Content.ReadAsStringAsync()).RootElement;

                var fileShares = fileSharesJson.GetProperty("value").EnumerateArray().Select(x => new
                {
                    id = x.GetProperty("id").GetString(),
                    name = x.GetProperty("name").GetString(),
                    type = x.GetProperty("type").GetString(),
                    shareQuota = x.GetProperty("properties").TryGetProperty("shareQuota", out var quota)
                            ? quota.GetInt32()
                            : 0
                });

                return Ok(new
                {
                    storageAccountName,
                    fileShares,
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching storage details");
                return StatusCode(500, ex.Message);
            }
        }
        //resource
        [HttpGet("resource-groups/{resourceGroupName}/sql-servers")]
        public async Task<IActionResult> GetSqlServers(
     [FromQuery] string tenantId,
     [FromQuery] string clientId,
     [FromQuery] string clientSecret,
     [FromQuery] string subscriptionId,
     [FromRoute] string resourceGroupName)
        {
            try
            {
                var token = await GetAccessToken(tenantId, clientId, clientSecret);

                string url = $"https://management.azure.com/subscriptions/{subscriptionId}/resourceGroups/{resourceGroupName}/providers/Microsoft.Sql/servers?api-version=2023-05-01-preview";

                var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                var response = await _httpClient.SendAsync(request);
                response.EnsureSuccessStatusCode();

                var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

                var servers = new List<object>();
                if (json.TryGetProperty("value", out var items))
                {
                    foreach (var server in items.EnumerateArray())
                    {
                        var properties = server.GetProperty("properties");

                        servers.Add(new
                        {
                            serverName = server.GetProperty("name").GetString(),
                            serverId = server.GetProperty("id").GetString(),
                            location = server.GetProperty("location").GetString(),
                            fullyQualifiedDomainName = properties.GetProperty("fullyQualifiedDomainName").GetString(),


                            resourceGroup = server.GetProperty("id")
                                .GetString()
                                .Split("/resourceGroups/")[1]
                                .Split("/")[0],

                            administratorLogin = properties.TryGetProperty("administratorLogin", out var adminLogin)
                                                 ? adminLogin.GetString()
                                                 : null,

                            publicNetworkAccess = properties.TryGetProperty("publicNetworkAccess", out var pna)
                                                  ? pna.GetString()
                                                  : null,

                            identityType = server.TryGetProperty("identity", out var identity) &&
                                           identity.TryGetProperty("type", out var typeProp)
                                           ? typeProp.GetString()
                                           : null,

                            tags = server.TryGetProperty("tags", out var tagObj)
                           ? tagObj.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ToString())
                           : null,


                            version = properties.TryGetProperty("version", out var versionProp)
                                      ? versionProp.GetString()
                                      : null,

                            adminGroupLogin = properties.TryGetProperty("administrators", out var adminObj) &&
                                              adminObj.TryGetProperty("login", out var loginObj)
                                              ? loginObj.GetString()
                                              : null
                        });
                    }
                }

                return Ok(new { value = servers });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching SQL servers for resource group {ResourceGroup}", resourceGroupName);
                return StatusCode(500, ex.Message);
            }
        }


        [HttpGet("sql/blob-storage")]
        public async Task<IActionResult> GetSqlBlobStorage(
        [FromQuery] string tenantId,
        [FromQuery] string clientId,
        [FromQuery] string clientSecret,
        [FromQuery] string subscriptionId,
        [FromQuery] string resourceGroupName,
        [FromQuery] string sqlServerName)
        {
            try
            {
                var token = await GetAccessToken(tenantId, clientId, clientSecret);


                string auditingUrl =
                    $"https://management.azure.com/subscriptions/{subscriptionId}" +
                    $"/resourceGroups/{resourceGroupName}" +
                    $"/providers/Microsoft.Sql/servers/{sqlServerName}" +
                    $"/auditingSettings/default?api-version=2021-11-01-preview";

                var req = new HttpRequestMessage(HttpMethod.Get, auditingUrl);
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                var res = await _httpClient.SendAsync(req);
                res.EnsureSuccessStatusCode();

                var json = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement;

                if (!json.TryGetProperty("properties", out var props))
                    return Ok(new { message = "No auditing properties found." });

                string storageEndpoint = props.GetProperty("storageEndpoint").GetString();
                string storageAccount = storageEndpoint.Replace("https://", "").Split('.')[0];



                string listUrl =
                    $"https://management.azure.com/subscriptions/{subscriptionId}" +
                    $"/providers/Microsoft.Storage/storageAccounts?api-version=2023-01-01";

                var listReq = new HttpRequestMessage(HttpMethod.Get, listUrl);
                listReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                var listRes = await _httpClient.SendAsync(listReq);
                listRes.EnsureSuccessStatusCode();

                var listJson = JsonDocument.Parse(await listRes.Content.ReadAsStringAsync()).RootElement;

                string location = "unknown";

                foreach (var item in listJson.GetProperty("value").EnumerateArray())
                {
                    var name = item.GetProperty("name").GetString();

                    if (name.Equals(storageAccount, StringComparison.OrdinalIgnoreCase))
                    {
                        location = item.GetProperty("location").GetString();
                        break;
                    }
                }


                return Ok(new
                {
                    sqlServer = sqlServerName,
                    storageAccountName = storageAccount,
                    location = location,
                    isAuditingEnabled = props.GetProperty("state").GetString() == "Enabled"
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching SQL blob storage details");
                return StatusCode(500, ex.Message);
            }
        }

        [HttpGet("sql-servers/{serverName}/databases")]
        public async Task<IActionResult> GetSqlDatabases(
            [FromQuery] string tenantId,
            [FromQuery] string clientId,
            [FromQuery] string clientSecret,
            [FromQuery] string subscriptionId,
            [FromQuery] string resourceGroupName,
            [FromRoute] string serverName)
        {
            try
            {
                var token = await GetAccessToken(tenantId, clientId, clientSecret);

                string url = $"https://management.azure.com/subscriptions/{subscriptionId}/resourceGroups/{resourceGroupName}/providers/Microsoft.Sql/servers/{serverName}/databases?api-version=2023-05-01-preview";

                var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                var response = await _httpClient.SendAsync(request);
                response.EnsureSuccessStatusCode();

                var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

                var databases = new List<object>();
                if (json.TryGetProperty("value", out var items))
                {
                    foreach (var db in items.EnumerateArray())
                    {
                        var props = db.GetProperty("properties");


                        var sku = db.TryGetProperty("sku", out var skuObj) ? skuObj : default(JsonElement);
                        var tags = db.TryGetProperty("tags", out var tagObj) ? tagObj : default(JsonElement);

                        databases.Add(new
                        {

                            databaseName = db.GetProperty("name").GetString(),
                            databaseId = db.GetProperty("id").GetString(),
                            status = props.TryGetProperty("status", out var st) ? st.GetString() : null,
                            collation = props.TryGetProperty("collation", out var col) ? col.GetString() : null,
                            creationDate = props.TryGetProperty("creationDate", out var cd) ? (object)cd.GetDateTime() : null,

                            minCapacity = props.TryGetProperty("minCapacity", out var minCap) ? (object)minCap.GetDouble() : null,
                            zoneRedundant = props.TryGetProperty("zoneRedundant", out var zr) ? (object)zr.GetBoolean() : null,
                            autoPauseDelay = props.TryGetProperty("autoPauseDelay", out var apd) ? (object)apd.GetInt32() : null,


                            skuName = sku.ValueKind != JsonValueKind.Undefined &&
                                      sku.TryGetProperty("name", out var sn)
                                        ? (object)sn.GetString()
                                        : null,

                            skuCapacity = sku.ValueKind != JsonValueKind.Undefined &&
                                          sku.TryGetProperty("capacity", out var sc)
                                            ? (object)sc.GetInt32()
                                            : null,

                            tags = tags.ValueKind != JsonValueKind.Undefined ? (object)tags : null,

                            fullyQualifiedDomainName =
                                props.TryGetProperty("fullyQualifiedDomainName", out var fqdn)
                                    ? (object)fqdn.GetString()
                                    : null
                        });
                    }
                }

                return Ok(new { value = databases });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching SQL databases for server {ServerName}", serverName);
                return StatusCode(500, ex.Message);
            }
        }

        //resource
        [HttpGet("recovery-vaults")]
        public async Task<IActionResult> GetRecoveryServiceVaults(
           [FromQuery] string tenantId,
           [FromQuery] string clientId,
           [FromQuery] string clientSecret,
           [FromQuery] string subscriptionId,
           [FromQuery] string? resourceGroupName = null)
        {
            try
            {
                var token = await GetAccessToken(tenantId, clientId, clientSecret);

                string url =
                        $"https://management.azure.com/subscriptions/{subscriptionId}" +
                        $"/resourceGroups/{resourceGroupName}" +
                        $"/providers/Microsoft.RecoveryServices/vaults?api-version=2023-02-01";

                var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

                var response = await _httpClient.SendAsync(request);
                response.EnsureSuccessStatusCode();

                var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

                var resultList = new List<object>();

                if (json.TryGetProperty("value", out var vaultsArray))
                {
                    foreach (var vault in vaultsArray.EnumerateArray())
                    {
                        var props = vault.GetProperty("properties");


                        string? softDeleteState =
                            props.TryGetProperty("softDeleteState", out var sds) ?
                            sds.GetString() : null;

                        string? publicNetworkAccess =
                            props.TryGetProperty("publicNetworkAccess", out var pna) ?
                            pna.GetString() : null;


                        var tags = vault.TryGetProperty("tags", out var tagObj)
                            ? tagObj.EnumerateObject().ToDictionary(t => t.Name, t => t.Value.GetString())
                            : null;


                        string enableCreation =
                            props.TryGetProperty("provisioningState", out var prov)
                            && prov.GetString() == "Succeeded"
                            ? "true"
                            : "false";

                        resultList.Add(new
                        {
                            name = vault.GetProperty("name").GetString(),
                            id = vault.GetProperty("id").GetString(),
                            location = vault.GetProperty("location").GetString(),
                            sku = vault.TryGetProperty("sku", out var sku)
                                ? sku.GetProperty("name").GetString()
                                : null,

                            enableRecoveryServiceVaultCreation = enableCreation,
                            softDeleteFeature = softDeleteState,
                            publicNetworkAccess = publicNetworkAccess,
                            recoveryServiceVaultTags = tags
                        });
                    }
                }

                return Ok(new { value = resultList });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching Azure Recovery Services Vaults");
                return StatusCode(500, $"Error: {ex.Message}");
            }
        }

        [HttpGet("backup-policies")]
        public async Task<IActionResult> GetBackupPolicies(
            [FromQuery] string tenantId,
            [FromQuery] string clientId,
            [FromQuery] string clientSecret,
            [FromQuery] string subscriptionId,
            [FromQuery] string resourceGroupName,
            [FromQuery] string vaultName)
        {
            try
            {
                var token = await GetAccessToken(tenantId, clientId, clientSecret);

                string url =
               $"https://management.azure.com/subscriptions/{subscriptionId}" +
               $"/resourceGroups/{resourceGroupName}" +
               $"/providers/Microsoft.RecoveryServices/vaults/{vaultName}" +
               $"/backupPolicies?api-version=2023-02-01";

                var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Authorization =
                    new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

                var response = await _httpClient.SendAsync(request);
                response.EnsureSuccessStatusCode();

                var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

                var policyList = new List<object>();

                if (json.TryGetProperty("value", out var policies))
                {
                    foreach (var policy in policies.EnumerateArray())
                    {
                        var props = policy.GetProperty("properties");
                        var schedule = props.GetProperty("schedulePolicy");


                        JsonElement monthly = default;
                        schedule.TryGetProperty("monthlySchedule", out monthly);
                        JsonElement monthlyWeekly = default;
                        if (monthly.ValueKind != JsonValueKind.Undefined)
                            monthly.TryGetProperty("retentionScheduleWeekly", out monthlyWeekly);

                        JsonElement yearly = default;
                        schedule.TryGetProperty("yearlySchedule", out yearly);
                        JsonElement yearlyWeekly = default;
                        if (yearly.ValueKind != JsonValueKind.Undefined)
                            yearly.TryGetProperty("retentionScheduleWeekly", out yearlyWeekly);


                        string[] yearlyWeeklyWeeks = null;
                        string[] yearlyWeeklyDays = null;
                        if (yearlyWeekly.ValueKind != JsonValueKind.Undefined)
                        {
                            if (yearlyWeekly.TryGetProperty("weeksOfTheMonth", out var yww))
                                yearlyWeeklyWeeks = yww.EnumerateArray().Select(x => x.GetString()).ToArray();
                            if (yearlyWeekly.TryGetProperty("daysOfTheWeek", out var ywd))
                                yearlyWeeklyDays = ywd.EnumerateArray().Select(x => x.GetString()).ToArray();
                        }

                        policyList.Add(new
                        {
                            name = policy.GetProperty("name").GetString(),
                            enablePolicyCreation = props.TryGetProperty("isPolicyEnabled", out var enablePolicy) ? enablePolicy.GetBoolean() : (bool?)null,
                            timeZone = props.TryGetProperty("timeZone", out var tz) ? tz.GetString() : null,
                            scheduleRunType = schedule.TryGetProperty("scheduleRunFrequency", out var freq) ? freq.GetString() : null,

                            enableDailyEnhancedPolicy = schedule.TryGetProperty("dailySchedule", out var daily) && daily.ValueKind != JsonValueKind.Null,
                            dailyScheduleStartTime = daily.TryGetProperty("scheduleRunTimes", out var dailyTimes) && dailyTimes.GetArrayLength() > 0 ? dailyTimes[0].GetString().Split('T')[1] : null,
                            dailyScheduleStartDate = daily.TryGetProperty("scheduleRunTimes", out var dailyDates) && dailyDates.GetArrayLength() > 0 ? dailyDates[0].GetString().Split('T')[0] : null,
                            enableDailyRetention = daily.TryGetProperty("retentionDuration", out var drDaily) && drDaily.ValueKind != JsonValueKind.Null,
                            dailyRetentionInDays = daily.TryGetProperty("retentionDuration", out var dr) ? dr.GetProperty("count").GetInt32() : (int?)null,

                            enableWeeklyRetention = schedule.TryGetProperty("weeklySchedule", out var weekly) && weekly.ValueKind != JsonValueKind.Null,
                            weeklyDays = weekly.TryGetProperty("daysOfTheWeek", out var weekDays) ? weekDays.EnumerateArray().Select(d => d.GetString()).ToArray() : null,
                            weeklyRetentionInWeeks = weekly.TryGetProperty("retentionDuration", out var wr) ? wr.GetProperty("count").GetInt32() : (int?)null,

                            enableMonthlyRetention = monthly.ValueKind != JsonValueKind.Undefined,
                            monthlyRetentionMode = monthly.TryGetProperty("retentionScheduleFormatType", out var monthlyMode) ? monthlyMode.GetString() : null,
                            monthlyDailyDays = monthly.TryGetProperty("retentionScheduleDaily", out var monthlyDaily) && monthlyDaily.TryGetProperty("daysOfTheMonth", out var md) ? md.EnumerateArray().Select(d => new { date = d.GetProperty("date").GetInt32(), isLast = d.GetProperty("isLast").GetBoolean() }).ToArray() : null,
                            monthlyWeeklyWeeks = monthlyWeekly.TryGetProperty("weeksOfTheMonth", out var mw) ? mw.EnumerateArray().Select(x => x.GetString()).ToArray() : null,
                            monthlyWeeklyDays = monthlyWeekly.TryGetProperty("daysOfTheWeek", out var mwDays) ? mwDays.EnumerateArray().Select(d => d.GetString()).ToArray() : null,
                            monthlyRetentionInMonths = monthly.TryGetProperty("retentionDuration", out var mr) ? mr.GetProperty("count").GetInt32() : (int?)null,

                            enableYearlyRetention = yearly.ValueKind != JsonValueKind.Undefined,
                            yearlyRetentionMode = yearly.TryGetProperty("retentionScheduleFormatType", out var yearlyMode) ? yearlyMode.GetString() : null,
                            yearlyMonths = yearly.TryGetProperty("monthsOfYear", out var ym) ? ym.EnumerateArray().Select(m => m.GetString()).ToArray() : null,
                            yearlyDailyDates = yearly.TryGetProperty("retentionScheduleDaily", out var yd) && yd.TryGetProperty("daysOfTheMonth", out var ydd) ? ydd.EnumerateArray().Select(d => new { date = d.GetProperty("date").GetInt32(), isLast = d.GetProperty("isLast").GetBoolean() }).ToArray() : null,
                            yearlyWeeklyWeeks = yearlyWeeklyWeeks,
                            yearlyWeeklyDays = yearlyWeeklyDays,
                            yearlyRetentionInYears = yearly.TryGetProperty("retentionDuration", out var yr) ? yr.GetProperty("count").GetInt32() : (int?)null
                        });
                    }
                }

                return Ok(new { value = policyList });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching Backup Policies");
                return StatusCode(500, $"Error: {ex.Message}");
            }
        }

        //resource

        [HttpGet("resource-groups/{resourceGroupName}/key-vaults")]
        public async Task<IActionResult> GetKeyVaults(
        [FromQuery] string tenantId,
        [FromQuery] string clientId,
        [FromQuery] string clientSecret,
        [FromQuery] string subscriptionId,
        [FromRoute] string resourceGroupName)
        {
            try
            {
                var token = await GetAccessToken(tenantId, clientId, clientSecret);

                string url =
                    $"https://management.azure.com/subscriptions/{subscriptionId}" +
                    $"/resourceGroups/{resourceGroupName}" +
                    $"/providers/Microsoft.KeyVault/vaults?api-version=2023-07-01";

                var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                var response = await _httpClient.SendAsync(request);
                response.EnsureSuccessStatusCode();

                var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

                var vaults = new List<object>();

                if (json.TryGetProperty("value", out var items))
                {
                    foreach (var kv in items.EnumerateArray())
                    {
                        var props = kv.GetProperty("properties");

                        vaults.Add(new
                        {
                            keyVaultName = kv.GetProperty("name").GetString(),
                            keyVaultId = kv.GetProperty("id").GetString(),
                            location = kv.GetProperty("location").GetString(),
                            skuName = props.GetProperty("sku").GetProperty("name").GetString(),
                            tenantId = props.GetProperty("tenantId").GetString(),
                            softDeleteEnabled = props.TryGetProperty("enableSoftDelete", out var soft)
                                                ? soft.GetBoolean()
                                                : false,
                            purgeProtectionEnabled = props.TryGetProperty("enablePurgeProtection", out var purge)
                                                     ? purge.GetBoolean()
                                                     : false,
                            publicNetworkAccess = props.TryGetProperty("publicNetworkAccess", out var pna)
                                                  ? pna.GetString()
                                                  : null,
                        });
                    }
                }

                return Ok(new { value = vaults });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching Key Vaults for RG {ResourceGroup}", resourceGroupName);
                return StatusCode(500, ex.Message);
            }
        }

        [HttpGet("groups")]
        public async Task<IActionResult> GetAzureAdGroups(
         [FromQuery] string tenantId,
         [FromQuery] string clientId,
         [FromQuery] string clientSecret)
        {
            try
            {
                var graphClient = CreateGraphClient(tenantId, clientId, clientSecret);
                var groupsList = new List<object>();

                var groupsPage = await graphClient.Groups
                    .GetAsync(config =>
                    {
                        config.QueryParameters.Select = new[] { "id", "displayName", "mail", "mailEnabled", "securityEnabled", "visibility" };
                        config.QueryParameters.Top = 50;
                    });

                while (groupsPage != null)
                {
                    if (groupsPage.Value != null)
                    {
                        foreach (var group in groupsPage.Value)
                        {
                            groupsList.Add(new
                            {
                                groupId = group.Id,
                                displayName = group.DisplayName,
                                mail = group.Mail,
                                mailEnabled = group.MailEnabled,
                                securityEnabled = group.SecurityEnabled,
                                visibility = group.Visibility
                            });
                        }
                    }


                    if (groupsPage.OdataNextLink != null && groupsPage.AdditionalData.TryGetValue("@odata.nextLink", out var nextLink))
                    {
                        groupsPage = await graphClient.Groups
                            .GetAsync(requestConfig =>
                            {
                                requestConfig.QueryParameters.Top = 50;
                            }, cancellationToken: default);
                    }
                    else
                    {
                        groupsPage = null;
                    }
                }

                return Ok(new { value = groupsList });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching Azure AD groups");
                return StatusCode(500, ex.Message);
            }
        }

        //resource

        [HttpGet("app-registrations")]
        public async Task<IActionResult> GetAzureAppRegistrations(
        [FromQuery] string tenantId,
        [FromQuery] string clientId,
        [FromQuery] string clientSecret)
        {
            try
            {
                var graphClient = CreateGraphClient(tenantId, clientId, clientSecret);
                var appsList = new List<object>();

                var appsPage = await graphClient.Applications
                    .GetAsync(config =>
                    {
                        config.QueryParameters.Select = new[] { "id", "displayName", "appId", "signInAudience", "publisherDomain" };
                        config.QueryParameters.Top = 50;
                    });

                while (appsPage != null)
                {
                    if (appsPage.Value != null)
                    {
                        foreach (var app in appsPage.Value)
                        {
                            appsList.Add(new
                            {
                                appId = app.AppId,
                                displayName = app.DisplayName,
                                objectId = app.Id,
                                signInAudience = app.SignInAudience,
                                publisherDomain = app.PublisherDomain
                            });
                        }
                    }

                    if (appsPage.OdataNextLink != null && appsPage.AdditionalData.TryGetValue("@odata.nextLink", out var nextLink))
                    {
                        appsPage = await graphClient.Applications
                            .GetAsync(requestConfig =>
                            {
                                requestConfig.QueryParameters.Top = 50;
                            }, cancellationToken: default);
                    }
                    else
                    {
                        appsPage = null;
                    }
                }

                return Ok(new { value = appsList });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching App Registrations");
                return StatusCode(500, ex.Message);
            }
        }

        //resource

        [HttpGet("resource-group/{resourceGroupName}/app-services")]
        public async Task<IActionResult> GetAppServicesByResourceGroup(
        [FromQuery] string tenantId,
        [FromQuery] string clientId,
        [FromQuery] string clientSecret,
        [FromQuery] string subscriptionId,
        [FromRoute] string resourceGroupName)
        {
            try
            {
                var token = await GetAccessToken(tenantId, clientId, clientSecret);

                string appUrl = $"https://management.azure.com/subscriptions/{subscriptionId}/resourceGroups/{resourceGroupName}/providers/Microsoft.Web/sites?api-version=2023-01-01";
                var appRequest = new HttpRequestMessage(HttpMethod.Get, appUrl);
                appRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

                var appResponse = await _httpClient.SendAsync(appRequest);
                appResponse.EnsureSuccessStatusCode();

                var appJson = JsonDocument.Parse(await appResponse.Content.ReadAsStringAsync()).RootElement;

                var appServices = new List<object>();
                if (appJson.TryGetProperty("value", out var apps))
                {
                    foreach (var app in apps.EnumerateArray())
                    {
                        var props = app.GetProperty("properties");
                        appServices.Add(new
                        {
                            name = app.GetProperty("name").GetString(),
                            id = app.GetProperty("id").GetString(),
                            location = app.GetProperty("location").GetString(),
                            state = props.TryGetProperty("state", out var state) ? state.GetString() : null,
                            hostNames = props.TryGetProperty("defaultHostName", out var hostName) ? hostName.GetString() : null,
                            kind = app.TryGetProperty("kind", out var kind) ? kind.GetString() : null,
                            httpsOnly = props.TryGetProperty("httpsOnly", out var httpsOnly) ? httpsOnly.GetBoolean() : (bool?)null
                        });
                    }
                }

                return Ok(new { resourceGroupName, appServices });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching App Services for Resource Group");
                return StatusCode(500, $"Error: {ex.Message}");
            }
        }

        //resource

        [HttpGet("application-gateways")]
        public async Task<IActionResult> GetApplicationGateways(
    [FromQuery] string tenantId,
    [FromQuery] string clientId,
    [FromQuery] string clientSecret,
    [FromQuery] string subscriptionId,
    [FromQuery] string resourceGroupName)
        {
            try
            {
                var token = await GetAccessToken(tenantId, clientId, clientSecret);

                string url =
                    $"https://management.azure.com/subscriptions/{subscriptionId}" +
                    $"/resourceGroups/{resourceGroupName}" +
                    $"/providers/Microsoft.Network/applicationGateways?api-version=2023-05-01";

                var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Authorization =
                    new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

                var response = await _httpClient.SendAsync(request);
                response.EnsureSuccessStatusCode();

                var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

                var gatewaysList = new List<object>();

                if (json.TryGetProperty("value", out var gateways))
                {
                    foreach (var gateway in gateways.EnumerateArray())
                    {
                        var props = gateway.GetProperty("properties");

                        gatewaysList.Add(new
                        {
                            name = gateway.GetProperty("name").GetString(),
                            id = gateway.GetProperty("id").GetString(),
                            location = gateway.GetProperty("location").GetString(),
                            operationalState = props.TryGetProperty("operationalState", out var op)
                                ? op.GetString()
                                : null,
                            sku = props.TryGetProperty("sku", out var sku)
                                ? new
                                {
                                    name = sku.TryGetProperty("name", out var sn) ? sn.GetString() : null,
                                    tier = sku.TryGetProperty("tier", out var st) ? st.GetString() : null,
                                    capacity = sku.TryGetProperty("capacity", out var sc) ? sc.GetInt32() : (int?)null
                                }
                                : null,
                            frontendIPs = props.TryGetProperty("frontendIPConfigurations", out var fips)
                                ? fips.EnumerateArray().Select(f => new
                                {
                                    name = f.GetProperty("name").GetString(),
                                    privateIP = f.TryGetProperty("properties", out var fProps)
                                                && fProps.TryGetProperty("privateIPAddress", out var ip)
                                                ? ip.GetString()
                                                : null
                                }).ToArray()
                                : null
                        });
                    }
                }

                return Ok(new { value = gatewaysList });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching Application Gateways");
                return StatusCode(500, $"Error: {ex.Message}");
            }
        }

        //resources

        [HttpGet("relay/namespaces")]
        public async Task<IActionResult> ListRelayNamespaces(
            [FromQuery] string tenantId,
            [FromQuery] string clientId,
            [FromQuery] string clientSecret,
            [FromQuery] string subscriptionId,
            [FromQuery] string resourceGroupName)
        {
            try
            {
                string token = await GetAccessToken(tenantId, clientId, clientSecret);

                string url = $"https://management.azure.com/subscriptions/{subscriptionId}" +
                             $"/resourceGroups/{resourceGroupName}" +
                             $"/providers/Microsoft.Relay/namespaces?api-version=2021-11-01";

                var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

                var response = await _httpClient.SendAsync(request);
                response.EnsureSuccessStatusCode();

                var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
                var namespaces = new List<object>();

                if (json.TryGetProperty("value", out var values))
                {
                    foreach (var ns in values.EnumerateArray())
                    {
                        namespaces.Add(new
                        {
                            name = ns.GetProperty("name").GetString(),
                            id = ns.GetProperty("id").GetString(),
                            location = ns.GetProperty("location").GetString(),
                            provisioningState = ns.GetProperty("properties").GetProperty("provisioningState").GetString()
                        });
                    }
                }

                return Ok(new { value = namespaces });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching Azure Relay Namespaces");
                return StatusCode(500, ex.Message);
            }
        }

        [HttpGet("relay/namespaces/{namespaceName}/relays")]
        public async Task<IActionResult> ListRelaysInNamespace(
            [FromQuery] string tenantId,
            [FromQuery] string clientId,
            [FromQuery] string clientSecret,
            [FromQuery] string subscriptionId,
            [FromQuery] string resourceGroupName,
            [FromRoute] string namespaceName)
        {
            try
            {
                string token = await GetAccessToken(tenantId, clientId, clientSecret);

                string url = $"https://management.azure.com/subscriptions/{subscriptionId}" +
                             $"/resourceGroups/{resourceGroupName}" +
                             $"/providers/Microsoft.Relay/namespaces/{namespaceName}/WCFRelays?api-version=2021-11-01";

                var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

                var response = await _httpClient.SendAsync(request);
                response.EnsureSuccessStatusCode();

                var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
                var relays = new List<object>();

                if (json.TryGetProperty("value", out var values))
                {
                    foreach (var relay in values.EnumerateArray())
                    {
                        var props = relay.GetProperty("properties");
                        relays.Add(new
                        {
                            name = relay.GetProperty("name").GetString(),
                            id = relay.GetProperty("id").GetString(),
                            type = relay.GetProperty("type").GetString(),
                            requiresClientAuthorization = props.TryGetProperty("requiresClientAuthorization", out var auth) ? auth.GetBoolean() : (bool?)null,
                            createdAt = props.TryGetProperty("createdAt", out var created) ? created.GetString() : null,
                            status = props.TryGetProperty("status", out var status) ? status.GetString() : null
                        });
                    }
                }

                return Ok(new { value = relays });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching relays in namespace {Namespace}", namespaceName);
                return StatusCode(500, ex.Message);
            }
        }

        [HttpGet("relay/namespaces/{namespaceName}/authrules")]
        public async Task<IActionResult> ListNamespaceAuthRules(
            [FromQuery] string tenantId,
            [FromQuery] string clientId,
            [FromQuery] string clientSecret,
            [FromQuery] string subscriptionId,
            [FromQuery] string resourceGroupName,
            [FromRoute] string namespaceName)
        {
            try
            {
                string token = await GetAccessToken(tenantId, clientId, clientSecret);

                string url = $"https://management.azure.com/subscriptions/{subscriptionId}" +
                             $"/resourceGroups/{resourceGroupName}" +
                             $"/providers/Microsoft.Relay/namespaces/{namespaceName}/AuthorizationRules?api-version=2021-11-01";

                var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

                var response = await _httpClient.SendAsync(request);
                response.EnsureSuccessStatusCode();

                var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
                var authRules = new List<object>();

                if (json.TryGetProperty("value", out var values))
                {
                    foreach (var rule in values.EnumerateArray())
                    {
                        var props = rule.GetProperty("properties");
                        authRules.Add(new
                        {
                            name = rule.GetProperty("name").GetString(),
                            rights = props.TryGetProperty("rights", out var rights)
                                     ? rights.EnumerateArray().Select(r => r.GetString()).ToList()
                                     : new List<string>()
                        });
                    }
                }

                return Ok(new { value = authRules });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching Authorization Rules for namespace {Namespace}", namespaceName);
                return StatusCode(500, ex.Message);
            }
        }
        //resource

        [HttpGet("monitor/dcrs")]
        public async Task<IActionResult> ListDataCollectionRules(
    [FromQuery] string tenantId,
    [FromQuery] string clientId,
    [FromQuery] string clientSecret,
    [FromQuery] string subscriptionId,
    [FromQuery] string resourceGroupName)
        {
            try
            {
                string token = await GetAccessToken(tenantId, clientId, clientSecret);

                string url = $"https://management.azure.com/subscriptions/{subscriptionId}/resourceGroups/{resourceGroupName}" +
                             "/providers/Microsoft.Insights/dataCollectionRules?api-version=2023-07-01";

                var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

                var response = await _httpClient.SendAsync(request);
                response.EnsureSuccessStatusCode();

                var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
                var dcrList = new List<object>();

                if (json.TryGetProperty("value", out var values))
                {
                    foreach (var dcr in values.EnumerateArray())
                    {
                        var props = dcr.GetProperty("properties");
                        dcrList.Add(new
                        {
                            name = dcr.GetProperty("name").GetString(),
                            description = props.TryGetProperty("description", out var desc) ? desc.GetString() : null,
                            dataSources = props.TryGetProperty("dataSources", out var ds) ? ds.ToString() : null,
                            destinations = props.TryGetProperty("destinations", out var dest) ? dest.ToString() : null,
                            etag = dcr.TryGetProperty("etag", out var et) ? et.GetString() : null
                        });
                    }
                }

                return Ok(new { value = dcrList });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching Data Collection Rules");
                return StatusCode(500, ex.Message);
            }
        }

        [HttpGet("loganalytics/workspaces")]
        public async Task<IActionResult> ListLogAnalyticsWorkspaces(
    [FromQuery] string tenantId,
    [FromQuery] string clientId,
    [FromQuery] string clientSecret,
    [FromQuery] string subscriptionId,
    [FromQuery] string resourceGroupName)
        {
            try
            {
                string token = await GetAccessToken(tenantId, clientId, clientSecret);

                string url = $"https://management.azure.com/subscriptions/{subscriptionId}/resourceGroups/{resourceGroupName}" +
                             "/providers/Microsoft.OperationalInsights/workspaces?api-version=2023-07-01";

                var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

                var response = await _httpClient.SendAsync(request);
                response.EnsureSuccessStatusCode();

                var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
                var workspacesList = new List<object>();

                if (json.TryGetProperty("value", out var values))
                {
                    foreach (var ws in values.EnumerateArray())
                    {
                        var props = ws.GetProperty("properties");
                        workspacesList.Add(new
                        {
                            name = ws.GetProperty("name").GetString(),
                            location = props.GetProperty("location").GetString(),
                            sku = props.TryGetProperty("sku", out var sku) ? sku.GetProperty("name").GetString() : null,
                            retentionInDays = props.TryGetProperty("retentionInDays", out var retention) ? retention.GetInt32() : (int?)null,
                            features = props.TryGetProperty("features", out var features) ? features.ToString() : null
                        });
                    }
                }

                return Ok(new { value = workspacesList });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching Log Analytics Workspaces");
                return StatusCode(500, ex.Message);
            }
        }

        private GraphServiceClient CreateGraphClient(string tenantId, string clientId, string clientSecret)
        {
            var credential = new ClientSecretCredential(tenantId, clientId, clientSecret);

            return new GraphServiceClient(credential);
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