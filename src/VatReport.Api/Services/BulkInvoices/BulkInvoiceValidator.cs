using VatReport.Api.Models.BulkInvoices;

namespace VatReport.Api.Services.BulkInvoices;

public sealed class BulkInvoiceValidator
{
    private const decimal MoneyTolerance = 0.01m;

    public (ValidatedInvoice? Invoice, IReadOnlyList<BulkInvoiceImportError> Errors) Validate(ParsedInvoice invoice, IReadOnlySet<decimal> activeVatRates)
    {
        var errors = new List<BulkInvoiceImportError>();

        var direction = Required(invoice.Direction, invoice, errors, "direction");
        if (!string.IsNullOrWhiteSpace(direction) && direction is not ("inbound" or "outbound"))
        {
            errors.Add(BulkInvoiceImportErrorFactory.Invoice(invoice, "invalid_direction", "Direction must be inbound or outbound.", "direction"));
        }

        var invoiceNumber = Required(invoice.InvoiceNumber, invoice, errors, "invoiceNumber");
        if (invoiceNumber.Length > 50)
        {
            errors.Add(BulkInvoiceImportErrorFactory.Invoice(invoice, "field_too_long", "Invoice number must be at most 50 characters.", "invoiceNumber"));
        }

        if (!DateOnly.TryParseExact(invoice.IssueDate, "yyyy-MM-dd", out var issueDate))
        {
            errors.Add(BulkInvoiceImportErrorFactory.Invoice(invoice, "invalid_date", "Issue date must use yyyy-MM-dd format.", "issueDate"));
        }

        DateOnly? performanceDate = null;
        if (!string.IsNullOrWhiteSpace(invoice.PerformanceDate))
        {
            if (DateOnly.TryParseExact(invoice.PerformanceDate, "yyyy-MM-dd", out var parsedPerformanceDate))
            {
                performanceDate = parsedPerformanceDate;
            }
            else
            {
                errors.Add(BulkInvoiceImportErrorFactory.Invoice(invoice, "invalid_date", "Performance date must use yyyy-MM-dd format.", "performanceDate"));
            }
        }

        var currency = Required(invoice.Currency, invoice, errors, "currency");
        if (!string.IsNullOrWhiteSpace(currency) && currency != "HUF")
        {
            errors.Add(BulkInvoiceImportErrorFactory.Invoice(invoice, "unsupported_currency", "MVP imports accept HUF currency only.", "currency"));
        }

        var exchangeRate = ParseDecimal(invoice.ExchangeRate, invoice, errors, "exchangeRate");
        if (exchangeRate <= 0)
        {
            errors.Add(BulkInvoiceImportErrorFactory.Invoice(invoice, "invalid_amount", "Exchange rate must be greater than 0.", "exchangeRate"));
        }

        var netTotal = ParseDecimal(invoice.Totals.NetTotal, invoice, errors, "netTotal");
        var vatTotal = ParseDecimal(invoice.Totals.VatTotal, invoice, errors, "vatTotal");
        var grossTotal = ParseDecimal(invoice.Totals.GrossTotal, invoice, errors, "grossTotal");
        if (netTotal < 0 || vatTotal < 0 || grossTotal < 0 || grossTotal < netTotal)
        {
            errors.Add(BulkInvoiceImportErrorFactory.Invoice(invoice, "invalid_amount", "Invoice totals must be non-negative and gross total must be at least net total.", "totals"));
        }

        var seller = ValidateParty(invoice, invoice.Seller, "seller", errors, taxRequired: true);
        var buyer = ValidateParty(invoice, invoice.Buyer, "buyer", errors, taxRequired: false);

        var validatedLines = ValidateLines(invoice, activeVatRates, errors);
        if (validatedLines.Count > 0)
        {
            if (!Close(netTotal, validatedLines.Sum(line => line.NetTotal)) ||
                !Close(vatTotal, validatedLines.Sum(line => line.VatAmount)) ||
                !Close(grossTotal, validatedLines.Sum(line => line.GrossTotal)))
            {
                errors.Add(BulkInvoiceImportErrorFactory.Invoice(invoice, "totals_mismatch", "Invoice totals do not match line totals.", "totals"));
            }
        }

        if (errors.Count > 0)
        {
            return (null, errors);
        }

        return (new ValidatedInvoice(
            invoice.Index,
            direction,
            invoiceNumber,
            issueDate,
            performanceDate,
            currency,
            exchangeRate,
            netTotal,
            vatTotal,
            grossTotal,
            seller!,
            buyer!,
            validatedLines), []);
    }

