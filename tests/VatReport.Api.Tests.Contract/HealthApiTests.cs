using System.Net;
using System.Net.Http.Json;
using VatReport.Api.Models.Health;

namespace VatReport.Api.Tests.Contract;

public sealed class HealthApiTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory factory;

    public HealthApiTests(CustomWebApplicationFactory factory)
    {
        this.factory = factory;
    }

    [Fact]
    public async Task Live_returns_ok_payload()
    {
        var client = factory.CreateApiClient(true);

        var response = await client.GetAsync("/health/live");
        var payload = await response.Content.ReadFromJsonAsync<HealthResponse>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(payload);
        Assert.Equal("ok", payload!.Status);
        Assert.Null(payload.Checks);
    }

    [Fact]
    public async Task Ready_returns_ok_when_database_is_healthy()
    {
        var client = factory.CreateApiClient(true);

        var response = await client.GetAsync("/health/ready");
        var payload = await response.Content.ReadFromJsonAsync<HealthResponse>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(payload);
        Assert.Equal("ok", payload!.Status);
        Assert.Equal("ok", payload.Checks?["sql_database"]);
    }

    [Fact]
    public async Task Ready_returns_service_unavailable_when_database_is_unhealthy()
    {
        var client = factory.CreateApiClient(false);

        var response = await client.GetAsync("/health/ready");
        var payload = await response.Content.ReadFromJsonAsync<HealthResponse>();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.NotNull(payload);
        Assert.Equal("fail", payload!.Status);
        Assert.Equal("fail", payload.Checks?["sql_database"]);
    }
}
