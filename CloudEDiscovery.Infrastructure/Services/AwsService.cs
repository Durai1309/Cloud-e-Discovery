using CloudEdiscovery.Domain.Models.Aws;
using CloudEDiscovery.Application.Interfaces;
using CloudEDiscovery.Infrastructure.Common;

namespace CloudEDiscovery.Infrastructure.Services
{
    public class AwsService : HttpServiceBase, IAwsService
    {
        public AwsService(IHttpClientFactory httpClientFactory)
            : base(httpClientFactory, "AwsApi")
        {
        }

        public async Task<List<string>> GetRegionsAsync(AwsCredentials credentials)
        {
            credentials.AccessKey = credentials.AccessKey?.Trim();
            credentials.SecretKey = credentials.SecretKey?.Trim();

            var url = $"regions-with-vms?accessKey={Uri.EscapeDataString(credentials.AccessKey!)}&secretKey={Uri.EscapeDataString(credentials.SecretKey!)}";
            return await GetAsync<List<string>>(url) ?? new List<string>();
        }

        public async Task<AwsInstanceResponse?> GetInstancesAsync(AwsInstanceRequest request)
        {
            request.AccessKey = request.AccessKey?.Trim();
            request.SecretKey = request.SecretKey?.Trim();
            request.Region = request.Region?.Trim();

            var url = $"instances/{request.Region}?accessKey={Uri.EscapeDataString(request.AccessKey!)}&secretKey={Uri.EscapeDataString(request.SecretKey!)}";
            return await GetAsync<AwsInstanceResponse>(url);
        }
    }
}
