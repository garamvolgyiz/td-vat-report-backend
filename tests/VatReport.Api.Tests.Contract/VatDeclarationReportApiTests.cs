using System.Net;
using System.Net.Http.Json;
using VatReport.Api.Models.VatDeclarations;

namespace VatReport.Api.Tests.Contract;

public sealed class VatDeclarationReportApiTests : IClassFixture<CustomWebApplicationFactory>
{
    private const string KnownSellerId = "8c4e5d7c-5bb1-4af2-9a19-c4c8d1df7ce2";
    private readonly CustomWebApplicationFactory factory;

    public VatDeclarationReportApiTests(CustomWebApplicationFactory factory)
    {
        this.factory = factory;
    }

    [Fact]
    public async Task Sellers_returns_seller_list_response()
    {
        var client = factory.CreateApiClient(true);

        var response = await client.GetAsync("/api/v1/sellers");
        var payload = await response.Content.ReadFromJsonAsync<SellerListResponse>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(payload);
        Assert.Contains(payload!.Items, item => item.Id.ToString() == KnownSellerId && item.TaxNumber == "12345678-2-42");
    }

    [Fact]
    public async Task Report_returns_vat_declaration_report_result()
    {
        var client = factory.CreateApiClient(true);

        var response = await client.GetAsync($"/api/v1/vat-declarations/report?sellerId={KnownSellerId}&dateFrom=2026-06-01&dateTo=2026-06-18");
        var payload = await response.Content.ReadFromJsonAsync<VatDeclarationReportResult>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(payload);
        Assert.Equal("ABC Kft.", payload!.Header.SellerName);
        Assert.Equal(new DateOnly(2026, 6, 1), payload.Header.DateFrom);
        Assert.Equal(13125m, payload.Inbound.Single().TotalGrossAmount);
        Assert.Equal(26250m, payload.Outbound.Single().TotalGrossAmount);
    }

    [Fact]
    public async Task Report_returns_bad_request_for_invalid_query()
    {
        var client = factory.CreateApiClient(true);

        var response = await client.GetAsync("/api/v1/vat-declarations/report?sellerId=bad&dateFrom=2026-06-01&dateTo=2026-06-18");
        var payload = await response.Content.ReadFromJsonAsync<VatDeclarationReportErrorResponse>();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotNull(payload);
        Assert.Contains(payload!.Errors, error => error.Field == "sellerId" && error.ErrorCode == "invalid_format");
    }

    [Fact]
    public async Task Report_returns_not_found_for_unknown_seller()
    {
        var client = factory.CreateApiClient(true);

        var response = await client.GetAsync($"/api/v1/vat-declarations/report?sellerId={Guid.NewGuid()}&dateFrom=2026-06-01&dateTo=2026-06-18");
        var payload = await response.Content.ReadFromJsonAsync<VatDeclarationReportErrorResponse>();

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.NotNull(payload);
        Assert.Contains(payload!.Errors, error => error.Field == "sellerId" && error.ErrorCode == "seller_not_found");
    }

    [Fact]
    public async Task Pdf_returns_application_pdf_attachment()
    {
        var client = factory.CreateApiClient(true);

        var response = await client.GetAsync($"/api/v1/vat-declarations/report/pdf?sellerId={KnownSellerId}&dateFrom=2026-06-01&dateTo=2026-06-18");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment; filename=vat-declaration-report.pdf; filename*=UTF-8''vat-declaration-report.pdf", response.Content.Headers.ContentDisposition?.ToString());
        Assert.StartsWith("%PDF-1.4", body);
    }

    [Fact]
    public async Task OpenApi_document_exposes_vat_declaration_report_endpoints()
    {
        var client = factory.CreateApiClient(true);

        var response = await client.GetAsync("/swagger/v1/swagger.json");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("/api/v1/sellers", body);
        Assert.Contains("/api/v1/vat-declarations/report", body);
        Assert.Contains("/api/v1/vat-declarations/report/pdf", body);
        Assert.Contains("VatDeclarationReportResult", body);
        Assert.Contains("VatDeclarationReportErrorResponse", body);
        Assert.Contains("application/pdf", body);
    }
}
