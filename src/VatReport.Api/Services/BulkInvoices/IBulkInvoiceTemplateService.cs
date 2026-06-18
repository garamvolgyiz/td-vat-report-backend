using VatReport.Api.Models.BulkInvoices;

namespace VatReport.Api.Services.BulkInvoices;

public interface IBulkInvoiceTemplateService
{
    Task<BulkInvoiceTemplateResult> GenerateAsync(BulkInvoiceTemplateQuery query, CancellationToken cancellationToken);
}
