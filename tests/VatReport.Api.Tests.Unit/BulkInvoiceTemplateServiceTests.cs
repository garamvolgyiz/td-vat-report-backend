using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using VatReport.Api.Models.BulkInvoices;
using VatReport.Api.Services.BulkInvoices;

namespace VatReport.Api.Tests.Unit;

public sealed class BulkInvoiceTemplateServiceTests
{
    [Fact]
    public async Task GivenValidRequest_WhenTemplateGenerated_ThenXmlPassesImportValidator()
    {
        var service = CreateService([27m], new MinRandom());

        var result = await service.GenerateAsync(new BulkInvoiceTemplateQuery("2", "3", null), CancellationToken.None);

        Assert.True(result.Success);
        var parser = new BulkInvoiceXmlParser();
        var validator = new BulkInvoiceValidator();
        var (document, parseErrors) = parser.Parse(Encoding.UTF8.GetBytes(result.Xml!));
        Assert.Empty(parseErrors);
        Assert.NotNull(document);
        Assert.All(document!.Invoices, invoice =>
        {
            var (_, errors) = validator.Validate(invoice, new HashSet<decimal> { 27m });
            Assert.Empty(errors);
        });
    }

    [Fact]
    public async Task GivenMinCounts_WhenTemplateGenerated_ThenOneInvoiceWithOneLineExists()
    {
        var service = CreateService([27m], new MinRandom());

        var result = await service.GenerateAsync(new BulkInvoiceTemplateQuery("1", "1", null), CancellationToken.None);

        var (document, errors) = new BulkInvoiceXmlParser().Parse(Encoding.UTF8.GetBytes(result.Xml!));
        Assert.True(result.Success);
        Assert.Empty(errors);
        Assert.Single(document!.Invoices);
        Assert.Single(document.Invoices[0].Lines);
        Assert.Equal("1", document.Invoices[0].Lines[0].LineNumber);
    }

    [Fact]
    public async Task GivenMaxCounts_WhenTemplateGenerated_ThenCountersAndXmlAreConsistent()
    {
        var service = CreateService([27m], new MaxRandom());

        var result = await service.GenerateAsync(new BulkInvoiceTemplateQuery("3", "4", null), CancellationToken.None);

        var (document, errors) = new BulkInvoiceXmlParser().Parse(Encoding.UTF8.GetBytes(result.Xml!));
        Assert.True(result.Success);
        Assert.Empty(errors);
        Assert.Equal(3, document!.Invoices.Count);
        Assert.All(document.Invoices, invoice => Assert.Equal(4, invoice.Lines.Count));
    }

    [Fact]
    public async Task GivenVatRateZero_WhenLineGenerated_ThenVatAmountIsZero()
    {
        var service = CreateService([0m], new MinRandom());

        var result = await service.GenerateAsync(new BulkInvoiceTemplateQuery("1", "1", null), CancellationToken.None);

        var (document, _) = new BulkInvoiceXmlParser().Parse(Encoding.UTF8.GetBytes(result.Xml!));
        var line = document!.Invoices[0].Lines[0];
        Assert.Equal("0", line.VatRate);
        Assert.Equal("0.00", line.VatAmount);
        Assert.Equal(line.NetTotal, line.GrossTotal);
    }

    [Fact]
    public async Task GivenInvalidRange_WhenQueryValidated_ThenInvalidRangeErrorReturned()
    {
        var service = CreateService([27m], new MinRandom());

        var result = await service.GenerateAsync(new BulkInvoiceTemplateQuery("0", "101", null), CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Field == "numberOfInvoices" && error.ErrorCode == "invalid_range");
        Assert.Contains(result.Errors, error => error.Field == "maxNumberOfLinesPerInvoice" && error.ErrorCode == "invalid_range");
    }

    [Fact]
    public async Task GivenInvalidFormat_WhenQueryValidated_ThenInvalidFormatErrorReturned()
    {
        var service = CreateService([27m], new MinRandom());

        var result = await service.GenerateAsync(new BulkInvoiceTemplateQuery("abc", "1", null), CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Field == "numberOfInvoices" && error.ErrorCode == "invalid_format");
    }

    [Fact]
    public async Task GivenNoActiveVatRates_WhenGenerated_ThenMissingVatRatesErrorReturned()
    {
        var service = CreateService([], new MinRandom());

        var result = await service.GenerateAsync(new BulkInvoiceTemplateQuery("1", "1", null), CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.ErrorCode == "missing_vat_rates");
    }

    [Fact]
    public async Task GivenInvoiceNumberPrefix_WhenTemplateGenerated_ThenInvoiceNumbersStartWithPrefix()
    {
        var service = CreateService([27m], new MinRandom());

        var result = await service.GenerateAsync(new BulkInvoiceTemplateQuery("1", "1", " TEST- "), CancellationToken.None);

        var (document, errors) = new BulkInvoiceXmlParser().Parse(Encoding.UTF8.GetBytes(result.Xml!));
        Assert.True(result.Success);
        Assert.Empty(errors);
        Assert.StartsWith("TEST-", document!.Invoices[0].InvoiceNumber);
        Assert.Equal("TEST-OUT-2026-0001", document.Invoices[0].InvoiceNumber);
    }

    [Fact]
    public async Task GivenInvalidInvoiceNumberPrefix_WhenQueryValidated_ThenInvalidFormatErrorReturned()
    {
        var service = CreateService([27m], new MinRandom());

        var result = await service.GenerateAsync(new BulkInvoiceTemplateQuery("1", "1", "BAD PREFIX"), CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Field == "invoiceNumberPrefix" && error.ErrorCode == "invalid_format");
    }

