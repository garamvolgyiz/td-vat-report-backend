namespace VatReport.Api.Options;

public sealed class BulkInvoiceImportOptions
{
    public const string SectionName = "BulkInvoiceImport";

    public long MaxUploadBytes { get; set; } = 10 * 1024 * 1024;
}
