using VatReport.Api.Services.BulkInvoices;

namespace VatReport.Api.Tests.Unit;

public sealed class BulkInvoiceXmlParserTests
{
    [Fact]
    public void Parse_valid_template_returns_two_invoices()
    {
        var parser = new BulkInvoiceXmlParser();
        var xml = File.ReadAllBytes(FindTemplatePath());

        var (document, errors) = parser.Parse(xml);

        Assert.NotNull(document);
        Assert.Empty(errors);
        Assert.Equal(2, document!.Invoices.Count);
        Assert.Equal("OUT-2026-0001", document.Invoices[0].InvoiceNumber);
    }

    [Fact]
    public void Parse_unknown_element_returns_unknown_element_error()
    {
        var parser = new BulkInvoiceXmlParser();
        var xml = """
            <VatDeclarationImport version="1.0">
              <unexpected />
            </VatDeclarationImport>
            """u8.ToArray();

        var (document, errors) = parser.Parse(xml);

        Assert.Null(document);
        Assert.Contains(errors, error => error.ErrorCode == "unknown_element");
    }

    private static string FindTemplatePath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "docs", "lld", "api", "bulk-invoice-template.xml");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException("bulk-invoice-template.xml was not found.");
    }
}