    [Fact]
    public async Task GivenLongInvoiceNumberPrefix_WhenQueryValidated_ThenInvalidRangeErrorReturned()
    {
        var service = CreateService([27m], new MinRandom());

        var result = await service.GenerateAsync(new BulkInvoiceTemplateQuery("1", "1", "ABCDEFGHIJKLMNOPQRSTU"), CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Field == "invoiceNumberPrefix" && error.ErrorCode == "invalid_range");
    }

    [Fact]
    public async Task GivenIssueDate_WhenTemplateGenerated_ThenEveryInvoiceUsesRequestedIssueDate()
    {
        var service = CreateService([27m], new MinRandom());

        var result = await service.GenerateAsync(new BulkInvoiceTemplateQuery("2", "1", null, "2026-06-01"), CancellationToken.None);

        var (document, errors) = new BulkInvoiceXmlParser().Parse(Encoding.UTF8.GetBytes(result.Xml!));
        Assert.True(result.Success);
        Assert.Empty(errors);
        Assert.All(document!.Invoices, invoice => Assert.Equal("2026-06-01", invoice.IssueDate));
    }

    [Fact]
    public async Task GivenIssueDateRange_WhenTemplateGenerated_ThenEachInvoiceIssueDateIsInsideRange()
    {
        var service = CreateService([27m], new MaxRandom());

        var result = await service.GenerateAsync(new BulkInvoiceTemplateQuery("2", "1", null, null, "2026-06-01", "2026-06-18"), CancellationToken.None);

        var (document, errors) = new BulkInvoiceXmlParser().Parse(Encoding.UTF8.GetBytes(result.Xml!));
        Assert.True(result.Success);
        Assert.Empty(errors);
        Assert.All(document!.Invoices, invoice => Assert.Equal("2026-06-18", invoice.IssueDate));
    }

    [Fact]
    public async Task GivenNoIssueDateParameter_WhenTemplateGenerated_ThenIssueDateUsesCurrentUtcDate()
    {
        var service = CreateService([27m], new MinRandom());

        var result = await service.GenerateAsync(new BulkInvoiceTemplateQuery("1", "1", null), CancellationToken.None);

        var (document, errors) = new BulkInvoiceXmlParser().Parse(Encoding.UTF8.GetBytes(result.Xml!));
        Assert.True(result.Success);
        Assert.Empty(errors);
        Assert.Equal("2026-06-18", document!.Invoices[0].IssueDate);
    }

    [Fact]
    public async Task GivenInvalidIssueDate_WhenQueryValidated_ThenInvalidDateErrorReturned()
    {
        var service = CreateService([27m], new MinRandom());

        var result = await service.GenerateAsync(new BulkInvoiceTemplateQuery("1", "1", null, "2026/06/18"), CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Field == "issueDate" && error.ErrorCode == "invalid_date");
    }

    [Fact]
    public async Task GivenPartialIssueDateRange_WhenQueryValidated_ThenMissingRequiredFieldErrorReturned()
    {
        var service = CreateService([27m], new MinRandom());

        var result = await service.GenerateAsync(new BulkInvoiceTemplateQuery("1", "1", null, null, "2026-06-01"), CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Field == "issueDateTo" && error.ErrorCode == "missing_required_field");
    }

    [Fact]
    public async Task GivenIssueDateAndRange_WhenQueryValidated_ThenInvalidCombinationErrorReturned()
    {
        var service = CreateService([27m], new MinRandom());

        var result = await service.GenerateAsync(new BulkInvoiceTemplateQuery("1", "1", null, "2026-06-18", "2026-06-01", "2026-06-18"), CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Field == "issueDate" && error.ErrorCode == "invalid_combination");
    }

    [Fact]
    public async Task GivenIssueDateFromAfterIssueDateTo_WhenQueryValidated_ThenInvalidRangeErrorReturned()
    {
        var service = CreateService([27m], new MinRandom());

        var result = await service.GenerateAsync(new BulkInvoiceTemplateQuery("1", "1", null, null, "2026-06-18", "2026-06-01"), CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Field == "issueDateFrom" && error.ErrorCode == "invalid_range");
    }

    private static BulkInvoiceTemplateService CreateService(decimal[] vatRates, IBulkInvoiceTemplateRandom random)
    {
        return new BulkInvoiceTemplateService(
            new StubVatRateProvider(vatRates),
            random,
            new FixedTimeProvider(),
            new BulkInvoiceXmlParser(),
            new BulkInvoiceValidator(),
            NullLogger<BulkInvoiceTemplateService>.Instance);
    }

    private sealed class StubVatRateProvider(decimal[] vatRates) : IBulkInvoiceTemplateVatRateProvider
    {
        public Task<IReadOnlyList<BulkInvoiceTemplateVatRate>> GetActiveVatRatesAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult<IReadOnlyList<BulkInvoiceTemplateVatRate>>(
                vatRates.Select(rate => new BulkInvoiceTemplateVatRate(rate)).ToArray());
        }
    }

    private sealed class MinRandom : IBulkInvoiceTemplateRandom
    {
        public int Next(int minValue, int maxValue) => minValue;
    }

    private sealed class MaxRandom : IBulkInvoiceTemplateRandom
    {
        public int Next(int minValue, int maxValue) => maxValue - 1;
    }

    private sealed class FixedTimeProvider : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return new DateTimeOffset(2026, 6, 18, 12, 0, 0, TimeSpan.Zero);
        }
    }
}
