using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace CloudEdiscovery.Domain.Models.Aws
{
    public class AwsInstanceResponse
    {
        public string region { get; set; }
        public List<AwsInstanceInfo> instances { get; set; }
        public int count { get; set; }
    }
}
