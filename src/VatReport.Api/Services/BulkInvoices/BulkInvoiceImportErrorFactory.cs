using VatReport.Api.Models.BulkInvoices;
using VatReport.Api.Services.BulkInvoices;

namespace VatReport.Api.Services.BulkInvoices;

public static class BulkInvoiceImportErrorFactory
{
    public static BulkInvoiceImportError File(string code, string message, string? path = "/VatDeclarationImport")
    {
        return new BulkInvoiceImportError("file", code, message, path);
    }

    public static BulkInvoiceImportError Invoice(ParsedInvoice invoice, string code, string message, string? field = null)
    {
        return new BulkInvoiceImportError(
            "invoice",
            code,
            message,
            InvoiceIndex: invoice.Index,
            Field: field,
            SellerTaxNumber: invoice.Seller.TaxNumber,
            SellerName: invoice.Seller.Name,
            InvoiceNumber: invoice.InvoiceNumber);
    }

    public static BulkInvoiceImportError Line(ParsedInvoice invoice, ParsedInvoiceLine line, string code, string message, string? field = null)
    {
        return new BulkInvoiceImportError(
            "line",
            code,
            message,
            InvoiceIndex: invoice.Index,
            LineIndex: line.Index,
            Field: field,
            SellerTaxNumber: invoice.Seller.TaxNumber,
            SellerName: invoice.Seller.Name,
            InvoiceNumber: invoice.InvoiceNumber);
    }
}
