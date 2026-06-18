namespace VatReport.Api.Options;

public sealed class AuthenticationOptions
{
    public const string SectionName = "Authentication";

    public bool Enabled { get; init; }

    public string? Authority { get; init; }

    public string? Audience { get; init; }
}
