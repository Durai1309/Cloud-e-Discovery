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

        public AzureController(IHttpClientFactory httpClientFactory)
        {
            _httpClient = httpClientFactory.CreateClient("AzureApi");
        }

        public IActionResult Index()
        {
            return View();
        }


        [HttpPost]
        public async Task<IActionResult> GetResources([FromBody] AzureCredentials model)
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
                return Json(new { success = false, error = $"Failed to get resource groups: {response.StatusCode} - {json}" });
            }

            var rgResponse = JsonConvert.DeserializeObject<AzureRGResponse>(json);
            var groups = rgResponse?.Value?.Select(v => v.Name).ToList();

            return Json(new { success = true, resourceGroups = groups });
        }

        [HttpPost]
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
                    return Json(new { success = false, error = $"API returned {response.StatusCode}: {json}" });
                }

                var azureResponse = JsonConvert.DeserializeObject<AzureVMResponse>(json);
                var vmList = azureResponse?.Value ?? new List<AzureVMItem>();

                return Json(new { success = true, getInstances = vmList });
            }
            catch (Exception ex)
            {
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
                    return Json(new { success = false, error = $"Failed to fetch VM info: {json}" });
                }

                return Content($"{{\"success\": true, \"data\": {json}}}", "application/json");
            }
            catch (Exception ex)
            {
                return Json(new { success = false, error = $"Internal error: {ex.Message}" });
            }
        }

    }
}

