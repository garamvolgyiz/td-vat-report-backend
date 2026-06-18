namespace VatReport.Api.Models.Health;

public static class HealthResponseBuilder
{
    public static HealthResponse Live()
    {
        return new HealthResponse("ok");
    }

    public static HealthResponse Ready(bool healthy)
    {
        var checks = new Dictionary<string, string>
        {
            ["sql_database"] = healthy ? "ok" : "fail"
        };

        return new HealthResponse(healthy ? "ok" : "fail", checks);
    }
}
