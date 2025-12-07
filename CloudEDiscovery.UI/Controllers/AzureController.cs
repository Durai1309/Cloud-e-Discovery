using CloudEdiscovery.Domain.Models.Azure;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using System;
using System.Drawing;
using System.Xml.Linq;

namespace CloudEDiscovery.Web.Controllers
{
    public class AzureController : Controller
    {
        private readonly HttpClient _httpClient;
        private readonly ILogger<AzureController> _logger;

        public AzureController(IHttpClientFactory httpClientFactory, ILogger<AzureController> logger)
        {
            _httpClient = httpClientFactory.CreateClient("AzureApi");
            _logger = logger;
        }

        public IActionResult Index()
        {
            return View();
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GetResources([FromBody] AzureCredentials model)
        {
            try
            {
                model.TenantId = model.TenantId?.Trim();
                model.ClientId = model.ClientId?.Trim();
                model.ClientSecret = model.ClientSecret?.Trim();
                model.SubscriptionId = model.SubscriptionId?.Trim();

                if (string.IsNullOrWhiteSpace(model.TenantId) ||
                    string.IsNullOrWhiteSpace(model.ClientId) ||
                    string.IsNullOrWhiteSpace(model.ClientSecret) ||
                    string.IsNullOrWhiteSpace(model.SubscriptionId))
                {
                    return Json(new { success = false, error = "All Azure credentials are required." });
                }

                var url =
            $"resource-groups?tenantId={Uri.EscapeDataString(model.TenantId)}&clientId={Uri.EscapeDataString(model.ClientId)}&clientSecret={Uri.EscapeDataString(model.ClientSecret)}&subscriptionId={Uri.EscapeDataString(model.SubscriptionId)}";

                var response = await _httpClient.GetAsync(url);
                var json = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogError("Failed to get resource groups. StatusCode: {StatusCode}, Response: {Response}", response.StatusCode, json);
                    return Json(new { success = false, error = $"Failed to get resource groups: {response.StatusCode} - {json}" });
                }

                var rgResponse = JsonConvert.DeserializeObject<AzureRGResponse>(json);
                var groups = rgResponse?.Value?.Select(v => v.Name).ToList();

                return Json(new { success = true, resourceGroups = groups });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Exception in GetResources");
                return Json(new { success = false, error = $"Internal error: {ex.Message}" });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GetInstances([FromBody] AzureCredentials model)
        {
            try
            {
                model.TenantId = model.TenantId?.Trim();
                model.ClientId = model.ClientId?.Trim();
                model.ClientSecret = model.ClientSecret?.Trim();
                model.SubscriptionId = model.SubscriptionId?.Trim();

                if (string.IsNullOrWhiteSpace(model.TenantId) ||
                    string.IsNullOrWhiteSpace(model.ClientId) ||
                    string.IsNullOrWhiteSpace(model.ClientSecret) ||
                    string.IsNullOrWhiteSpace(model.SubscriptionId) ||
                    string.IsNullOrWhiteSpace(model.ResourceGroup))
                {
                    return Json(new { success = false, error = "All Azure credentials and resource group are required." });
                }

                var url = $"resource-groups/{model.ResourceGroup}/vmsdetails" +
                         $"?tenantId={Uri.EscapeDataString(model.TenantId)}" +
                         $"&clientId={Uri.EscapeDataString(model.ClientId)}" +
                         $"&clientSecret={Uri.EscapeDataString(model.ClientSecret)}" +
                         $"&subscriptionId={Uri.EscapeDataString(model.SubscriptionId)}";

                var response = await _httpClient.GetAsync(url);
                var json = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogError("Failed to get VMs. StatusCode: {StatusCode}, Response: {Response}", response.StatusCode, json);
                    return Json(new { success = false, error = $"API returned {response.StatusCode}: {json}" });
                }

                var azureResponse = JsonConvert.DeserializeObject<AzureVMResponse>(json);
                var vmList = azureResponse?.Value ?? new List<AzureVMItem>();

                return Json(new { success = true, getInstances = vmList });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Exception in GetInstances");
                return Json(new { success = false, error = $"Internal error: {ex.Message}" });
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetVmInfo(
        string tenantId,
        string clientId,
        string clientSecret,
        string subscriptionId,
        string resourceGroupName,
        string vmName)
        {
            try
            {
                var url = $"vm-drives" +
                    $"?tenantId={Uri.EscapeDataString(tenantId)}" +
                    $"&clientId={Uri.EscapeDataString(clientId)}" +
                    $"&clientSecret={Uri.EscapeDataString(clientSecret)}" +
                    $"&subscriptionId={Uri.EscapeDataString(subscriptionId)}" +
                    $"&resourceGroupName={Uri.EscapeDataString(resourceGroupName)}" +
                    $"&vmName={Uri.EscapeDataString(vmName)}";

                var response = await _httpClient.GetAsync(url);
                var json = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogError("Failed to fetch VM info. StatusCode: {StatusCode}, Response: {Response}", response.StatusCode, json);
                    return Json(new { success = false, error = $"API returned {response.StatusCode}: {json}" });
                }

                return Content($"{{\"success\": true, \"data\": {json}}}", "application/json");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Exception in GetVmInfo");
                return Json(new { success = false, error = $"Internal error: {ex.Message}" });
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetVmRole(
         string tenantId,
         string clientId,
         string clientSecret,
         string subscriptionId,
         string resourceGroupName,
         string vmName)
        {
            try
            {
                var url = $"vm-roles" +
                    $"?tenantId={Uri.EscapeDataString(tenantId)}" +
                    $"&clientId={Uri.EscapeDataString(clientId)}" +
                    $"&clientSecret={Uri.EscapeDataString(clientSecret)}" +
                    $"&subscriptionId={Uri.EscapeDataString(subscriptionId)}" +
                    $"&resourceGroupName={Uri.EscapeDataString(resourceGroupName)}" +
                    $"&vmName={Uri.EscapeDataString(vmName)}";

                var response = await _httpClient.GetAsync(url);
                var json = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogError("Failed to fetch VM roles. StatusCode: {StatusCode}, Response: {Response}", response.StatusCode, json);
                    return Json(new { success = false, error = $"Failed to fetch VM info: {json}" });
                }

                return Content($"{{\"success\": true, \"data\": {json}}}", "application/json");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Exception in GetVmRole");
                return Json(new { success = false, error = $"Internal error: {ex.Message}" });
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetVmExtensions(
         string tenantId,
         string clientId,
         string clientSecret,
         string subscriptionId,
         string resourceGroupName,
         string vmName)
        {
            try
            {
                var url = $"vm-extensions" +
                    $"?tenantId={Uri.EscapeDataString(tenantId)}" +
                    $"&clientId={Uri.EscapeDataString(clientId)}" +
                    $"&clientSecret={Uri.EscapeDataString(clientSecret)}" +
                    $"&subscriptionId={Uri.EscapeDataString(subscriptionId)}" +
                    $"&resourceGroupName={Uri.EscapeDataString(resourceGroupName)}" +
                    $"&vmName={Uri.EscapeDataString(vmName)}";

                var response = await _httpClient.GetAsync(url);
                var json = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogError("Failed to fetch VM roles. StatusCode: {StatusCode}, Response: {Response}", response.StatusCode, json);
                    return Json(new { success = false, error = $"API returned {response.StatusCode}: {json}" });
                }

                return Content($"{{\"success\": true, \"data\": {json}}}", "application/json");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Exception in GetVmExtensions");
                return Json(new { success = false, error = $"Internal error: {ex.Message}" });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GetStorageAccounts([FromBody] AzureCredentials model)
        {
            try
            {
                model.TenantId = model.TenantId?.Trim();
                model.ClientId = model.ClientId?.Trim();
                model.ClientSecret = model.ClientSecret?.Trim();
                model.SubscriptionId = model.SubscriptionId?.Trim();
                model.ResourceGroup = model.ResourceGroup?.Trim();

                if (string.IsNullOrWhiteSpace(model.TenantId) ||
                    string.IsNullOrWhiteSpace(model.ClientId) ||
                    string.IsNullOrWhiteSpace(model.ClientSecret) ||
                    string.IsNullOrWhiteSpace(model.SubscriptionId) ||
                    string.IsNullOrWhiteSpace(model.ResourceGroup))
                {
                    return Json(new { success = false, error = "All Azure credentials and resource group are required." });
                }

                var url = $"storage-accounts" +
                          $"?tenantId={Uri.EscapeDataString(model.TenantId)}" +
                          $"&clientId={Uri.EscapeDataString(model.ClientId)}" +
                          $"&clientSecret={Uri.EscapeDataString(model.ClientSecret)}" +
                          $"&subscriptionId={Uri.EscapeDataString(model.SubscriptionId)}" +
                          $"&resourceGroupName={Uri.EscapeDataString(model.ResourceGroup)}";

                var response = await _httpClient.GetAsync(url);
                var json = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogError("Failed to get Storage Accounts. StatusCode: {StatusCode}, Response: {Response}", response.StatusCode, json);
                    return Json(new { success = false, error = $"API returned {response.StatusCode}: {json}" });
                }

                var storageResponse = JsonConvert.DeserializeObject<AzureStorageResponse>(json);
                var storageList = storageResponse?.Value ?? new List<AzureStorageItem>();

                return Json(new { success = true, storageAccounts = storageList });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Exception in GetStorageAccounts");
                return Json(new { success = false, error = $"Internal error: {ex.Message}" });
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetStorageDetails(
         string tenantId,
         string clientId,
         string clientSecret,
         string subscriptionId,
         string resourceGroupName,
         string storageAccountName)
        {
            try
            {
                var url = $"storage-details" +
                    $"?tenantId={Uri.EscapeDataString(tenantId)}" +
                    $"&clientId={Uri.EscapeDataString(clientId)}" +
                    $"&clientSecret={Uri.EscapeDataString(clientSecret)}" +
                    $"&subscriptionId={Uri.EscapeDataString(subscriptionId)}" +
                    $"&resourceGroupName={Uri.EscapeDataString(resourceGroupName)}" +
                    $"&storageAccountName={Uri.EscapeDataString(storageAccountName)}";

                var response = await _httpClient.GetAsync(url);
                var json = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogError("Failed to get Storage Details. StatusCode: {StatusCode}, Response: {Response}", response.StatusCode, json);
                    return Json(new { success = false, error = $"API returned {response.StatusCode}: {json}" });
                }

                return Content($"{{\"success\": true, \"data\": {json}}}", "application/json");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Exception in GetStorageDetails");
                return Json(new { success = false, error = $"Internal error: {ex.Message}" });
            }
        }


        [HttpGet]
        public async Task<IActionResult> GetSqlServers(
             string tenantId,
             string clientId,
             string clientSecret,
             string subscriptionId,
             string resourceGroupName)
        {
            try
            {

                var url =
                    $"resource-groups/{Uri.EscapeDataString(resourceGroupName)}/sql-servers" +
                    $"?tenantId={Uri.EscapeDataString(tenantId)}" +
                    $"&clientId={Uri.EscapeDataString(clientId)}" +
                    $"&clientSecret={Uri.EscapeDataString(clientSecret)}" +
                    $"&subscriptionId={Uri.EscapeDataString(subscriptionId)}";

                var response = await _httpClient.GetAsync(url);
                var json = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    return Json(new { success = false, error = json });
                }

                var servers = JsonConvert.DeserializeObject<AzureSqlServerseResponse>(json);

                return Json(new { value = servers.Value });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, error = ex.Message });
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetSqlBlobStorage(
         string tenantId,
         string clientId,
         string clientSecret,
         string subscriptionId,
         string resourceGroupName,
         string sqlServerName)
        {
            try
            {
                var url = $"sql/blob-storage" +
                    $"?tenantId={Uri.EscapeDataString(tenantId)}" +
                    $"&clientId={Uri.EscapeDataString(clientId)}" +
                    $"&clientSecret={Uri.EscapeDataString(clientSecret)}" +
                    $"&subscriptionId={Uri.EscapeDataString(subscriptionId)}" +
                    $"&resourceGroupName={Uri.EscapeDataString(resourceGroupName)}" +
                    $"&sqlServerName={Uri.EscapeDataString(sqlServerName)}";

                var response = await _httpClient.GetAsync(url);
                var json = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogError("Failed to get SQL Blob Storage info. Status: {StatusCode}, Response: {Response}", response.StatusCode, json);
                    return Json(new { success = false, error = $"API returned {response.StatusCode}: {json}" });
                }

                return Content($"{{\"success\": true, \"data\": {json}}}", "application/json");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Exception in GetSqlBlobStorage");
                return Json(new { success = false, error = $"Internal error: {ex.Message}" });
            }
        }


        [HttpGet]
        public async Task<IActionResult> GetSqlDetails(
         string tenantId,
         string clientId,
         string clientSecret,
         string subscriptionId,
         string resourceGroupName,
         string sqlServerName)
        {
            try
            {
                var url = $"sql-servers/{Uri.EscapeDataString(sqlServerName)}/databases" +
                    $"?tenantId={Uri.EscapeDataString(tenantId)}" +
                    $"&clientId={Uri.EscapeDataString(clientId)}" +
                    $"&clientSecret={Uri.EscapeDataString(clientSecret)}" +
                    $"&subscriptionId={Uri.EscapeDataString(subscriptionId)}" +
                    $"&resourceGroupName={Uri.EscapeDataString(resourceGroupName)}" +
                    $"&sqlServerName={Uri.EscapeDataString(sqlServerName)}";



                var response = await _httpClient.GetAsync(url);
                var json = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogError("Failed to get SQL Blob Storage info. Status: {StatusCode}, Response: {Response}", response.StatusCode, json);
                    return Json(new { success = false, error = $"API returned {response.StatusCode}: {json}" });
                }

                return Content($"{{\"success\": true, \"data\": {json}}}", "application/json");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Exception in GetSqlBlobStorage");
                return Json(new { success = false, error = $"Internal error: {ex.Message}" });
            }
        }


    }
}




public class AzureSqlServerseResponse
{
    public List<AzureSqlServerseItem> Value { get; set; }
}


public class AzureSqlServerseItem
{
    public string ServerName { get; set; }
    public string ServerId { get; set; }
    public string Location { get; set; }
    public string FullyQualifiedDomainName { get; set; }

    public string AdministratorLogin { get; set; }

    public string PublicNetworkAccess { get; set; }

    public string IdentityType { get; set; }

    public string Tags { get; set; }

    public string Version { get; set; }

    public string AdminGroupLogin { get; set; }

}