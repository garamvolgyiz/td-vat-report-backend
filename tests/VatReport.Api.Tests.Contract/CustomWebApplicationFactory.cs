using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VatReport.Api.Models.BulkInvoices;
using VatReport.Api.Services.BulkInvoices;
using VatReport.Api.Services;

namespace VatReport.Api.Tests.Contract;

public sealed class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    public HttpClient CreateApiClient(bool databaseHealthy)
    {
        return WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");

            builder.ConfigureAppConfiguration((_, configurationBuilder) =>
            {
                configurationBuilder.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Authentication:Enabled"] = "false",
                    ["ConnectionStrings:Postgres"] = "Host=localhost;Port=5432;Database=vat_report;Username=vat_report;Password=change_me",
                    ["Api:Port"] = "5003"
                });
            });

            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IDatabaseReadinessCheck>();
                services.AddSingleton<IDatabaseReadinessCheck>(_ => new StubDatabaseReadinessCheck(() => databaseHealthy));
                services.RemoveAll<IBulkInvoiceImportService>();
                services.AddSingleton<IBulkInvoiceImportService, StubBulkInvoiceImportService>();
                services.RemoveAll<IBulkInvoiceTemplateService>();
                services.AddSingleton<IBulkInvoiceTemplateService, StubBulkInvoiceTemplateService>();
            });
        }).CreateClient();
    }

    private sealed class StubDatabaseReadinessCheck(Func<bool> isHealthy) : IDatabaseReadinessCheck
    {
        public Task<bool> IsHealthyAsync(CancellationToken cancellationToken) => Task.FromResult(isHealthy());
    }

    private sealed class StubBulkInvoiceImportService : IBulkInvoiceImportService
    {
        public async Task<BulkInvoiceImportResponse> ImportAsync(Stream xmlStream, string fileName, string? idempotencyKey, CancellationToken cancellationToken)
        {
            using var reader = new StreamReader(xmlStream);
            _ = await reader.ReadToEndAsync(cancellationToken);

            return new BulkInvoiceImportResponse(
                Guid.Parse("8b9f5d2c-7d1d-4a72-9f8f-2b7fdb6a1f27"),
                fileName,
                "completed",
                new BulkInvoiceImportSummary(1, 1, 0, 0, 1),
                []);
        }
    }

    private sealed class StubBulkInvoiceTemplateService : IBulkInvoiceTemplateService
    {
        public Task<BulkInvoiceTemplateResult> GenerateAsync(BulkInvoiceTemplateQuery query, CancellationToken cancellationToken)
        {
            if (!int.TryParse(query.NumberOfInvoices, out var numberOfInvoices))
            {
                return Task.FromResult(BulkInvoiceTemplateResult.Failed([
                    new BulkInvoiceTemplateError("numberOfInvoices", "invalid_format", "Number of invoices must be an integer.")
                ]));
            }

            if (numberOfInvoices is < 1 or > 1000)
            {
                return Task.FromResult(BulkInvoiceTemplateResult.Failed([
                    new BulkInvoiceTemplateError("numberOfInvoices", "invalid_range", "Number of invoices must be between 1 and 1000.")
                ]));
            }

            var invoiceNumberPrefix = query.InvoiceNumberPrefix?.Trim() ?? string.Empty;
            if (invoiceNumberPrefix.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not ('.' or '_' or '/' or '-')))
            {
                return Task.FromResult(BulkInvoiceTemplateResult.Failed([
                    new BulkInvoiceTemplateError("invoiceNumberPrefix", "invalid_format", "Invoice number prefix may contain letters, digits, '.', '_', '/', and '-' only.")
                ]));
            }

            const string xml = """
                <?xml version="1.0" encoding="utf-8"?>
                <VatDeclarationImport version="1.0"><invoices><invoice><direction>outbound</direction><invoiceNumber>{0}OUT-2026-0001</invoiceNumber><issueDate>2026-06-18</issueDate><performanceDate>2026-06-18</performanceDate><currency>HUF</currency><exchangeRate>1.000000</exchangeRate><totals><netTotal>100.00</netTotal><vatTotal>27.00</vatTotal><grossTotal>127.00</grossTotal></totals><seller><name>Generated Seller Kft.</name><taxNumber>12345678-2-42</taxNumber><address><addressRole>seller</addressRole><countryCode>HU</countryCode><postalCode>1111</postalCode><city>Budapest</city><line1>Example street 1.</line1></address></seller><buyer><name>Generated Buyer Zrt.</name><taxNumber>87654321-1-42</taxNumber><address><addressRole>buyer</addressRole><countryCode>HU</countryCode><postalCode>2222</postalCode><city>Budapest</city><line1>Example avenue 2.</line1></address></buyer><lines><line><lineNumber>1</lineNumber><name>Generated item</name><quantity>1.00</quantity><unitPriceNet>100.00</unitPriceNet><netTotal>100.00</netTotal><vatRate>27</vatRate><vatAmount>27.00</vatAmount><grossTotal>127.00</grossTotal></line></lines></invoice></invoices></VatDeclarationImport>
                """;

            return Task.FromResult(BulkInvoiceTemplateResult.Ok(string.Format(System.Globalization.CultureInfo.InvariantCulture, xml, invoiceNumberPrefix)));
        }
    }
}
