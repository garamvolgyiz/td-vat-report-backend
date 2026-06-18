using System.Xml;
using System.Xml.Linq;
using VatReport.Api.Models.BulkInvoices;

namespace VatReport.Api.Services.BulkInvoices;

public sealed class BulkInvoiceXmlParser
{
    public (ParsedBulkInvoiceDocument? Document, IReadOnlyList<BulkInvoiceImportError> Errors) Parse(byte[] payload)
    {
        if (payload.Length == 0 || payload.All(b => char.IsWhiteSpace((char)b)))
        {
            return (null, [BulkInvoiceImportErrorFactory.File("empty_file", "XML document is empty.")]);
        }

        XDocument document;
        try
        {
            using var stream = new MemoryStream(payload);
            using var reader = XmlReader.Create(stream, new XmlReaderSettings
            {
                Async = false,
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null
            });

            document = XDocument.Load(reader, LoadOptions.None);
        }
        catch (XmlException)
        {
            return (null, [BulkInvoiceImportErrorFactory.File("invalid_xml", "XML document is not well formed.")]);
        }

        if (document.Root is null || document.Root.Name.LocalName != "VatDeclarationImport" || !string.IsNullOrEmpty(document.Root.Name.NamespaceName))
        {
            return (null, [BulkInvoiceImportErrorFactory.File("invalid_root", "Root element must be VatDeclarationImport.")]);
        }

        var version = Trim(document.Root.Attribute("version")?.Value);
        if (string.IsNullOrWhiteSpace(version))
        {
            return (null, [BulkInvoiceImportErrorFactory.File("missing_version", "Root version attribute is required.")]);
        }

        if (version != "1.0")
        {
            return (null, [BulkInvoiceImportErrorFactory.File("unsupported_version", "Only VatDeclarationImport version 1.0 is supported.")]);
        }

        var structureErrors = ValidateChildren(document.Root, ["invoices"], "/VatDeclarationImport");
        if (structureErrors.Count > 0)
        {
            return (null, structureErrors);
        }

        var invoicesElement = document.Root.Element("invoices");
        if (invoicesElement is null)
        {
            return (null, [BulkInvoiceImportErrorFactory.File("missing_invoices", "The invoices element is required.")]);
        }

        structureErrors = ValidateChildren(invoicesElement, invoicesElement.Elements().Select(_ => "invoice").ToArray(), "/VatDeclarationImport/invoices");
        if (structureErrors.Count > 0)
        {
            return (null, structureErrors);
        }

        var invoiceElements = invoicesElement.Elements("invoice").ToArray();
        if (invoiceElements.Length == 0)
        {
            return (null, [BulkInvoiceImportErrorFactory.File("missing_invoice", "At least one invoice is required.")]);
        }

        var invoices = new List<ParsedInvoice>(invoiceElements.Length);
        for (var i = 0; i < invoiceElements.Length; i++)
        {
            var invoice = invoiceElements[i];
            structureErrors = ValidateChildren(invoice, ["direction", "invoiceNumber", "issueDate", "performanceDate", "currency", "exchangeRate", "totals", "seller", "buyer", "lines"], $"/VatDeclarationImport/invoices/invoice[{i + 1}]");
            if (structureErrors.Count > 0)
            {
                return (null, structureErrors);
            }

            var totals = invoice.Element("totals");
            var seller = invoice.Element("seller");
            var buyer = invoice.Element("buyer");
            var lines = invoice.Element("lines");
            if (totals is null || seller is null || buyer is null || lines is null)
            {
                return (null, [BulkInvoiceImportErrorFactory.File("missing_required_element", "Invoice is missing a required element.")]);
            }

            structureErrors = ValidateChildren(totals, ["netTotal", "vatTotal", "grossTotal"], $"/VatDeclarationImport/invoices/invoice[{i + 1}]/totals");
            if (structureErrors.Count > 0) return (null, structureErrors);

            var parsedSeller = ParseParty(seller, i + 1, "seller", out structureErrors);
            if (structureErrors.Count > 0) return (null, structureErrors);

            var parsedBuyer = ParseParty(buyer, i + 1, "buyer", out structureErrors);
            if (structureErrors.Count > 0) return (null, structureErrors);

            structureErrors = ValidateChildren(lines, lines.Elements().Select(_ => "line").ToArray(), $"/VatDeclarationImport/invoices/invoice[{i + 1}]/lines");
            if (structureErrors.Count > 0) return (null, structureErrors);

            var parsedLines = ParseLines(lines, i + 1, out structureErrors);
            if (structureErrors.Count > 0) return (null, structureErrors);

            invoices.Add(new ParsedInvoice(
                i + 1,
                Value(invoice, "direction"),
                Value(invoice, "invoiceNumber"),
                Value(invoice, "issueDate"),
                OptionalValue(invoice, "performanceDate"),
                Value(invoice, "currency"),
                Value(invoice, "exchangeRate"),
                new ParsedTotals(Value(totals, "netTotal"), Value(totals, "vatTotal"), Value(totals, "grossTotal")),
                parsedSeller,
                parsedBuyer,
                parsedLines));
        }

        return (new ParsedBulkInvoiceDocument(invoices), []);
    }

