using VatReport.Api.Models.VatDeclarations;

namespace VatReport.Api.Services.VatDeclarations;

public sealed record VatDeclarationReportAggregate(
    string Direction,
    decimal VatLevel,
    decimal TotalNetAmount,
    decimal TotalVatAmount,
    decimal TotalGrossAmount);

public static class VatDeclarationReportRowBuilder
{
    public const string InboundDirection = "inbound";
    public const string OutboundDirection = "outbound";

    public static (IReadOnlyList<VatDeclarationReportRow> Inbound, IReadOnlyList<VatDeclarationReportRow> Outbound) Build(
        IReadOnlyList<decimal> vatLevels,
        IReadOnlyList<VatDeclarationReportAggregate> aggregates)
    {
        var aggregateByDirectionAndVat = aggregates.ToDictionary(
            aggregate => (aggregate.Direction, aggregate.VatLevel),
            aggregate => aggregate);

        return (
            BuildDirectionRows(InboundDirection, vatLevels, aggregateByDirectionAndVat),
            BuildDirectionRows(OutboundDirection, vatLevels, aggregateByDirectionAndVat));
    }

    private static IReadOnlyList<VatDeclarationReportRow> BuildDirectionRows(
        string direction,
        IReadOnlyList<decimal> vatLevels,
        IReadOnlyDictionary<(string Direction, decimal VatLevel), VatDeclarationReportAggregate> aggregateByDirectionAndVat)
    {
        return vatLevels
            .OrderBy(level => level)
            .Select(level =>
            {
                if (!aggregateByDirectionAndVat.TryGetValue((direction, level), out var aggregate))
                {
                    return new VatDeclarationReportRow(level, 0m, 0m, 0m);
                }

                return new VatDeclarationReportRow(
                    level,
                    RoundMoney(aggregate.TotalNetAmount),
                    RoundMoney(aggregate.TotalVatAmount),
                    RoundMoney(aggregate.TotalGrossAmount));
            })
            .ToArray();
    }

    private static decimal RoundMoney(decimal value)
    {
        return Math.Round(value, 2, MidpointRounding.AwayFromZero);
    }
}
