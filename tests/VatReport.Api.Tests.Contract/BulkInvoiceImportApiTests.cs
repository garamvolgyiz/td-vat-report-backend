using System.Net;
using System.Net.Http.Json;
using System.Text;
using VatReport.Api.Models.BulkInvoices;

namespace VatReport.Api.Tests.Contract;

public sealed class BulkInvoiceImportApiTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory factory;

    public BulkInvoiceImportApiTests(CustomWebApplicationFactory factory)
    {
        this.factory = factory;
    }

    [Fact]
    public async Task Template_returns_application_xml_attachment()
    {
        var client = factory.CreateApiClient(true);

        var response = await client.GetAsync("/api/v1/bulk-invoices/template?numberOfInvoices=1&maxNumberOfLinesPerInvoice=1");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/xml; charset=utf-8", response.Content.Headers.ContentType?.ToString());
        Assert.Equal("attachment; filename=\"bulk-invoices-template.xml\"", response.Content.Headers.ContentDisposition?.ToString());
        Assert.Contains("<VatDeclarationImport version=\"1.0\">", body);
    }

    [Fact]
    public async Task Template_returns_bad_request_for_invalid_query()
    {
        var client = factory.CreateApiClient(true);

        var response = await client.GetAsync("/api/v1/bulk-invoices/template?numberOfInvoices=0&maxNumberOfLinesPerInvoice=1");
        var payload = await response.Content.ReadFromJsonAsync<BulkInvoiceTemplateErrorResponse>();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotNull(payload);
        Assert.Contains(payload!.Errors, error => error.Field == "numberOfInvoices" && error.ErrorCode == "invalid_range");
    }

    [Fact]
    public async Task Template_returns_bad_request_for_invalid_format()
    {
        var client = factory.CreateApiClient(true);

        var response = await client.GetAsync("/api/v1/bulk-invoices/template?numberOfInvoices=abc&maxNumberOfLinesPerInvoice=1");
        var payload = await response.Content.ReadFromJsonAsync<BulkInvoiceTemplateErrorResponse>();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotNull(payload);
        Assert.Contains(payload!.Errors, error => error.Field == "numberOfInvoices" && error.ErrorCode == "invalid_format");
    }

    [Fact]
    public async Task Template_applies_invoice_number_prefix()
    {
        var client = factory.CreateApiClient(true);

        var response = await client.GetAsync("/api/v1/bulk-invoices/template?numberOfInvoices=1&maxNumberOfLinesPerInvoice=1&invoiceNumberPrefix=TEST-");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("<invoiceNumber>TEST-OUT-2026-0001</invoiceNumber>", body);
    }

    [Fact]
    public async Task Template_returns_bad_request_for_invalid_invoice_number_prefix()
    {
        var client = factory.CreateApiClient(true);

        var response = await client.GetAsync("/api/v1/bulk-invoices/template?numberOfInvoices=1&maxNumberOfLinesPerInvoice=1&invoiceNumberPrefix=BAD%20PREFIX");
        var payload = await response.Content.ReadFromJsonAsync<BulkInvoiceTemplateErrorResponse>();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotNull(payload);
        Assert.Contains(payload!.Errors, error => error.Field == "invoiceNumberPrefix" && error.ErrorCode == "invalid_format");
    }

    [Fact]
    public async Task Template_applies_issue_date()
    {
        var client = factory.CreateApiClient(true);

        var response = await client.GetAsync("/api/v1/bulk-invoices/template?numberOfInvoices=1&maxNumberOfLinesPerInvoice=1&issueDate=2026-06-01");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("<issueDate>2026-06-01</issueDate>", body);
    }

    [Fact]
    public async Task Template_applies_issue_date_range()
    {
        var client = factory.CreateApiClient(true);

        var response = await client.GetAsync("/api/v1/bulk-invoices/template?numberOfInvoices=1&maxNumberOfLinesPerInvoice=1&issueDateFrom=2026-06-01&issueDateTo=2026-06-18");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("<issueDate>2026-06-01</issueDate>", body);
    }

    [Fact]
    public async Task Template_returns_bad_request_for_invalid_issue_date_combination()
    {
        var client = factory.CreateApiClient(true);

        var response = await client.GetAsync("/api/v1/bulk-invoices/template?numberOfInvoices=1&maxNumberOfLinesPerInvoice=1&issueDate=2026-06-01&issueDateFrom=2026-06-01&issueDateTo=2026-06-18");
        var payload = await response.Content.ReadFromJsonAsync<BulkInvoiceTemplateErrorResponse>();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotNull(payload);
        Assert.Contains(payload!.Errors, error => error.Field == "issueDate" && error.ErrorCode == "invalid_combination");
    }

    [Fact]
    public async Task Import_accepts_application_xml()
    {
        var client = factory.CreateApiClient(true);
        using var content = new StringContent("<VatDeclarationImport version=\"1.0\"><invoices /></VatDeclarationImport>", Encoding.UTF8, "application/xml");

        var response = await client.PostAsync("/api/v1/bulk-invoices/import", content);
        var payload = await response.Content.ReadFromJsonAsync<BulkInvoiceImportResponse>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(payload);
        Assert.Equal("completed", payload!.Status);
        Assert.Equal(1, payload.Summary.CreatedInvoices);
    }

    [Fact]
    public async Task Import_rejects_unsupported_content_type()
    {
        var client = factory.CreateApiClient(true);
        using var content = new StringContent("{}", Encoding.UTF8, "application/json");

        var response = await client.PostAsync("/api/v1/bulk-invoices/import", content);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
    }

    [Fact]
    public async Task OpenApi_document_exposes_import_endpoint()
    {
        var client = factory.CreateApiClient(true);

        var response = await client.GetAsync("/swagger/v1/swagger.json");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("/api/v1/bulk-invoices/template", body);
        Assert.Contains("/api/v1/bulk-invoices/import", body);
        Assert.Contains("invoiceNumberPrefix", body);
        Assert.Contains("issueDateFrom", body);
        Assert.Contains("multipart/form-data", body);
    }
}
