namespace VatReport.Api.Models.BulkInvoices;

public sealed record BulkInvoiceImportResponse(
    Guid ImportBatchId,
    string FileName,
    string Status,
    BulkInvoiceImportSummary Summary,
    IReadOnlyList<BulkInvoiceImportError> Errors);

public sealed record BulkInvoiceImportSummary(
    int TotalInvoices,
    int CreatedInvoices,
    int SkippedInvoices,
    int FailedInvoices,
    int CreatedLines);

public sealed record BulkInvoiceImportError(
    string Scope,
    string ErrorCode,
    string Message,
    string? Path = null,
    int? InvoiceIndex = null,
    int? LineIndex = null,
    string? Field = null,
    string? SellerTaxNumber = null,
    string? SellerName = null,
    string? InvoiceNumber = null);
