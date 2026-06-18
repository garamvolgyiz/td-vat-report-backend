using VatReport.Api.Services.BulkInvoices;

namespace VatReport.Api.Tests.Unit;

public sealed class BulkInvoiceValidatorTests
{
    [Fact]
    public void Validate_valid_invoice_returns_no_errors()
    {
        var validator = new BulkInvoiceValidator();

        var (invoice, errors) = validator.Validate(CreateInvoice(), new HashSet<decimal> { 27m });

        Assert.NotNull(invoice);
        Assert.Empty(errors);
    }

    [Fact]
    public void Validate_inactive_vat_rate_returns_invalid_vat_rate()
    {
        var validator = new BulkInvoiceValidator();

        var (invoice, errors) = validator.Validate(CreateInvoice(), new HashSet<decimal> { 5m });

        Assert.Null(invoice);
        Assert.Contains(errors, error => error.ErrorCode == "invalid_vat_rate" && error.Scope == "line");
    }

    [Fact]
    public void Address_hash_reuses_normalized_address()
    {
        var left = new ValidatedAddress("seller", "HU", "1111", "Budapest", "Example street 1.", null, null);
        var right = new ValidatedAddress("seller", "hu", " 1111 ", "budapest", "example street 1.", null, null);

        Assert.Equal(
            BulkInvoiceImportService.ComputeAddressHash(left),
            BulkInvoiceImportService.ComputeAddressHash(right));
    }

    private static ParsedInvoice CreateInvoice()
    {
        return new ParsedInvoice(
            1,
            "outbound",
            "OUT-1",
            "2026-06-18",
            "2026-06-18",
            "HUF",
            "1.000000",
            new ParsedTotals("100.00", "27.00", "127.00"),
            new ParsedParty("Seller Kft.", "12345678-2-42", new ParsedAddress("seller", "HU", "1111", "Budapest", "Street 1.", null, null)),
            new ParsedParty("Buyer Zrt.", null, new ParsedAddress("buyer", "HU", "2222", "Budapest", "Avenue 2.", null, null)),
            [
                new ParsedInvoiceLine(1, "1", "Item", "1.00", "100.00", "100.00", "27", "27.00", "127.00")
            ]);
    }
}
