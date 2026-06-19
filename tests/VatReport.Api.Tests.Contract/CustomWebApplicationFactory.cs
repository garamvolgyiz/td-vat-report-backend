using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Globalization;
using System.Text;
using VatReport.Api.Models.BulkInvoices;
using VatReport.Api.Models.VatDeclarations;
using VatReport.Api.Services.BulkInvoices;
using VatReport.Api.Services;
using VatReport.Api.Services.VatDeclarations;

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
                    ["Api:Port"] = "5003",
                    ["Cors:AllowedOrigins:0"] = "http://localhost:3000",
                    ["Cors:AllowedOrigins:1"] = "http://127.0.0.1:3000"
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
                services.RemoveAll<IVatDeclarationReportService>();
                services.AddSingleton<IVatDeclarationReportService, StubVatDeclarationReportService>();
                services.RemoveAll<IVatDeclarationPdfRenderer>();
                services.AddSingleton<IVatDeclarationPdfRenderer, StubVatDeclarationPdfRenderer>();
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

            var issueDateResult = ResolveIssueDate(query);
            if (issueDateResult.Error is not null)
            {
                return Task.FromResult(BulkInvoiceTemplateResult.Failed([issueDateResult.Error]));
            }

            const string xml = """
                <?xml version="1.0" encoding="utf-8"?>
                <VatDeclarationImport version="1.0"><invoices><invoice><direction>outbound</direction><invoiceNumber>{0}OUT-2026-0001</invoiceNumber><issueDate>{1}</issueDate><performanceDate>2026-06-18</performanceDate><currency>HUF</currency><exchangeRate>1.000000</exchangeRate><totals><netTotal>100.00</netTotal><vatTotal>27.00</vatTotal><grossTotal>127.00</grossTotal></totals><seller><name>Generated Seller Kft.</name><taxNumber>12345678-2-42</taxNumber><address><addressRole>seller</addressRole><countryCode>HU</countryCode><postalCode>1111</postalCode><city>Budapest</city><line1>Example street 1.</line1></address></seller><buyer><name>Generated Buyer Zrt.</name><taxNumber>87654321-1-42</taxNumber><address><addressRole>buyer</addressRole><countryCode>HU</countryCode><postalCode>2222</postalCode><city>Budapest</city><line1>Example avenue 2.</line1></address></buyer><lines><line><lineNumber>1</lineNumber><name>Generated item</name><quantity>1.00</quantity><unitPriceNet>100.00</unitPriceNet><netTotal>100.00</netTotal><vatRate>27</vatRate><vatAmount>27.00</vatAmount><grossTotal>127.00</grossTotal></line></lines></invoice></invoices></VatDeclarationImport>
                """;

            return Task.FromResult(BulkInvoiceTemplateResult.Ok(string.Format(CultureInfo.InvariantCulture, xml, invoiceNumberPrefix, issueDateResult.IssueDate)));
        }

        private static (string IssueDate, BulkInvoiceTemplateError? Error) ResolveIssueDate(BulkInvoiceTemplateQuery query)
        {
            var hasIssueDate = !string.IsNullOrWhiteSpace(query.IssueDate);
            var hasIssueDateFrom = !string.IsNullOrWhiteSpace(query.IssueDateFrom);
            var hasIssueDateTo = !string.IsNullOrWhiteSpace(query.IssueDateTo);

            if (hasIssueDate && !DateOnly.TryParseExact(query.IssueDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            {
                return ("", new BulkInvoiceTemplateError("issueDate", "invalid_date", "issueDate must be a valid ISO date in yyyy-MM-dd format."));
            }

            if (hasIssueDate && (hasIssueDateFrom || hasIssueDateTo))
            {
                return ("", new BulkInvoiceTemplateError("issueDate", "invalid_combination", "Issue date cannot be combined with issue date range parameters."));
            }

            if (hasIssueDateFrom != hasIssueDateTo)
            {
                return ("", new BulkInvoiceTemplateError(hasIssueDateFrom ? "issueDateTo" : "issueDateFrom", "missing_required_field", "Issue date from and issue date to must be provided together."));
            }

            if (hasIssueDate)
            {
                return (query.IssueDate!.Trim(), null);
            }

            if (hasIssueDateFrom && hasIssueDateTo)
            {
                if (!DateOnly.TryParseExact(query.IssueDateFrom, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var issueDateFrom))
                {
                    return ("", new BulkInvoiceTemplateError("issueDateFrom", "invalid_date", "issueDateFrom must be a valid ISO date in yyyy-MM-dd format."));
                }

                if (!DateOnly.TryParseExact(query.IssueDateTo, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var issueDateTo))
                {
                    return ("", new BulkInvoiceTemplateError("issueDateTo", "invalid_date", "issueDateTo must be a valid ISO date in yyyy-MM-dd format."));
                }

                if (issueDateFrom > issueDateTo)
                {
                    return ("", new BulkInvoiceTemplateError("issueDateFrom", "invalid_range", "Issue date from must be less than or equal to issue date to."));
                }

                return (query.IssueDateFrom!.Trim(), null);
            }

            return ("2026-06-18", null);
        }
    }

    private sealed class StubVatDeclarationReportService : IVatDeclarationReportService
    {
        private static readonly Guid KnownSellerId = Guid.Parse("8c4e5d7c-5bb1-4af2-9a19-c4c8d1df7ce2");

        public Task<SellerListResponse> ListSellersAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult(new SellerListResponse([
                new SellerListItemDto(KnownSellerId, "ABC Kft.", "12345678-2-42"),
                new SellerListItemDto(Guid.Parse("b2f1a9c8-03cc-47aa-8dbe-7d6f1f6c2d91"), "Sample Trade Zrt.", "22334455-2-42")
            ]));
        }

        public Task<VatDeclarationReportServiceResult> GenerateReportAsync(VatDeclarationReportQuery query, CancellationToken cancellationToken)
        {
            var (request, errors) = VatDeclarationReportValidation.Validate(query);
            if (request is null)
            {
                return Task.FromResult(VatDeclarationReportServiceResult.BadRequest(errors));
            }

            if (request.SellerId != KnownSellerId)
            {
                return Task.FromResult(VatDeclarationReportServiceResult.NotFound(
                    new VatDeclarationReportError("sellerId", "seller_not_found", "Seller was not found.")));
            }

            var report = new VatDeclarationReportResult(
                new VatDeclarationReportHeader(KnownSellerId, "ABC Kft.", request.DateFrom, request.DateTo),
                [new VatDeclarationReportRow(5m, 12500m, 625m, 13125m)],
                [new VatDeclarationReportRow(5m, 25000m, 1250m, 26250m)]);

            return Task.FromResult(VatDeclarationReportServiceResult.Ok(report));
        }
    }

    private sealed class StubVatDeclarationPdfRenderer : IVatDeclarationPdfRenderer
    {
        public Task<byte[]> RenderAsync(VatDeclarationReportResult report, CancellationToken cancellationToken)
        {
            return Task.FromResult(Encoding.ASCII.GetBytes("%PDF-1.4\nABC Kft.\nInbound\nOutbound\n%%EOF"));
        }
    }
}
