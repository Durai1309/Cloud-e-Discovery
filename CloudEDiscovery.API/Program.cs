using CloudEdiscovery.Domain.Models.Configuration;
using Microsoft.Extensions.Options;
using Polly;
using Polly.Extensions.Http;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((context, services, configuration) =>
{
    configuration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext();
});

builder.Services.Configure<ApiSettings>(builder.Configuration.GetSection("ApiSettings"));

// Add HttpClients with Polly retry policies
builder.Services.AddHttpClient("AzureApi", (serviceProvider, client) =>
{
    var settings = serviceProvider.GetRequiredService<IOptions<ApiSettings>>().Value;
    client.Timeout = TimeSpan.FromSeconds(settings.RequestTimeoutSeconds);
})
.AddPolicyHandler(GetRetryPolicy(builder.Configuration));

builder.Services.AddHttpClient("AwsApi", (serviceProvider, client) =>
{
    var settings = serviceProvider.GetRequiredService<IOptions<ApiSettings>>().Value;
    client.Timeout = TimeSpan.FromSeconds(settings.RequestTimeoutSeconds);
})
.AddPolicyHandler(GetRetryPolicy(builder.Configuration));
// Add services to the container.

builder.Services.AddControllers();
// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddHttpClient();
var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();


app.UseAuthorization();

app.MapControllers();

app.Run();


IAsyncPolicy<HttpResponseMessage> GetRetryPolicy(IConfiguration configuration)
{
    var settings = configuration.GetSection("ApiSettings").Get<ApiSettings>();

    return HttpPolicyExtensions
        .HandleTransientHttpError()
        .WaitAndRetryAsync(
            settings.MaxRetryAttempts,
            retryAttempt => TimeSpan.FromSeconds(settings.RetryDelaySeconds * retryAttempt)
        );
}