using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace CloudEdiscovery.Domain.Models.Aws
{
    public class AwsInstanceInfoRequest
    {
        public string AccessKey { get; set; }
        public string SecretKey { get; set; }
        public string Region { get; set; }
        public string InstanceId { get; set; }
        public string OS { get; set; } 
    }
}
