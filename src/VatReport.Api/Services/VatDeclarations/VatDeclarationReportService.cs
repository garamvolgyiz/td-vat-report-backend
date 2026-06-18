using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using VatReport.Api.Data;
using VatReport.Api.Models.VatDeclarations;

namespace VatReport.Api.Services.VatDeclarations;

public sealed class VatDeclarationReportService(
    AppDbContext dbContext,
    ILogger<VatDeclarationReportService> logger) : IVatDeclarationReportService
{
    public async Task<SellerListResponse> ListSellersAsync(CancellationToken cancellationToken)
    {
        var items = await dbContext.Sellers
            .AsNoTracking()
            .OrderBy(seller => seller.Name)
            .ThenBy(seller => seller.TaxNumber)
            .ThenBy(seller => seller.Id)
            .Select(seller => new SellerListItemDto(seller.Id, seller.Name, seller.TaxNumber))
            .ToListAsync(cancellationToken);

        return new SellerListResponse(items);
    }

    public async Task<VatDeclarationReportServiceResult> GenerateReportAsync(VatDeclarationReportQuery query, CancellationToken cancellationToken)
    {
        var (request, errors) = VatDeclarationReportValidation.Validate(query);
        if (request is null)
        {
            return VatDeclarationReportServiceResult.BadRequest(errors);
        }

        var stopwatch = Stopwatch.StartNew();
        logger.LogInformation(
            "VAT declaration report started for seller {SellerId}, period {DateFrom} to {DateTo}.",
            request.SellerId,
            request.DateFrom,
            request.DateTo);

        try
        {
            var seller = await dbContext.Sellers
                .AsNoTracking()
                .Where(item => item.Id == request.SellerId)
                .Select(item => new { item.Id, item.Name })
                .SingleOrDefaultAsync(cancellationToken);

            if (seller is null)
            {
                return VatDeclarationReportServiceResult.NotFound(
                    new VatDeclarationReportError("sellerId", "seller_not_found", "Seller was not found."));
            }

            var vatLevels = await ResolveVatLevelsAsync(request, cancellationToken);
            await LogUnknownDirectionsAsync(request, cancellationToken);
            var aggregates = await AggregateLinesAsync(request, cancellationToken);
            var (inbound, outbound) = VatDeclarationReportRowBuilder.Build(vatLevels, aggregates);

            var result = new VatDeclarationReportResult(
                new VatDeclarationReportHeader(seller.Id, seller.Name, request.DateFrom, request.DateTo),
                inbound,
                outbound);

            logger.LogInformation(
                "VAT declaration report finished for seller {SellerId}, period {DateFrom} to {DateTo}, status {Status}, duration {DurationMs} ms, direction count {DirectionCount}, VAT level count {VatLevelCount}.",
                request.SellerId,
                request.DateFrom,
                request.DateTo,
                "success",
                stopwatch.ElapsedMilliseconds,
                CountDirections(inbound, outbound),
                vatLevels.Count);

            return VatDeclarationReportServiceResult.Ok(result);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "VAT declaration report failed for seller {SellerId}, period {DateFrom} to {DateTo}, status {Status}, duration {DurationMs} ms.",
                request.SellerId,
                request.DateFrom,
                request.DateTo,
                "failed",
                stopwatch.ElapsedMilliseconds);

            return VatDeclarationReportServiceResult.Failed("report_generation_failed", "Report generation failed.");
        }
    }

    private async Task<IReadOnlyList<decimal>> ResolveVatLevelsAsync(VatDeclarationReportRequest request, CancellationToken cancellationToken)
    {
        var configuredVatLevels = await dbContext.VatRates
            .AsNoTracking()
            .Where(rate => rate.IsActive &&
                (rate.EffectiveFrom == null || rate.EffectiveFrom <= request.DateTo) &&
                (rate.EffectiveTo == null || rate.EffectiveTo >= request.DateFrom))
            .Select(rate => rate.RatePercent)
            .ToListAsync(cancellationToken);

        var invoiceVatLevels = await dbContext.InvoiceLines
            .AsNoTracking()
            .Where(line =>
                line.Invoice.SellerId == request.SellerId &&
                line.Invoice.IssueDate >= request.DateFrom &&
                line.Invoice.IssueDate <= request.DateTo &&
                (line.Invoice.Direction == VatDeclarationReportRowBuilder.InboundDirection ||
                 line.Invoice.Direction == VatDeclarationReportRowBuilder.OutboundDirection))
            .Select(line => line.VatRatePercent)
            .Distinct()
            .ToListAsync(cancellationToken);

        return configuredVatLevels
            .Concat(invoiceVatLevels)
            .Distinct()
            .OrderBy(level => level)
            .ToArray();
    }

    private async Task<IReadOnlyList<VatDeclarationReportAggregate>> AggregateLinesAsync(VatDeclarationReportRequest request, CancellationToken cancellationToken)
    {
        return await dbContext.InvoiceLines
            .AsNoTracking()
            .Where(line =>
                line.Invoice.SellerId == request.SellerId &&
                line.Invoice.IssueDate >= request.DateFrom &&
                line.Invoice.IssueDate <= request.DateTo &&
                (line.Invoice.Direction == VatDeclarationReportRowBuilder.InboundDirection ||
                 line.Invoice.Direction == VatDeclarationReportRowBuilder.OutboundDirection))
            .GroupBy(line => new { line.Invoice.Direction, VatLevel = line.VatRatePercent })
            .Select(group => new VatDeclarationReportAggregate(
                group.Key.Direction,
                group.Key.VatLevel,
                group.Sum(line => line.NetTotal),
                group.Sum(line => line.VatAmount),
                group.Sum(line => line.GrossTotal)))
            .ToListAsync(cancellationToken);
    }

    private async Task LogUnknownDirectionsAsync(VatDeclarationReportRequest request, CancellationToken cancellationToken)
    {
        var unknownDirectionCount = await dbContext.Invoices
            .AsNoTracking()
            .Where(invoice =>
                invoice.SellerId == request.SellerId &&
                invoice.IssueDate >= request.DateFrom &&
                invoice.IssueDate <= request.DateTo &&
                invoice.Direction != VatDeclarationReportRowBuilder.InboundDirection &&
                invoice.Direction != VatDeclarationReportRowBuilder.OutboundDirection)
            .CountAsync(cancellationToken);

        if (unknownDirectionCount > 0)
        {
            logger.LogWarning(
                "VAT declaration report ignored {UnknownDirectionCount} invoices with unknown direction for seller {SellerId}, period {DateFrom} to {DateTo}.",
                unknownDirectionCount,
                request.SellerId,
                request.DateFrom,
                request.DateTo);
        }
    }

    private static int CountDirections(IReadOnlyList<VatDeclarationReportRow> inbound, IReadOnlyList<VatDeclarationReportRow> outbound)
    {
        var count = 0;
        if (inbound.Count > 0)
        {
            count++;
        }

        if (outbound.Count > 0)
        {
            count++;
        }

        return count;
    }
}
