using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace CloudEdiscovery.Domain.Models.Aws
{
    public class AwsInstanceRequest : AwsCredentials
    {
        public string Region { get; set; }
    }
}
