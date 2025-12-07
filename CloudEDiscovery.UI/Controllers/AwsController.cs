using CloudEdiscovery.Domain.Models.Aws;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;

namespace CloudEDiscovery.UI.Controllers
{
    public class AwsController : Controller
    {
        private readonly HttpClient _httpClient;
        private readonly ILogger<AwsController> _logger;

        public AwsController(IHttpClientFactory httpClientFactory, ILogger<AwsController> logger)
        {
            _httpClient = httpClientFactory.CreateClient("AwsApi");
            _logger = logger;
        }

        public IActionResult Index()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GetRegions([FromBody] AwsCredentials model)
        {
            model.AccessKey = model.AccessKey?.Trim();
            model.SecretKey = model.SecretKey?.Trim();

            if (string.IsNullOrWhiteSpace(model.AccessKey) || string.IsNullOrWhiteSpace(model.SecretKey))
                return Json(new { success = false, error = "Access Key and Secret Key are required." });
            try
            {
                var url = $"regions-with-vms?accessKey={Uri.EscapeDataString(model.AccessKey)}&secretKey={Uri.EscapeDataString(model.SecretKey)}";

                var response = await _httpClient.GetAsync(url);
                var json = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogError("Failed to get AWS regions. StatusCode: {StatusCode}, Response: {Response}", response.StatusCode, json);
                    return Json(new { success = false, error = $"Failed to get regions: {response.StatusCode} - {json}" });
                }

                var regions = JsonConvert.DeserializeObject<List<string>>(json);
                return Json(new { success = true, regions });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Exception in GetRegions");
                return Json(new { success = false, error = ex.Message });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GetInstances([FromBody] AwsInstanceRequest model)
        {
            model.AccessKey = model.AccessKey?.Trim();
            model.SecretKey = model.SecretKey?.Trim();
            model.Region = model.Region?.Trim();

            if (string.IsNullOrWhiteSpace(model.AccessKey) ||
                string.IsNullOrWhiteSpace(model.SecretKey) ||
                string.IsNullOrWhiteSpace(model.Region))
                return Json(new { success = false, error = "Access Key, Secret Key, and Region are required." });

            try
            {
                var encodedAccessKey = Uri.EscapeDataString(model.AccessKey);
                var encodedSecretKey = Uri.EscapeDataString(model.SecretKey);
                var url = $"instances/{model.Region}?accessKey={encodedAccessKey}&secretKey={encodedSecretKey}";

                var response = await _httpClient.GetAsync(url);
                var json = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogError("Failed to fetch AWS instances for region {Region}. StatusCode: {StatusCode}, Response: {Response}", model.Region, response.StatusCode, json);
                    return Json(new { success = false, error = $"Failed to fetch instances: {response.StatusCode} - {json}" });
                }

                var result = JsonConvert.DeserializeObject<AwsInstanceResponse>(json);
                if (result == null)
                {
                    _logger.LogError("Invalid AWS API response format for region {Region}: {Response}", model.Region, json);
                    return Json(new { success = false, error = "Invalid response format from AWS API." });
                }
                return Json(new { success = true, data = result });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Exception in GetInstances");
                return Json(new { success = false, error = ex.Message });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GetInstanceInfo([FromBody] AwsSshRequest model)
        {
            if (string.IsNullOrWhiteSpace(model.Ip) ||
                string.IsNullOrWhiteSpace(model.Username) ||
                string.IsNullOrWhiteSpace(model.Password))
            {
                return Json(new { success = false, error = "IP, username, and password are required." });
            }

            try
            {
                var url = $"system-info-ssh?ip={Uri.EscapeDataString(model.Ip)}&username={Uri.EscapeDataString(model.Username)}&password={Uri.EscapeDataString(model.Password)}";
                var response = await _httpClient.GetAsync(url);
                var json = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogError("Failed to fetch system info for IP {IP}. StatusCode: {StatusCode}, Response: {Response}", model.Ip, response.StatusCode, json);
                    return Json(new { success = false, error = $"Failed to fetch system info: {response.StatusCode} - {json}" });
                }

                return Content($"{{\"success\": true, \"data\": {json}}}", "application/json");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Exception in GetInstanceInfo");
                return Json(new { success = false, error = ex.Message });
            }
        }


    }
}
