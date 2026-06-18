using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VatReport.Api.Services;

namespace VatReport.Api.Tests.Contract;

public sealed class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    public HttpClient CreateApiClient(bool databaseHealthy)
    {
        return WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");

            builder.ConfigureAppConfiguration((_, configurationBuilder) =>
            {
                configurationBuilder.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Authentication:Enabled"] = "false",
                    ["ConnectionStrings:Postgres"] = "Host=localhost;Port=5432;Database=vat_report;Username=vat_report;Password=change_me",
                    ["Api:Port"] = "5003"
                });
            });

            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IDatabaseReadinessCheck>();
                services.AddSingleton<IDatabaseReadinessCheck>(_ => new StubDatabaseReadinessCheck(() => databaseHealthy));
            });
        }).CreateClient();
    }

    private sealed class StubDatabaseReadinessCheck(Func<bool> isHealthy) : IDatabaseReadinessCheck
    {
        public Task<bool> IsHealthyAsync(CancellationToken cancellationToken) => Task.FromResult(isHealthy());
    }
}
