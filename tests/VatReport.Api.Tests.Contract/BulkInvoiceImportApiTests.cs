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
        Assert.Contains("/api/v1/bulk-invoices/import", body);
        Assert.Contains("multipart/form-data", body);
    }
}