    private static List<ValidatedInvoiceLine> ValidateLines(ParsedInvoice invoice, IReadOnlySet<decimal> activeVatRates, List<BulkInvoiceImportError> errors)
    {
        var validatedLines = new List<ValidatedInvoiceLine>();
        var lineNumbers = new HashSet<int>();

        foreach (var line in invoice.Lines)
        {
            var lineNumber = ParseInt(line.LineNumber, invoice, line, errors, "lineNumber");
            if (lineNumber <= 0)
            {
                errors.Add(BulkInvoiceImportErrorFactory.Line(invoice, line, "invalid_line_number", "Line number must be positive.", "lineNumber"));
            }
            else if (!lineNumbers.Add(lineNumber))
            {
                errors.Add(BulkInvoiceImportErrorFactory.Line(invoice, line, "duplicate_line_number", "Line number must be unique inside invoice.", "lineNumber"));
            }

            var name = Required(line.Name, invoice, line, errors, "name");
            if (name.Length > 200)
            {
                errors.Add(BulkInvoiceImportErrorFactory.Line(invoice, line, "field_too_long", "Line name must be at most 200 characters.", "name"));
            }

            var quantity = ParseDecimal(line.Quantity, invoice, line, errors, "quantity");
            var unitPriceNet = ParseDecimal(line.UnitPriceNet, invoice, line, errors, "unitPriceNet");
            var netTotal = ParseDecimal(line.NetTotal, invoice, line, errors, "netTotal");
            var vatRate = ParseDecimal(line.VatRate, invoice, line, errors, "vatRate");
            var vatAmount = ParseDecimal(line.VatAmount, invoice, line, errors, "vatAmount");
            var grossTotal = ParseDecimal(line.GrossTotal, invoice, line, errors, "grossTotal");

            if (quantity <= 0 || unitPriceNet < 0 || netTotal < 0 || vatAmount < 0 || grossTotal < netTotal)
            {
                errors.Add(BulkInvoiceImportErrorFactory.Line(invoice, line, "invalid_amount", "Line amounts must be non-negative and quantity must be greater than 0.", "quantity"));
            }

            if (!activeVatRates.Contains(vatRate))
            {
                errors.Add(BulkInvoiceImportErrorFactory.Line(invoice, line, "invalid_vat_rate", $"VAT rate {vatRate:g} is not configured.", "vatRate"));
            }

            if (!Close(netTotal, quantity * unitPriceNet) ||
                !Close(vatAmount, netTotal * vatRate / 100m) ||
                !Close(grossTotal, netTotal + vatAmount))
            {
                errors.Add(BulkInvoiceImportErrorFactory.Line(invoice, line, "totals_mismatch", "Line totals do not match quantity, unit price, and VAT rate.", "totals"));
            }

            validatedLines.Add(new ValidatedInvoiceLine(line.Index, lineNumber, name, quantity, unitPriceNet, netTotal, vatRate, vatAmount, grossTotal));
        }

        return validatedLines;
    }

    private static ValidatedParty? ValidateParty(ParsedInvoice invoice, ParsedParty party, string role, List<BulkInvoiceImportError> errors, bool taxRequired)
    {
        var name = Required(party.Name, invoice, errors, $"{role}.name");
        if (name.Length > 200)
        {
            errors.Add(BulkInvoiceImportErrorFactory.Invoice(invoice, "field_too_long", $"{role} name must be at most 200 characters.", $"{role}.name"));
        }

        var taxNumber = party.TaxNumber?.Trim();
        if (taxRequired && string.IsNullOrWhiteSpace(taxNumber))
        {
            errors.Add(BulkInvoiceImportErrorFactory.Invoice(invoice, "required_field", $"{role} tax number is required.", $"{role}.taxNumber"));
        }

        if (taxNumber?.Length > 100)
        {
            errors.Add(BulkInvoiceImportErrorFactory.Invoice(invoice, "field_too_long", $"{role} tax number must be at most 100 characters.", $"{role}.taxNumber"));
        }

        var address = ValidateAddress(invoice, party.Address, role, errors);
        return new ValidatedParty(name, string.IsNullOrWhiteSpace(taxNumber) ? null : taxNumber, address);
    }

