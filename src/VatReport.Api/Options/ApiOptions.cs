namespace VatReport.Api.Options;

public sealed class ApiOptions
{
    public const string SectionName = "Api";

    public int Port { get; init; } = 5003;
}
