using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using VatReport.Api.Data;
using VatReport.Api.Domain;
using VatReport.Api.Models.BulkInvoices;
using VatReport.Api.Options;

namespace VatReport.Api.Services.BulkInvoices;

public sealed class BulkInvoiceImportService(
    AppDbContext dbContext,
    BulkInvoiceXmlParser parser,
    BulkInvoiceValidator validator,
    IOptions<BulkInvoiceImportOptions> options) : IBulkInvoiceImportService
{
    public async Task<BulkInvoiceImportResponse> ImportAsync(
        Stream xmlStream,
        string fileName,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        var payload = await ReadPayloadAsync(xmlStream, options.Value.MaxUploadBytes, cancellationToken);
        var payloadSha256 = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();
        var normalizedFileName = string.IsNullOrWhiteSpace(fileName) ? "bulk-invoices.xml" : fileName.Trim();
        var normalizedIdempotencyKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim();

        if (normalizedIdempotencyKey is not null)
        {
            var existing = await dbContext.ImportBatches
                .Include(batch => batch.Errors)
                .AsNoTracking()
                .FirstOrDefaultAsync(batch => batch.IdempotencyKey == normalizedIdempotencyKey, cancellationToken);

            if (existing is not null)
            {
                return ToResponse(existing, existing.Errors.OrderBy(error => error.CreatedAtUtc).ToArray());
            }
        }

        var now = DateTime.UtcNow;
        var batch = new ImportBatch
        {
            Id = Guid.NewGuid(),
            SourceType = "upload",
            FileName = normalizedFileName,
            PayloadSha256 = payloadSha256,
            IdempotencyKey = normalizedIdempotencyKey,
            Status = "pending",
            CreatedAtUtc = now
        };

        dbContext.ImportBatches.Add(batch);
        await dbContext.SaveChangesAsync(cancellationToken);

        var (document, fileErrors) = parser.Parse(payload);
        if (document is null)
        {
            batch.Status = "failed";
            batch.CompletedAtUtc = DateTime.UtcNow;
            AddErrors(batch, fileErrors, batch.CompletedAtUtc.Value);
            await dbContext.SaveChangesAsync(cancellationToken);
            return ToResponse(batch, batch.Errors);
        }

        batch.TotalInvoices = document.Invoices.Count;

        var strategy = dbContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await BeginTransactionIfSupportedAsync(cancellationToken);
            var response = await ImportParsedDocumentAsync(batch, document, cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return response;
        });
    }

    private async Task<BulkInvoiceImportResponse> ImportParsedDocumentAsync(
        ImportBatch batch,
        ParsedBulkInvoiceDocument document,
        CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var activeVatRates = await dbContext.VatRates
            .Where(rate => rate.IsActive &&
                (rate.EffectiveFrom == null || rate.EffectiveFrom <= today) &&
                (rate.EffectiveTo == null || rate.EffectiveTo >= today))
            .ToDictionaryAsync(rate => rate.RatePercent, cancellationToken);

        var errors = new List<BulkInvoiceImportError>();
        var seenInvoiceKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var parsedInvoice in document.Invoices)
        {
            var (validatedInvoice, validationErrors) = validator.Validate(parsedInvoice, activeVatRates.Keys.ToHashSet());
            if (validatedInvoice is null)
            {
                batch.FailedInvoices++;
                errors.AddRange(validationErrors);
                continue;
            }

            var normalizedSellerTaxNumber = NormalizeTaxNumber(validatedInvoice.Seller.TaxNumber!);
            var invoiceKey = $"{normalizedSellerTaxNumber}|{validatedInvoice.InvoiceNumber}";
            if (!seenInvoiceKeys.Add(invoiceKey))
            {
                batch.SkippedInvoices++;
                errors.Add(BulkInvoiceImportErrorFactory.Invoice(parsedInvoice, "duplicate_invoice", "Invoice already exists for the same seller tax number and invoice number."));
                continue;
            }

            var existingSellerId = await dbContext.Sellers
                .AsNoTracking()
                .Where(seller => seller.TaxNumber == normalizedSellerTaxNumber)
                .Select(seller => (Guid?)seller.Id)
                .FirstOrDefaultAsync(cancellationToken);

            if (existingSellerId is not null)
            {
                var duplicateExists = await dbContext.Invoices
                    .AsNoTracking()
                    .AnyAsync(invoice => invoice.SellerId == existingSellerId.Value && invoice.InvoiceNumber == validatedInvoice.InvoiceNumber, cancellationToken);

                if (duplicateExists)
                {
                    batch.SkippedInvoices++;
                    errors.Add(BulkInvoiceImportErrorFactory.Invoice(parsedInvoice, "duplicate_invoice", "Invoice already exists for the same seller tax number and invoice number."));
                    continue;
                }
            }

            var seller = await GetOrCreateSellerAsync(validatedInvoice.Seller, normalizedSellerTaxNumber, cancellationToken);
            var sellerAddress = await GetOrCreateAddressAsync(validatedInvoice.Seller.Address, cancellationToken);
            var buyerAddress = await GetOrCreateAddressAsync(validatedInvoice.Buyer.Address, cancellationToken);

            var now = DateTime.UtcNow;
            var invoice = new Invoice
            {
                Id = Guid.NewGuid(),
                ImportBatch = batch,
                Seller = seller,
                SellerAddress = sellerAddress,
                InvoiceNumber = validatedInvoice.InvoiceNumber,
                Direction = validatedInvoice.Direction,
                IssueDate = validatedInvoice.IssueDate,
                PerformanceDate = validatedInvoice.PerformanceDate,
                CurrencyCode = validatedInvoice.Currency,
                ExchangeRate = validatedInvoice.ExchangeRate,
                BuyerName = validatedInvoice.Buyer.Name,
                BuyerTaxNumber = NormalizeOptional(validatedInvoice.Buyer.TaxNumber),
                BuyerAddress = buyerAddress,
                NetTotal = validatedInvoice.NetTotal,
                VatTotal = validatedInvoice.VatTotal,
                GrossTotal = validatedInvoice.GrossTotal,
                SourceLineCount = validatedInvoice.Lines.Count,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
                Lines = validatedInvoice.Lines.Select(line => new InvoiceLine
                {
                    Id = Guid.NewGuid(),
                    LineNumber = line.LineNumber,
                    ItemName = line.Name,
                    Quantity = line.Quantity,
                    UnitPriceNet = line.UnitPriceNet,
                    NetTotal = line.NetTotal,
                    VatRate = activeVatRates[line.VatRate],
                    VatRatePercent = line.VatRate,
                    VatAmount = line.VatAmount,
                    GrossTotal = line.GrossTotal,
                    CreatedAtUtc = now
                }).ToArray()
            };

            dbContext.Invoices.Add(invoice);
            batch.CreatedInvoices++;
            batch.CreatedLines += invoice.Lines.Count;
        }

        batch.Status = ResolveStatus(batch);
        batch.CompletedAtUtc = DateTime.UtcNow;
        AddErrors(batch, errors, batch.CompletedAtUtc.Value);
        await dbContext.SaveChangesAsync(cancellationToken);

        return ToResponse(batch, batch.Errors.OrderBy(error => error.CreatedAtUtc).ToArray());
    }

    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction?> BeginTransactionIfSupportedAsync(CancellationToken cancellationToken)
    {
        if (dbContext.Database.ProviderName?.Contains("InMemory", StringComparison.OrdinalIgnoreCase) == true)
        {
            return null;
        }

        return await dbContext.Database.BeginTransactionAsync(cancellationToken);
    }

    private async Task<Seller> GetOrCreateSellerAsync(ValidatedParty party, string normalizedTaxNumber, CancellationToken cancellationToken)
    {
        var trackedSeller = dbContext.Sellers.Local.FirstOrDefault(item => item.TaxNumber == normalizedTaxNumber);
        if (trackedSeller is not null)
        {
            return trackedSeller;
        }

        var seller = await dbContext.Sellers.FirstOrDefaultAsync(item => item.TaxNumber == normalizedTaxNumber, cancellationToken);
        if (seller is not null)
        {
            return seller;
        }

        var now = DateTime.UtcNow;
        seller = new Seller
        {
            Id = Guid.NewGuid(),
            Name = party.Name.Trim(),
            TaxNumber = normalizedTaxNumber,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        dbContext.Sellers.Add(seller);
        return seller;
    }

    private async Task<Address> GetOrCreateAddressAsync(ValidatedAddress address, CancellationToken cancellationToken)
    {
        var hash = ComputeAddressHash(address);
        var trackedAddress = dbContext.Addresses.Local.FirstOrDefault(item => item.PartyRole == address.AddressRole && item.AddressHash == hash);
        if (trackedAddress is not null)
        {
            return trackedAddress;
        }

        var existing = await dbContext.Addresses.FirstOrDefaultAsync(item => item.PartyRole == address.AddressRole && item.AddressHash == hash, cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var now = DateTime.UtcNow;
        var entity = new Address
        {
            Id = Guid.NewGuid(),
            PartyRole = address.AddressRole,
            CountryCode = address.CountryCode,
            PostalCode = address.PostalCode,
            City = address.City,
            Line1 = address.Line1,
            Line2 = address.Line2,
            Line3 = address.Line3,
            AddressHash = hash,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        dbContext.Addresses.Add(entity);
        return entity;
    }

    private static void AddErrors(ImportBatch batch, IEnumerable<BulkInvoiceImportError> errors, DateTime createdAtUtc)
    {
        foreach (var error in errors)
        {
            batch.Errors.Add(new ImportError
            {
                Id = Guid.NewGuid(),
                ImportBatch = batch,
                Scope = error.Scope,
                ErrorCode = error.ErrorCode,
                Message = error.Message,
                XmlPath = error.Path,
                InvoiceIndex = error.InvoiceIndex,
                LineIndex = error.LineIndex,
                FieldName = error.Field,
                SellerTaxNumber = NormalizeOptional(error.SellerTaxNumber),
                SellerName = error.SellerName?.Trim(),
                InvoiceNumber = error.InvoiceNumber?.Trim(),
                CreatedAtUtc = createdAtUtc
            });
        }
    }

    private static BulkInvoiceImportResponse ToResponse(ImportBatch batch, IEnumerable<ImportError> errors)
    {
        return new BulkInvoiceImportResponse(
            batch.Id,
            batch.FileName,
            batch.Status,
            new BulkInvoiceImportSummary(batch.TotalInvoices, batch.CreatedInvoices, batch.SkippedInvoices, batch.FailedInvoices, batch.CreatedLines),
            errors.Select(error => new BulkInvoiceImportError(
                error.Scope,
                error.ErrorCode,
                error.Message,
                error.XmlPath,
                error.InvoiceIndex,
                error.LineIndex,
                error.FieldName,
                error.SellerTaxNumber,
                error.SellerName,
                error.InvoiceNumber)).ToArray());
    }

    private static string ResolveStatus(ImportBatch batch)
    {
        if (batch.CreatedInvoices == 0 && batch.SkippedInvoices == 0 && batch.FailedInvoices > 0)
        {
            return "failed";
        }

        if (batch.SkippedInvoices > 0 || batch.FailedInvoices > 0)
        {
            return "completed_with_errors";
        }

        return "completed";
    }

    private static async Task<byte[]> ReadPayloadAsync(Stream stream, long maxBytes, CancellationToken cancellationToken)
    {
        await using var memory = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (memory.Length + read > maxBytes)
            {
                throw new BadHttpRequestException("Bulk invoice XML exceeds configured upload limit.", StatusCodes.Status413PayloadTooLarge);
            }

            await memory.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }

        return memory.ToArray();
    }

    public static string NormalizeTaxNumber(string value) => value.Trim().ToUpperInvariant();

    public static string? NormalizeOptional(string? value)
    {
        var normalized = value?.Trim();
        return string.IsNullOrWhiteSpace(normalized) ? null : normalized.ToUpperInvariant();
    }

    public static string ComputeAddressHash(ValidatedAddress address)
    {
        var normalized = string.Join('|',
            address.CountryCode.Trim().ToUpperInvariant(),
            address.PostalCode.Trim().ToUpperInvariant(),
            address.City.Trim().ToUpperInvariant(),
            address.Line1.Trim().ToUpperInvariant(),
            address.Line2?.Trim().ToUpperInvariant() ?? string.Empty,
            address.Line3?.Trim().ToUpperInvariant() ?? string.Empty);

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized))).ToLowerInvariant();
    }
}