    private static ValidatedAddress ValidateAddress(ParsedInvoice invoice, ParsedAddress address, string role, List<BulkInvoiceImportError> errors)
    {
        var addressRole = Required(address.AddressRole, invoice, errors, $"{role}.address.addressRole");
        if (addressRole != role)
        {
            errors.Add(BulkInvoiceImportErrorFactory.Invoice(invoice, "invalid_address_role", $"{role} address role must be {role}.", $"{role}.address.addressRole"));
        }

        var countryCode = Required(address.CountryCode, invoice, errors, $"{role}.address.countryCode");
        if (countryCode.Length != 2 || countryCode != countryCode.ToUpperInvariant())
        {
            errors.Add(BulkInvoiceImportErrorFactory.Invoice(invoice, "invalid_country_code", "Country code must be ISO alpha-2 uppercase.", $"{role}.address.countryCode"));
        }

        var postalCode = MaxRequired(address.PostalCode, 20, invoice, errors, $"{role}.address.postalCode");
        var city = MaxRequired(address.City, 100, invoice, errors, $"{role}.address.city");
        var line1 = MaxRequired(address.Line1, 200, invoice, errors, $"{role}.address.line1");
        var line2 = MaxOptional(address.Line2, 200, invoice, errors, $"{role}.address.line2");
        var line3 = MaxOptional(address.Line3, 200, invoice, errors, $"{role}.address.line3");

        return new ValidatedAddress(addressRole, countryCode, postalCode, city, line1, line2, line3);
    }

    private static string Required(string value, ParsedInvoice invoice, List<BulkInvoiceImportError> errors, string field)
    {
        var trimmed = value.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            errors.Add(BulkInvoiceImportErrorFactory.Invoice(invoice, "required_field", $"{field} is required.", field));
        }

        return trimmed;
    }

    private static string Required(string value, ParsedInvoice invoice, ParsedInvoiceLine line, List<BulkInvoiceImportError> errors, string field)
    {
        var trimmed = value.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            errors.Add(BulkInvoiceImportErrorFactory.Line(invoice, line, "required_field", $"{field} is required.", field));
        }

        return trimmed;
    }

    private static string MaxRequired(string value, int maxLength, ParsedInvoice invoice, List<BulkInvoiceImportError> errors, string field)
    {
        var trimmed = Required(value, invoice, errors, field);
        if (trimmed.Length > maxLength)
        {
            errors.Add(BulkInvoiceImportErrorFactory.Invoice(invoice, "field_too_long", $"{field} must be at most {maxLength} characters.", field));
        }

        return trimmed;
    }

    private static string? MaxOptional(string? value, int maxLength, ParsedInvoice invoice, List<BulkInvoiceImportError> errors, string field)
    {
        var trimmed = value?.Trim();
        if (trimmed?.Length > maxLength)
        {
            errors.Add(BulkInvoiceImportErrorFactory.Invoice(invoice, "field_too_long", $"{field} must be at most {maxLength} characters.", field));
        }

        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }

    private static decimal ParseDecimal(string value, ParsedInvoice invoice, List<BulkInvoiceImportError> errors, string field)
    {
        if (decimal.TryParse(value, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var result))
        {
            return result;
        }

        errors.Add(BulkInvoiceImportErrorFactory.Invoice(invoice, "invalid_decimal", $"{field} must be a decimal number.", field));
        return 0m;
    }

    private static decimal ParseDecimal(string value, ParsedInvoice invoice, ParsedInvoiceLine line, List<BulkInvoiceImportError> errors, string field)
    {
        if (decimal.TryParse(value, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var result))
        {
            return result;
        }

        errors.Add(BulkInvoiceImportErrorFactory.Line(invoice, line, "invalid_decimal", $"{field} must be a decimal number.", field));
        return 0m;
    }

    private static int ParseInt(string value, ParsedInvoice invoice, ParsedInvoiceLine line, List<BulkInvoiceImportError> errors, string field)
    {
        if (int.TryParse(value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var result))
        {
            return result;
        }

        errors.Add(BulkInvoiceImportErrorFactory.Line(invoice, line, "invalid_integer", $"{field} must be an integer.", field));
        return 0;
    }

    private static bool Close(decimal left, decimal right) => Math.Abs(left - right) <= MoneyTolerance;
}
