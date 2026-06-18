using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using VatReport.Api.Data;
using VatReport.Api.Models.BulkInvoices;

namespace VatReport.Api.Services.BulkInvoices;

public sealed class BulkInvoiceTemplateService(
    IBulkInvoiceTemplateVatRateProvider vatRateProvider,
    IBulkInvoiceTemplateRandom random,
    TimeProvider timeProvider,
    BulkInvoiceXmlParser parser,
    BulkInvoiceValidator validator,
    ILogger<BulkInvoiceTemplateService> logger) : IBulkInvoiceTemplateService
{
    private const int MaxInvoices = 1000;
    private const int MaxLinesPerInvoice = 100;
    private const int MaxInvoiceNumberPrefixLength = 20;
    private const int MaxInvoiceNumberLength = 50;

    public async Task<BulkInvoiceTemplateResult> GenerateAsync(BulkInvoiceTemplateQuery query, CancellationToken cancellationToken)
    {
        var (parsedQuery, errors) = ValidateQuery(query);
        if (errors.Count > 0)
        {
            return BulkInvoiceTemplateResult.Failed(errors);
        }

        var activeVatRates = await vatRateProvider.GetActiveVatRatesAsync(cancellationToken);
        if (activeVatRates.Count == 0)
        {
            return BulkInvoiceTemplateResult.Failed([
                new BulkInvoiceTemplateError(null, "missing_vat_rates", "No active VAT rates are configured.")
            ]);
        }

        var invoiceCount = parsedQuery!.NumberOfInvoices;
        var maxLineCount = parsedQuery.MaxNumberOfLinesPerInvoice;
        var invoiceNumberPrefix = parsedQuery.InvoiceNumberPrefix;
        var issueDateSelection = parsedQuery.IssueDateSelection;
        logger.LogInformation(
            "Bulk invoice template generation started. InvoiceCount={InvoiceCount} MaxLineCount={MaxLineCount} InvoiceNumberPrefixLength={InvoiceNumberPrefixLength} IssueDateMode={IssueDateMode} IssueDateFrom={IssueDateFrom} IssueDateTo={IssueDateTo}",
            invoiceCount,
            maxLineCount,
            invoiceNumberPrefix.Length,
            issueDateSelection.Mode,
            issueDateSelection.From,
            issueDateSelection.To);

        try
        {
            var xml = WriteXml(invoiceCount, maxLineCount, invoiceNumberPrefix, issueDateSelection, activeVatRates);
            var xmlBytes = Encoding.UTF8.GetBytes(xml);
            var (document, parseErrors) = parser.Parse(xmlBytes);
            if (document is null)
            {
                logger.LogWarning("Generated bulk invoice template failed XML parse.");
                return BulkInvoiceTemplateResult.Failed(parseErrors.Select(ToTemplateError).ToArray());
            }

            var activeVatRateSet = activeVatRates.Select(rate => rate.RatePercent).ToHashSet();
            var validationErrors = document.Invoices
                .SelectMany(invoice => validator.Validate(invoice, activeVatRateSet).Errors)
                .Select(ToTemplateError)
                .ToArray();

            if (validationErrors.Length > 0)
            {
                logger.LogWarning("Generated bulk invoice template failed validation.");
                return BulkInvoiceTemplateResult.Failed(validationErrors);
            }

            logger.LogInformation("Bulk invoice template generation completed. InvoiceCount={InvoiceCount}", invoiceCount);
            return BulkInvoiceTemplateResult.Ok(xml);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Bulk invoice template generation failed.");
            return BulkInvoiceTemplateResult.Failed([
                new BulkInvoiceTemplateError(null, "generation_failed", "Bulk invoice template generation failed.")
            ]);
        }
    }

    private string WriteXml(
        int invoiceCount,
        int maxLineCount,
        string invoiceNumberPrefix,
        BulkInvoiceTemplateIssueDateSelection issueDateSelection,
        IReadOnlyList<BulkInvoiceTemplateVatRate> vatRates)
    {
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var invoices = new XElement("invoices");

        for (var invoiceIndex = 1; invoiceIndex <= invoiceCount; invoiceIndex++)
        {
            invoices.Add(CreateInvoice(invoiceIndex, maxLineCount, invoiceNumberPrefix, issueDateSelection, vatRates, today));
        }

        var document = new XDocument(
            new XDeclaration("1.0", "utf-8", null),
            new XElement("VatDeclarationImport",
                new XAttribute("version", "1.0"),
                invoices));

        using var stream = new MemoryStream();
        using var writer = XmlWriter.Create(stream, new XmlWriterSettings
        {
            Encoding = Encoding.UTF8,
            Indent = true,
            OmitXmlDeclaration = false
        });

        document.Save(writer);
        writer.Flush();
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private XElement CreateInvoice(
        int invoiceIndex,
        int maxLineCount,
        string invoiceNumberPrefix,
        BulkInvoiceTemplateIssueDateSelection issueDateSelection,
        IReadOnlyList<BulkInvoiceTemplateVatRate> vatRates,
        DateOnly today)
    {
        var lineCount = random.Next(1, maxLineCount + 1);
        var lines = new XElement("lines");
        var netTotal = 0m;
        var vatTotal = 0m;
        var grossTotal = 0m;

        for (var lineIndex = 1; lineIndex <= lineCount; lineIndex++)
        {
            var vatRate = vatRates[random.Next(0, vatRates.Count)].RatePercent;
            var quantity = random.Next(1, 6);
            var unitPrice = random.Next(1000, 50001);
            var lineNet = RoundMoney(quantity * unitPrice);
            var lineVat = RoundMoney(lineNet * vatRate / 100m);
            var lineGross = lineNet + lineVat;

            netTotal += lineNet;
            vatTotal += lineVat;
            grossTotal += lineGross;

            lines.Add(new XElement("line",
                new XElement("lineNumber", lineIndex.ToString(CultureInfo.InvariantCulture)),
                new XElement("name", $"Generated item {invoiceIndex}-{lineIndex}"),
                new XElement("quantity", FormatMoney(quantity)),
                new XElement("unitPriceNet", FormatMoney(unitPrice)),
                new XElement("netTotal", FormatMoney(lineNet)),
                new XElement("vatRate", FormatRate(vatRate)),
                new XElement("vatAmount", FormatMoney(lineVat)),
                new XElement("grossTotal", FormatMoney(lineGross))));
        }

        var direction = random.Next(0, 2) == 0 ? "outbound" : "inbound";
        var issueDate = ResolveIssueDate(issueDateSelection, today);
        var generatedBaseNumber = $"{(direction == "outbound" ? "OUT" : "IN")}-{today.Year}-{invoiceIndex:0000}";
        return new XElement("invoice",
            new XElement("direction", direction),
            new XElement("invoiceNumber", $"{invoiceNumberPrefix}{generatedBaseNumber}"),
            new XElement("issueDate", FormatDate(issueDate)),
            new XElement("performanceDate", today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            new XElement("currency", "HUF"),
            new XElement("exchangeRate", "1.000000"),
            new XElement("totals",
                new XElement("netTotal", FormatMoney(netTotal)),
                new XElement("vatTotal", FormatMoney(vatTotal)),
                new XElement("grossTotal", FormatMoney(grossTotal))),
            CreateParty("seller", invoiceIndex),
            CreateParty("buyer", invoiceIndex),
            lines);
    }

    private static XElement CreateParty(string role, int invoiceIndex)
    {
        var prefix = role == "seller" ? "Generated Seller" : "Generated Buyer";
        var taxNumber = role == "seller"
            ? $"{10000000 + invoiceIndex % 89999999:00000000}-2-42"
            : $"{20000000 + invoiceIndex % 79999999:00000000}-1-42";

        return new XElement(role,
            new XElement("name", $"{prefix} {invoiceIndex} Kft."),
            new XElement("taxNumber", taxNumber),
            new XElement("address",
                new XElement("addressRole", role),
                new XElement("countryCode", "HU"),
                new XElement("postalCode", role == "seller" ? "1111" : "2222"),
                new XElement("city", "Budapest"),
                new XElement("line1", role == "seller" ? "Example street 1." : "Example avenue 2.")));
    }

    private static (ParsedBulkInvoiceTemplateQuery? Query, List<BulkInvoiceTemplateError> Errors) ValidateQuery(BulkInvoiceTemplateQuery query)
    {
        var errors = new List<BulkInvoiceTemplateError>();
        var numberOfInvoices = ParseRequiredRange(query.NumberOfInvoices, "numberOfInvoices", "Number of invoices", 1, MaxInvoices, errors);
        var maxNumberOfLinesPerInvoice = ParseRequiredRange(query.MaxNumberOfLinesPerInvoice, "maxNumberOfLinesPerInvoice", "Maximum number of lines per invoice", 1, MaxLinesPerInvoice, errors);
        var invoiceNumberPrefix = ValidateInvoiceNumberPrefix(query.InvoiceNumberPrefix, errors);
        var issueDateSelection = ValidateIssueDateSelection(query, errors);
        ValidateInvoiceNumberLength(invoiceNumberPrefix, errors);
        return errors.Count == 0
            ? (new ParsedBulkInvoiceTemplateQuery(numberOfInvoices!.Value, maxNumberOfLinesPerInvoice!.Value, invoiceNumberPrefix, issueDateSelection), errors)
            : (null, errors);
    }

    private static BulkInvoiceTemplateIssueDateSelection ValidateIssueDateSelection(BulkInvoiceTemplateQuery query, List<BulkInvoiceTemplateError> errors)
    {
        var hasIssueDate = !string.IsNullOrWhiteSpace(query.IssueDate);
        var hasIssueDateFrom = !string.IsNullOrWhiteSpace(query.IssueDateFrom);
        var hasIssueDateTo = !string.IsNullOrWhiteSpace(query.IssueDateTo);

        var issueDate = ParseOptionalDate(query.IssueDate, "issueDate", errors);
        var issueDateFrom = ParseOptionalDate(query.IssueDateFrom, "issueDateFrom", errors);
        var issueDateTo = ParseOptionalDate(query.IssueDateTo, "issueDateTo", errors);

        if (hasIssueDate && (hasIssueDateFrom || hasIssueDateTo))
        {
            errors.Add(new BulkInvoiceTemplateError("issueDate", "invalid_combination", "Issue date cannot be combined with issue date range parameters."));
        }

        if (hasIssueDateFrom != hasIssueDateTo)
        {
            errors.Add(new BulkInvoiceTemplateError(hasIssueDateFrom ? "issueDateTo" : "issueDateFrom", "missing_required_field", "Issue date from and issue date to must be provided together."));
        }

        if (issueDateFrom.HasValue && issueDateTo.HasValue && issueDateFrom.Value > issueDateTo.Value)
        {
            errors.Add(new BulkInvoiceTemplateError("issueDateFrom", "invalid_range", "Issue date from must be less than or equal to issue date to."));
        }

        if (issueDate.HasValue)
        {
            return BulkInvoiceTemplateIssueDateSelection.Exact(issueDate.Value);
        }

        if (issueDateFrom.HasValue && issueDateTo.HasValue)
        {
            return BulkInvoiceTemplateIssueDateSelection.Range(issueDateFrom.Value, issueDateTo.Value);
        }

        return BulkInvoiceTemplateIssueDateSelection.CurrentDate();
    }

    private static DateOnly? ParseOptionalDate(string? value, string field, List<BulkInvoiceTemplateError> errors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (DateOnly.TryParseExact(value.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return parsed;
        }

        errors.Add(new BulkInvoiceTemplateError(field, "invalid_date", $"{field} must be a valid ISO date in yyyy-MM-dd format."));
        return null;
    }

    private DateOnly ResolveIssueDate(BulkInvoiceTemplateIssueDateSelection selection, DateOnly currentUtcDate)
    {
        return selection.Mode switch
        {
            BulkInvoiceTemplateIssueDateMode.Exact => selection.From!.Value,
            BulkInvoiceTemplateIssueDateMode.Range => DateOnly.FromDayNumber(random.Next(selection.From!.Value.DayNumber, selection.To!.Value.DayNumber + 1)),
            _ => currentUtcDate
        };
    }

    private static string ValidateInvoiceNumberPrefix(string? value, List<BulkInvoiceTemplateError> errors)
    {
        var prefix = value?.Trim() ?? string.Empty;
        if (prefix.Length > MaxInvoiceNumberPrefixLength)
        {
            errors.Add(new BulkInvoiceTemplateError("invoiceNumberPrefix", "invalid_range", "Invoice number prefix must be at most 20 characters."));
        }

        if (prefix.Any(character => !IsAllowedInvoiceNumberPrefixCharacter(character)))
        {
            errors.Add(new BulkInvoiceTemplateError("invoiceNumberPrefix", "invalid_format", "Invoice number prefix may contain letters, digits, '.', '_', '/', and '-' only."));
        }

        return prefix;
    }

    private static void ValidateInvoiceNumberLength(string invoiceNumberPrefix, List<BulkInvoiceTemplateError> errors)
    {
        const string longestGeneratedBaseNumber = "OUT-9999-1000";
        if (invoiceNumberPrefix.Length + longestGeneratedBaseNumber.Length > MaxInvoiceNumberLength)
        {
            errors.Add(new BulkInvoiceTemplateError("invoiceNumberPrefix", "invalid_range", "Generated invoice number must be at most 50 characters."));
        }
    }

    private static bool IsAllowedInvoiceNumberPrefixCharacter(char character)
    {
        return char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '/' or '-';
    }

    private static int? ParseRequiredRange(string? value, string field, string label, int min, int max, List<BulkInvoiceTemplateError> errors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors.Add(new BulkInvoiceTemplateError(field, "missing_required_field", $"{label} is required."));
            return null;
        }

        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            errors.Add(new BulkInvoiceTemplateError(field, "invalid_format", $"{label} must be an integer."));
            return null;
        }

        if (parsed < min || parsed > max)
        {
            errors.Add(new BulkInvoiceTemplateError(field, "invalid_range", $"{label} must be between {min} and {max}."));
        }

        return parsed;
    }

    private static BulkInvoiceTemplateError ToTemplateError(BulkInvoiceImportError error)
    {
        return new BulkInvoiceTemplateError(error.Field, error.ErrorCode, error.Message);
    }

    private static decimal RoundMoney(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    private static string FormatMoney(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    private static string FormatRate(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string FormatDate(DateOnly value) => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

public interface IBulkInvoiceTemplateVatRateProvider
{
    Task<IReadOnlyList<BulkInvoiceTemplateVatRate>> GetActiveVatRatesAsync(CancellationToken cancellationToken);
}

public sealed record BulkInvoiceTemplateVatRate(decimal RatePercent);

public sealed class BulkInvoiceTemplateVatRateProvider(AppDbContext dbContext) : IBulkInvoiceTemplateVatRateProvider
{
    public async Task<IReadOnlyList<BulkInvoiceTemplateVatRate>> GetActiveVatRatesAsync(CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        return await dbContext.VatRates
            .AsNoTracking()
            .Where(rate => rate.IsActive &&
                (rate.EffectiveFrom == null || rate.EffectiveFrom <= today) &&
                (rate.EffectiveTo == null || rate.EffectiveTo >= today))
            .OrderBy(rate => rate.RatePercent)
            .Select(rate => new BulkInvoiceTemplateVatRate(rate.RatePercent))
            .ToArrayAsync(cancellationToken);
    }
}

public interface IBulkInvoiceTemplateRandom
{
    int Next(int minValue, int maxValue);
}

public sealed class BulkInvoiceTemplateRandom : IBulkInvoiceTemplateRandom
{
    public int Next(int minValue, int maxValue) => Random.Shared.Next(minValue, maxValue);
}

internal enum BulkInvoiceTemplateIssueDateMode
{
    CurrentDate,
    Exact,
    Range
}

internal sealed record BulkInvoiceTemplateIssueDateSelection(BulkInvoiceTemplateIssueDateMode Mode, DateOnly? From, DateOnly? To)
{
    public static BulkInvoiceTemplateIssueDateSelection CurrentDate() => new(BulkInvoiceTemplateIssueDateMode.CurrentDate, null, null);

    public static BulkInvoiceTemplateIssueDateSelection Exact(DateOnly issueDate) => new(BulkInvoiceTemplateIssueDateMode.Exact, issueDate, issueDate);

    public static BulkInvoiceTemplateIssueDateSelection Range(DateOnly issueDateFrom, DateOnly issueDateTo) => new(BulkInvoiceTemplateIssueDateMode.Range, issueDateFrom, issueDateTo);
}

internal sealed record ParsedBulkInvoiceTemplateQuery(
    int NumberOfInvoices,
    int MaxNumberOfLinesPerInvoice,
    string InvoiceNumberPrefix,
    BulkInvoiceTemplateIssueDateSelection IssueDateSelection);