    private static ParsedParty ParseParty(XElement element, int invoiceIndex, string partyName, out List<BulkInvoiceImportError> errors)
    {
        errors = ValidateChildren(element, ["name", "taxNumber", "address"], $"/VatDeclarationImport/invoices/invoice[{invoiceIndex}]/{partyName}");
        if (errors.Count > 0)
        {
            return new ParsedParty(string.Empty, null, EmptyAddress());
        }

        var address = element.Element("address");
        if (address is null)
        {
            errors.Add(BulkInvoiceImportErrorFactory.File("missing_address", $"{partyName} address is required."));
            return new ParsedParty(Value(element, "name"), OptionalValue(element, "taxNumber"), EmptyAddress());
        }

        errors = ValidateChildren(address, ["addressRole", "countryCode", "postalCode", "city", "line1", "line2", "line3"], $"/VatDeclarationImport/invoices/invoice[{invoiceIndex}]/{partyName}/address");
        return new ParsedParty(
            Value(element, "name"),
            OptionalValue(element, "taxNumber"),
            new ParsedAddress(
                Value(address, "addressRole"),
                Value(address, "countryCode"),
                Value(address, "postalCode"),
                Value(address, "city"),
                Value(address, "line1"),
                OptionalValue(address, "line2"),
                OptionalValue(address, "line3")));
    }

    private static IReadOnlyList<ParsedInvoiceLine> ParseLines(XElement lines, int invoiceIndex, out List<BulkInvoiceImportError> errors)
    {
        errors = [];
        var lineElements = lines.Elements("line").ToArray();
        if (lineElements.Length == 0)
        {
            errors.Add(BulkInvoiceImportErrorFactory.File("missing_line", "At least one line is required."));
            return [];
        }

        var parsedLines = new List<ParsedInvoiceLine>(lineElements.Length);
        for (var i = 0; i < lineElements.Length; i++)
        {
            var line = lineElements[i];
            errors = ValidateChildren(line, ["lineNumber", "name", "quantity", "unitPriceNet", "netTotal", "vatRate", "vatAmount", "grossTotal"], $"/VatDeclarationImport/invoices/invoice[{invoiceIndex}]/lines/line[{i + 1}]");
            if (errors.Count > 0)
            {
                return [];
            }

            parsedLines.Add(new ParsedInvoiceLine(
                i + 1,
                Value(line, "lineNumber"),
                Value(line, "name"),
                Value(line, "quantity"),
                Value(line, "unitPriceNet"),
                Value(line, "netTotal"),
                Value(line, "vatRate"),
                Value(line, "vatAmount"),
                Value(line, "grossTotal")));
        }

        return parsedLines;
    }

    private static List<BulkInvoiceImportError> ValidateChildren(XElement element, IReadOnlyList<string> expectedNames, string path)
    {
        var actualNames = element.Elements().Select(child => child.Name.LocalName).ToArray();
        if (element.Elements().Any(child => !string.IsNullOrEmpty(child.Name.NamespaceName)))
        {
            return [BulkInvoiceImportErrorFactory.File("unknown_element", "XML namespaces are not supported.", path)];
        }

        var expectedSet = expectedNames.ToHashSet(StringComparer.Ordinal);
        foreach (var name in actualNames)
        {
            if (!expectedSet.Contains(name))
            {
                return [BulkInvoiceImportErrorFactory.File("unknown_element", $"Element {name} is not supported.", path)];
            }
        }

        var filteredExpected = expectedNames.Where(name => actualNames.Contains(name, StringComparer.Ordinal)).ToArray();
        if (!actualNames.SequenceEqual(filteredExpected))
        {
            return [BulkInvoiceImportErrorFactory.File("unknown_element", "XML elements are not in the supported order.", path)];
        }

        return [];
    }

    private static string Value(XElement element, string name) => Trim(element.Element(name)?.Value);

    private static string? OptionalValue(XElement element, string name)
    {
        var value = Trim(element.Element(name)?.Value);
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    private static string Trim(string? value) => value?.Trim() ?? string.Empty;

    private static ParsedAddress EmptyAddress() => new(string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, null, null);
}
