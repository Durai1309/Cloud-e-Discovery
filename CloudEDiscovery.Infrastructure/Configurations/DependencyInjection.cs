using CloudEDiscovery.Application.Interfaces;
using CloudEDiscovery.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CloudEDiscovery.Infrastructure.Configurations
{
    public static class DependencyInjection
    {
        public static IServiceCollection AddInfrastructure(this IServiceCollection services)
        {

            services.AddScoped<IAwsService, AwsService>();

            return services;
        }
    }
}
