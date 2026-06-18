using VatReport.Api.Models.Health;

namespace VatReport.Api.Tests.Unit;

public sealed class HealthResponseBuilderTests
{
    [Fact]
    public void Live_builds_ok_payload_without_checks()
    {
        var response = HealthResponseBuilder.Live();

        Assert.Equal("ok", response.Status);
        Assert.Null(response.Checks);
    }

    [Fact]
    public void Ready_builds_fail_payload_when_database_is_unhealthy()
    {
        var response = HealthResponseBuilder.Ready(false);

        Assert.Equal("fail", response.Status);
        Assert.Equal("fail", response.Checks?["sql_database"]);
    }
}
