using Microsoft.EntityFrameworkCore;
using VatReport.Api.Domain;

namespace VatReport.Api.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Seller> Sellers => Set<Seller>();
    public DbSet<Address> Addresses => Set<Address>();
    public DbSet<VatRate> VatRates => Set<VatRate>();
    public DbSet<ImportBatch> ImportBatches => Set<ImportBatch>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<InvoiceLine> InvoiceLines => Set<InvoiceLine>();
    public DbSet<ImportError> ImportErrors => Set<ImportError>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Seller>(entity =>
        {
            entity.ToTable("seller");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Id).HasColumnName("id");
            entity.Property(item => item.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
            entity.Property(item => item.TaxNumber).HasColumnName("tax_number").HasMaxLength(100).IsRequired();
            entity.Property(item => item.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
            entity.Property(item => item.UpdatedAtUtc).HasColumnName("updated_at_utc").IsRequired();
            entity.HasIndex(item => item.TaxNumber).IsUnique();
        });

        modelBuilder.Entity<Address>(entity =>
        {
            entity.ToTable("address");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Id).HasColumnName("id");
            entity.Property(item => item.PartyRole).HasColumnName("party_role").HasMaxLength(20).IsRequired();
            entity.Property(item => item.CountryCode).HasColumnName("country_code").HasMaxLength(2).IsRequired();
            entity.Property(item => item.PostalCode).HasColumnName("postal_code").HasMaxLength(20).IsRequired();
            entity.Property(item => item.City).HasColumnName("city").HasMaxLength(100).IsRequired();
            entity.Property(item => item.Line1).HasColumnName("line1").HasMaxLength(200).IsRequired();
            entity.Property(item => item.Line2).HasColumnName("line2").HasMaxLength(200);
            entity.Property(item => item.Line3).HasColumnName("line3").HasMaxLength(200);
            entity.Property(item => item.AddressHash).HasColumnName("address_hash").HasMaxLength(64).IsRequired();
            entity.Property(item => item.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
            entity.Property(item => item.UpdatedAtUtc).HasColumnName("updated_at_utc").IsRequired();
            entity.HasIndex(item => new { item.PartyRole, item.AddressHash }).IsUnique();
        });

        modelBuilder.Entity<VatRate>(entity =>
        {
            entity.ToTable("vat_rate");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Id).HasColumnName("id");
            entity.Property(item => item.RatePercent).HasColumnName("rate_percent").HasPrecision(5, 2).IsRequired();
            entity.Property(item => item.Code).HasColumnName("code").HasMaxLength(50);
            entity.Property(item => item.IsActive).HasColumnName("is_active").IsRequired();
            entity.Property(item => item.EffectiveFrom).HasColumnName("effective_from");
            entity.Property(item => item.EffectiveTo).HasColumnName("effective_to");
            entity.Property(item => item.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
            entity.HasIndex(item => item.Code).IsUnique();
            entity.HasData(
                new VatRate { Id = Guid.Parse("11111111-1111-1111-1111-111111111100"), RatePercent = 0m, Code = "VAT_0", IsActive = true, CreatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc) },
                new VatRate { Id = Guid.Parse("11111111-1111-1111-1111-111111111105"), RatePercent = 5m, Code = "VAT_5", IsActive = true, CreatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc) },
                new VatRate { Id = Guid.Parse("11111111-1111-1111-1111-111111111118"), RatePercent = 18m, Code = "VAT_18", IsActive = true, CreatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc) },
                new VatRate { Id = Guid.Parse("11111111-1111-1111-1111-111111111127"), RatePercent = 27m, Code = "VAT_27", IsActive = true, CreatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc) });
        });

        modelBuilder.Entity<ImportBatch>(entity =>
        {
            entity.ToTable("import_batch");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Id).HasColumnName("id");
            entity.Property(item => item.SourceType).HasColumnName("source_type").HasMaxLength(50).IsRequired();
            entity.Property(item => item.FileName).HasColumnName("file_name").HasMaxLength(255).IsRequired();
            entity.Property(item => item.PayloadSha256).HasColumnName("payload_sha256").HasMaxLength(64);
            entity.Property(item => item.PayloadStorageKey).HasColumnName("payload_storage_key").HasMaxLength(500);
            entity.Property(item => item.IdempotencyKey).HasColumnName("idempotency_key").HasMaxLength(200);
            entity.Property(item => item.Status).HasColumnName("status").HasMaxLength(50).IsRequired();
            entity.Property(item => item.TotalInvoices).HasColumnName("total_invoices").HasDefaultValue(0);
            entity.Property(item => item.CreatedInvoices).HasColumnName("created_invoices").HasDefaultValue(0);
            entity.Property(item => item.SkippedInvoices).HasColumnName("skipped_invoices").HasDefaultValue(0);
            entity.Property(item => item.FailedInvoices).HasColumnName("failed_invoices").HasDefaultValue(0);
            entity.Property(item => item.CreatedLines).HasColumnName("created_lines").HasDefaultValue(0);
            entity.Property(item => item.CreatedByUserId).HasColumnName("created_by_user_id");
            entity.Property(item => item.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
            entity.Property(item => item.CompletedAtUtc).HasColumnName("completed_at_utc");
            entity.HasIndex(item => item.IdempotencyKey).IsUnique().HasFilter("idempotency_key IS NOT NULL");
        });

        modelBuilder.Entity<Invoice>(entity =>
        {
            entity.ToTable("invoice");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Id).HasColumnName("id");
            entity.Property(item => item.ImportBatchId).HasColumnName("import_batch_id").IsRequired();
            entity.Property(item => item.SellerId).HasColumnName("seller_id").IsRequired();
            entity.Property(item => item.SellerAddressId).HasColumnName("seller_address_id").IsRequired();
            entity.Property(item => item.InvoiceNumber).HasColumnName("invoice_number").HasMaxLength(50).IsRequired();
            entity.Property(item => item.Direction).HasColumnName("direction").HasMaxLength(20).IsRequired();
            entity.Property(item => item.IssueDate).HasColumnName("issue_date").IsRequired();
            entity.Property(item => item.PerformanceDate).HasColumnName("performance_date");
            entity.Property(item => item.CurrencyCode).HasColumnName("currency_code").HasMaxLength(3).IsRequired();
            entity.Property(item => item.ExchangeRate).HasColumnName("exchange_rate").HasPrecision(18, 6).IsRequired();
            entity.Property(item => item.BuyerName).HasColumnName("buyer_name").HasMaxLength(200).IsRequired();
            entity.Property(item => item.BuyerTaxNumber).HasColumnName("buyer_tax_number").HasMaxLength(100);
            entity.Property(item => item.BuyerAddressId).HasColumnName("buyer_address_id").IsRequired();
            entity.Property(item => item.NetTotal).HasColumnName("net_total").HasPrecision(18, 2).IsRequired();
            entity.Property(item => item.VatTotal).HasColumnName("vat_total").HasPrecision(18, 2).IsRequired();
            entity.Property(item => item.GrossTotal).HasColumnName("gross_total").HasPrecision(18, 2).IsRequired();
            entity.Property(item => item.SourceLineCount).HasColumnName("source_line_count").IsRequired();
            entity.Property(item => item.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
            entity.Property(item => item.UpdatedAtUtc).HasColumnName("updated_at_utc").IsRequired();
            entity.HasOne(item => item.ImportBatch).WithMany(item => item.Invoices).HasForeignKey(item => item.ImportBatchId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.Seller).WithMany(item => item.Invoices).HasForeignKey(item => item.SellerId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.SellerAddress).WithMany().HasForeignKey(item => item.SellerAddressId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.BuyerAddress).WithMany().HasForeignKey(item => item.BuyerAddressId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => new { item.SellerId, item.InvoiceNumber }).IsUnique();
        });

        modelBuilder.Entity<InvoiceLine>(entity =>
        {
            entity.ToTable("invoice_line");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Id).HasColumnName("id");
            entity.Property(item => item.InvoiceId).HasColumnName("invoice_id").IsRequired();
            entity.Property(item => item.LineNumber).HasColumnName("line_number").IsRequired();
            entity.Property(item => item.ItemName).HasColumnName("item_name").HasMaxLength(200).IsRequired();
            entity.Property(item => item.Quantity).HasColumnName("quantity").HasPrecision(18, 6).IsRequired();
            entity.Property(item => item.UnitPriceNet).HasColumnName("unit_price_net").HasPrecision(18, 2).IsRequired();
            entity.Property(item => item.NetTotal).HasColumnName("net_total").HasPrecision(18, 2).IsRequired();
            entity.Property(item => item.VatRateId).HasColumnName("vat_rate_id").IsRequired();
            entity.Property(item => item.VatRatePercent).HasColumnName("vat_rate_percent").HasPrecision(5, 2).IsRequired();
            entity.Property(item => item.VatAmount).HasColumnName("vat_amount").HasPrecision(18, 2).IsRequired();
            entity.Property(item => item.GrossTotal).HasColumnName("gross_total").HasPrecision(18, 2).IsRequired();
            entity.Property(item => item.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
            entity.HasOne(item => item.Invoice).WithMany(item => item.Lines).HasForeignKey(item => item.InvoiceId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.VatRate).WithMany().HasForeignKey(item => item.VatRateId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => new { item.InvoiceId, item.LineNumber }).IsUnique();
        });

        modelBuilder.Entity<ImportError>(entity =>
        {
            entity.ToTable("import_error");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Id).HasColumnName("id");
            entity.Property(item => item.ImportBatchId).HasColumnName("import_batch_id").IsRequired();
            entity.Property(item => item.Scope).HasColumnName("scope").HasMaxLength(20).IsRequired();
            entity.Property(item => item.ErrorCode).HasColumnName("error_code").HasMaxLength(100).IsRequired();
            entity.Property(item => item.Message).HasColumnName("message").HasMaxLength(500).IsRequired();
            entity.Property(item => item.InvoiceIndex).HasColumnName("invoice_index");
            entity.Property(item => item.LineIndex).HasColumnName("line_index");
            entity.Property(item => item.FieldName).HasColumnName("field_name").HasMaxLength(100);
            entity.Property(item => item.XmlPath).HasColumnName("xml_path").HasMaxLength(500);
            entity.Property(item => item.SellerTaxNumber).HasColumnName("seller_tax_number").HasMaxLength(100);
            entity.Property(item => item.SellerName).HasColumnName("seller_name").HasMaxLength(200);
            entity.Property(item => item.InvoiceNumber).HasColumnName("invoice_number").HasMaxLength(50);
            entity.Property(item => item.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
            entity.HasOne(item => item.ImportBatch).WithMany(item => item.Errors).HasForeignKey(item => item.ImportBatchId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
