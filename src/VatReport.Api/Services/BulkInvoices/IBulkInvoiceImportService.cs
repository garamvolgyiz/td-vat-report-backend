using VatReport.Api.Models.BulkInvoices;

namespace VatReport.Api.Services.BulkInvoices;

public interface IBulkInvoiceImportService
{
    Task<BulkInvoiceImportResponse> ImportAsync(
        Stream xmlStream,
        string fileName,
        string? idempotencyKey,
        CancellationToken cancellationToken);
}
