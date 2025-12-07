using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace CloudEdiscovery.Domain.Models.Azure
{
    public class AzureStorageItem
    {
        public string StorageAccountName { get; set; }
        public string StorageAccountId { get; set; }
        public string Location { get; set; }
        public string Sku { get; set; }
        public string Kind { get; set; }
    }
}
