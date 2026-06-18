namespace VatReport.Api.Models.Health;

public sealed record HealthResponse(string Status, IReadOnlyDictionary<string, string>? Checks = null);
