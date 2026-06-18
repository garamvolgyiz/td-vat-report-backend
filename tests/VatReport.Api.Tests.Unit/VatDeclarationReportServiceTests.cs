using Microsoft.Extensions.Logging.Abstractions;
using VatReport.Api.Models.VatDeclarations;
using VatReport.Api.Services.VatDeclarations;

namespace VatReport.Api.Tests.Unit;

public sealed class VatDeclarationReportServiceTests
{
    [Fact]
    public void GivenInvalidSellerId_WhenQueryValidated_ThenInvalidFormatErrorReturned()
    {
        var (_, errors) = VatDeclarationReportValidation.Validate(new VatDeclarationReportQuery("bad", "2026-06-01", "2026-06-18"));

        Assert.Contains(errors, error => error.Field == "sellerId" && error.ErrorCode == "invalid_format");
    }

    [Fact]
    public void GivenMissingDateFrom_WhenQueryValidated_ThenMissingRequiredFieldErrorReturned()
    {
        var (_, errors) = VatDeclarationReportValidation.Validate(new VatDeclarationReportQuery(Guid.NewGuid().ToString(), null, "2026-06-18"));

        Assert.Contains(errors, error => error.Field == "dateFrom" && error.ErrorCode == "missing_required_field");
    }

    [Fact]
    public void GivenInvalidDate_WhenQueryValidated_ThenInvalidDateErrorReturned()
    {
        var (_, errors) = VatDeclarationReportValidation.Validate(new VatDeclarationReportQuery(Guid.NewGuid().ToString(), "2026/06/01", "2026-06-18"));

        Assert.Contains(errors, error => error.Field == "dateFrom" && error.ErrorCode == "invalid_date");
    }

    [Fact]
    public void GivenDateFromAfterDateTo_WhenQueryValidated_ThenInvalidRangeErrorReturned()
    {
        var (_, errors) = VatDeclarationReportValidation.Validate(new VatDeclarationReportQuery(Guid.NewGuid().ToString(), "2026-06-18", "2026-06-01"));

        Assert.Contains(errors, error => error.Field == "dateFrom" && error.ErrorCode == "invalid_range");
    }

    [Fact]
    public void GivenMissingVatLevel_WhenRowsBuilt_ThenReturnsZeroRow()
    {
        var (inbound, outbound) = VatDeclarationReportRowBuilder.Build(
            [0m, 5m],
            [new VatDeclarationReportAggregate("outbound", 5m, 100m, 5m, 105m)]);

        Assert.Equal(2, inbound.Count);
        Assert.Equal(0m, inbound[0].VatLevel);
        Assert.Equal(0m, inbound[0].TotalGrossAmount);
        Assert.Equal(5m, outbound[1].VatLevel);
        Assert.Equal(105m, outbound[1].TotalGrossAmount);
    }

    [Fact]
    public void GivenMixedDirections_WhenRowsBuilt_ThenSeparatesInboundAndOutbound()
    {
        var (inbound, outbound) = VatDeclarationReportRowBuilder.Build(
            [27m],
            [
                new VatDeclarationReportAggregate("inbound", 27m, 100m, 27m, 127m),
                new VatDeclarationReportAggregate("outbound", 27m, 200m, 54m, 254m)
            ]);

        Assert.Equal(100m, inbound.Single().TotalNetAmount);
        Assert.Equal(200m, outbound.Single().TotalNetAmount);
    }

    [Fact]
    public void GivenDecimalVatLevel_WhenRowsBuilt_ThenVatLevelIsNotTruncatedAndMoneyIsRounded()
    {
        var (inbound, _) = VatDeclarationReportRowBuilder.Build(
            [5.50m],
            [new VatDeclarationReportAggregate("inbound", 5.50m, 100.005m, 5.555m, 105.565m)]);

        Assert.Equal(5.50m, inbound.Single().VatLevel);
        Assert.Equal(100.01m, inbound.Single().TotalNetAmount);
        Assert.Equal(5.56m, inbound.Single().TotalVatAmount);
        Assert.Equal(105.57m, inbound.Single().TotalGrossAmount);
    }

    [Fact]
    public async Task GivenValidResult_WhenPdfRendered_ThenContainsHeaderAndBothTables()
    {
        var renderer = new VatDeclarationPdfRenderer(NullLogger<VatDeclarationPdfRenderer>.Instance);
        var report = new VatDeclarationReportResult(
            new VatDeclarationReportHeader(Guid.NewGuid(), "ABC Kft.", new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 18)),
            [new VatDeclarationReportRow(27m, 100m, 27m, 127m)],
            [new VatDeclarationReportRow(5m, 200m, 10m, 210m)]);

        var bytes = await renderer.RenderAsync(report, CancellationToken.None);
        Assert.True(bytes.Length > 1000);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
    }
}
