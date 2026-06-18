namespace VatReport.Api.Domain;

public sealed class Seller
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string TaxNumber { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public ICollection<Invoice> Invoices { get; set; } = [];
}

public sealed class Address
{
    public Guid Id { get; set; }
    public string PartyRole { get; set; } = string.Empty;
    public string CountryCode { get; set; } = string.Empty;
    public string PostalCode { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string Line1 { get; set; } = string.Empty;
    public string? Line2 { get; set; }
    public string? Line3 { get; set; }
    public string AddressHash { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}

public sealed class VatRate
{
    public Guid Id { get; set; }
    public decimal RatePercent { get; set; }
    public string? Code { get; set; }
    public bool IsActive { get; set; }
    public DateOnly? EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

public sealed class ImportBatch
{
    public Guid Id { get; set; }
    public string SourceType { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public string? PayloadSha256 { get; set; }
    public string? PayloadStorageKey { get; set; }
    public string? IdempotencyKey { get; set; }
    public string Status { get; set; } = string.Empty;
    public int TotalInvoices { get; set; }
    public int CreatedInvoices { get; set; }
    public int SkippedInvoices { get; set; }
    public int FailedInvoices { get; set; }
    public int CreatedLines { get; set; }
    public string? CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public ICollection<Invoice> Invoices { get; set; } = [];
    public ICollection<ImportError> Errors { get; set; } = [];
}

public sealed class Invoice
{
    public Guid Id { get; set; }
    public Guid ImportBatchId { get; set; }
    public ImportBatch ImportBatch { get; set; } = null!;
    public Guid SellerId { get; set; }
    public Seller Seller { get; set; } = null!;
    public Guid SellerAddressId { get; set; }
    public Address SellerAddress { get; set; } = null!;
    public string InvoiceNumber { get; set; } = string.Empty;
    public string Direction { get; set; } = string.Empty;
    public DateOnly IssueDate { get; set; }
    public DateOnly? PerformanceDate { get; set; }
    public string CurrencyCode { get; set; } = string.Empty;
    public decimal ExchangeRate { get; set; }
    public string BuyerName { get; set; } = string.Empty;
    public string? BuyerTaxNumber { get; set; }
    public Guid BuyerAddressId { get; set; }
    public Address BuyerAddress { get; set; } = null!;
    public decimal NetTotal { get; set; }
    public decimal VatTotal { get; set; }
    public decimal GrossTotal { get; set; }
    public int SourceLineCount { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public ICollection<InvoiceLine> Lines { get; set; } = [];
}

public sealed class InvoiceLine
{
    public Guid Id { get; set; }
    public Guid InvoiceId { get; set; }
    public Invoice Invoice { get; set; } = null!;
    public int LineNumber { get; set; }
    public string ItemName { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public decimal UnitPriceNet { get; set; }
    public decimal NetTotal { get; set; }
    public Guid VatRateId { get; set; }
    public VatRate VatRate { get; set; } = null!;
    public decimal VatRatePercent { get; set; }
    public decimal VatAmount { get; set; }
    public decimal GrossTotal { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

public sealed class ImportError
{
    public Guid Id { get; set; }
    public Guid ImportBatchId { get; set; }
    public ImportBatch ImportBatch { get; set; } = null!;
    public string Scope { get; set; } = string.Empty;
    public string ErrorCode { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public int? InvoiceIndex { get; set; }
    public int? LineIndex { get; set; }
    public string? FieldName { get; set; }
    public string? XmlPath { get; set; }
    public string? SellerTaxNumber { get; set; }
    public string? SellerName { get; set; }
    public string? InvoiceNumber { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
