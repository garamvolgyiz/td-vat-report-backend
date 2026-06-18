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

        var result = await service.GenerateAsync(new BulkInvoiceTemplateQuery("2", "3"), CancellationToken.None);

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

        var result = await service.GenerateAsync(new BulkInvoiceTemplateQuery("1", "1"), CancellationToken.None);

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

        var result = await service.GenerateAsync(new BulkInvoiceTemplateQuery("3", "4"), CancellationToken.None);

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

        var result = await service.GenerateAsync(new BulkInvoiceTemplateQuery("1", "1"), CancellationToken.None);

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

        var result = await service.GenerateAsync(new BulkInvoiceTemplateQuery("0", "101"), CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Field == "numberOfInvoices" && error.ErrorCode == "invalid_range");
        Assert.Contains(result.Errors, error => error.Field == "maxNumberOfLinesPerInvoice" && error.ErrorCode == "invalid_range");
    }

    [Fact]
    public async Task GivenInvalidFormat_WhenQueryValidated_ThenInvalidFormatErrorReturned()
    {
        var service = CreateService([27m], new MinRandom());

        var result = await service.GenerateAsync(new BulkInvoiceTemplateQuery("abc", "1"), CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Field == "numberOfInvoices" && error.ErrorCode == "invalid_format");
    }

    [Fact]
    public async Task GivenNoActiveVatRates_WhenGenerated_ThenMissingVatRatesErrorReturned()
    {
        var service = CreateService([], new MinRandom());

        var result = await service.GenerateAsync(new BulkInvoiceTemplateQuery("1", "1"), CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.ErrorCode == "missing_vat_rates");
    }

    private static BulkInvoiceTemplateService CreateService(decimal[] vatRates, IBulkInvoiceTemplateRandom random)
    {
        return new BulkInvoiceTemplateService(
            new StubVatRateProvider(vatRates),
            random,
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
}
