using CloudEdiscovery.Domain.Models.Aws;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace CloudEDiscovery.Application.Interfaces
{
    public interface IAwsService
    {
        Task<List<string>> GetRegionsAsync(AwsCredentials credentials);
        Task<AwsInstanceResponse?> GetInstancesAsync(AwsInstanceRequest request);
    }
}
