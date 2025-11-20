namespace CloudEdiscovery.Domain.Models.Azure
{
    public class AzureCredentials
    {
        public string TenantId { get; set; }
        public string SubscriptionId { get; set; }
        public string ClientId { get; set; }
        public string ClientSecret { get; set; }
        public string ResourceGroup { get; set; }
    }
}
