namespace VatReport.Api.Services.BulkInvoices;

public sealed record ParsedBulkInvoiceDocument(IReadOnlyList<ParsedInvoice> Invoices);

public sealed record ParsedInvoice(
    int Index,
    string Direction,
    string InvoiceNumber,
    string IssueDate,
    string? PerformanceDate,
    string Currency,
    string ExchangeRate,
    ParsedTotals Totals,
    ParsedParty Seller,
    ParsedParty Buyer,
    IReadOnlyList<ParsedInvoiceLine> Lines);

public sealed record ParsedTotals(string NetTotal, string VatTotal, string GrossTotal);

public sealed record ParsedParty(string Name, string? TaxNumber, ParsedAddress Address);

public sealed record ParsedAddress(
    string AddressRole,
    string CountryCode,
    string PostalCode,
    string City,
    string Line1,
    string? Line2,
    string? Line3);

public sealed record ParsedInvoiceLine(
    int Index,
    string LineNumber,
    string Name,
    string Quantity,
    string UnitPriceNet,
    string NetTotal,
    string VatRate,
    string VatAmount,
    string GrossTotal);

public sealed record ValidatedInvoice(
    int Index,
    string Direction,
    string InvoiceNumber,
    DateOnly IssueDate,
    DateOnly? PerformanceDate,
    string Currency,
    decimal ExchangeRate,
    decimal NetTotal,
    decimal VatTotal,
    decimal GrossTotal,
    ValidatedParty Seller,
    ValidatedParty Buyer,
    IReadOnlyList<ValidatedInvoiceLine> Lines);

public sealed record ValidatedParty(string Name, string? TaxNumber, ValidatedAddress Address);

public sealed record ValidatedAddress(
    string AddressRole,
    string CountryCode,
    string PostalCode,
    string City,
    string Line1,
    string? Line2,
    string? Line3);

public sealed record ValidatedInvoiceLine(
    int Index,
    int LineNumber,
    string Name,
    decimal Quantity,
    decimal UnitPriceNet,
    decimal NetTotal,
    decimal VatRate,
    decimal VatAmount,
    decimal GrossTotal);
