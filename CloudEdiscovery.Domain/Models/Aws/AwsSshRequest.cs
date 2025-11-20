using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace CloudEdiscovery.Domain.Models.Aws
{
    public class AwsSshRequest
    {
        public string Ip { get; set; }
        public string Username { get; set; }
        public string Password { get; set; }
    }
}
