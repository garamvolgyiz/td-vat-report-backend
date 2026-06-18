namespace VatReport.Api.Services;

public interface IDatabaseReadinessCheck
{
    Task<bool> IsHealthyAsync(CancellationToken cancellationToken);
}
