using System.Globalization;
using VatReport.Api.Models.VatDeclarations;

namespace VatReport.Api.Services.VatDeclarations;

public static class VatDeclarationReportValidation
{
    public static (VatDeclarationReportRequest? Request, IReadOnlyList<VatDeclarationReportError> Errors) Validate(VatDeclarationReportQuery query)
    {
        var errors = new List<VatDeclarationReportError>();

        var sellerId = default(Guid);
        if (string.IsNullOrWhiteSpace(query.SellerId))
        {
            errors.Add(new VatDeclarationReportError("sellerId", "missing_required_field", "Seller id is required."));
        }
        else if (!Guid.TryParse(query.SellerId.Trim(), out sellerId))
        {
            errors.Add(new VatDeclarationReportError("sellerId", "invalid_format", "Seller id must be a valid GUID."));
        }

        var dateFrom = default(DateOnly);
        if (string.IsNullOrWhiteSpace(query.DateFrom))
        {
            errors.Add(new VatDeclarationReportError("dateFrom", "missing_required_field", "Date from is required."));
        }
        else if (!DateOnly.TryParseExact(query.DateFrom.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out dateFrom))
        {
            errors.Add(new VatDeclarationReportError("dateFrom", "invalid_date", "Date from must be a valid ISO date in yyyy-MM-dd format."));
        }

        var dateTo = default(DateOnly);
        if (string.IsNullOrWhiteSpace(query.DateTo))
        {
            errors.Add(new VatDeclarationReportError("dateTo", "missing_required_field", "Date to is required."));
        }
        else if (!DateOnly.TryParseExact(query.DateTo.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out dateTo))
        {
            errors.Add(new VatDeclarationReportError("dateTo", "invalid_date", "Date to must be a valid ISO date in yyyy-MM-dd format."));
        }

        if (errors.Count == 0 && dateFrom > dateTo)
        {
            errors.Add(new VatDeclarationReportError("dateFrom", "invalid_range", "Date from must be less than or equal to date to."));
        }

        return errors.Count == 0
            ? (new VatDeclarationReportRequest(sellerId, dateFrom, dateTo), errors)
            : (null, errors);
    }
}
