using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace CloudEdiscovery.Domain.Models.Aws
{
    public class AwsInstanceInfo
    {
        public string instanceId { get; set; }
        public string instanceType { get; set; }
        public string imageId { get; set; }
        public string state { get; set; }
        public string stateCode { get; set; }
        public string launchTime { get; set; }
        public string availabilityZone { get; set; }
        public string privateIp { get; set; }
        public string publicIp { get; set; }
        public string keyName { get; set; }
        public string platform { get; set; }
    }

}
