namespace VatReport.Api.Models.BulkInvoices;

public sealed record BulkInvoiceTemplateQuery(
    string? NumberOfInvoices,
    string? MaxNumberOfLinesPerInvoice,
    string? InvoiceNumberPrefix,
    string? IssueDate = null,
    string? IssueDateFrom = null,
    string? IssueDateTo = null);

public sealed record BulkInvoiceTemplateResult(
    bool Success,
    string? Xml,
    IReadOnlyList<BulkInvoiceTemplateError> Errors)
{
    public static BulkInvoiceTemplateResult Ok(string xml) => new(true, xml, []);

    public static BulkInvoiceTemplateResult Failed(IReadOnlyList<BulkInvoiceTemplateError> errors) => new(false, null, errors);
}

public sealed record BulkInvoiceTemplateErrorResponse(IReadOnlyList<BulkInvoiceTemplateError> Errors);

public sealed record BulkInvoiceTemplateError(string? Field, string ErrorCode, string Message);
