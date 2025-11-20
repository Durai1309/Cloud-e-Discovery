using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace CloudEdiscovery.Domain.Models.Azure
{
    public class AzureVMItem
    {
        public string VmName { get; set; }
        public string VmId { get; set; }
        public string Size { get; set; }
        public string FaultDomain { get; set; }
        public string UpdateDomain { get; set; }
        public string NetworkProfileId { get; set; }
        public string CpuCores { get; set; }
        public string MemoryMb { get; set; }
    }
}
