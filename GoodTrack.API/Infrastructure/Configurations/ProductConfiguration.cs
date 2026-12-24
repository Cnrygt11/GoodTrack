using System.Collections.Generic;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using GoodTrack.API.Models;

namespace GoodTrack.API.Infrastructure.Configurations;

public sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    private readonly bool _isSqlite;

    public ProductConfiguration(bool isSqlite)
    {
        _isSqlite = isSqlite;
    }

    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("products");
        builder.HasKey(p => p.Id);

        if (!_isSqlite)
        {
            builder.Property(p => p.Id).HasDefaultValueSql("gen_random_uuid()::text");
        }

        builder.Property(p => p.Code).IsRequired().HasMaxLength(100);
        // Concurrency token: aynı siparişte eşzamanlı iki durum geçişinden yalnız biri kaydedilir;
        // aksi halde iki iptal isteği iki kredi iadesi üretir.
        builder.Property(p => p.Status).IsRequired().HasMaxLength(50).IsConcurrencyToken();
        builder.Property(p => p.SellerId).IsRequired().HasMaxLength(100);
        builder.Property(p => p.ManufacturerId).IsRequired().HasMaxLength(100);
        builder.Property(p => p.SellerName).HasMaxLength(200);
        builder.Property(p => p.ManufacturerName).HasMaxLength(200);
        builder.Property(p => p.CreatedAt).IsRequired();
        builder.Property(p => p.Quantity).HasDefaultValue(1);
        builder.Property(p => p.PaidWithPurchasedCredit).HasDefaultValue(false);
        builder.Property(p => p.Text).HasMaxLength(1000);
        builder.Property(p => p.Length).HasMaxLength(50);
        builder.Property(p => p.DefectNote).HasMaxLength(1000);
        builder.Property(p => p.CustomerName).HasMaxLength(200);
        builder.Property(p => p.ShippingAddress).HasMaxLength(500);
        builder.Property(p => p.CatalogProductId).HasMaxLength(50);

        if (!_isSqlite)
        {
            builder.Property(p => p.RowVersion).IsRowVersion();
            builder.Property(p => p.Extras).HasColumnType("jsonb");
            builder.Property(p => p.Logs).HasColumnType("jsonb");
        }
        else
        {
            builder.Ignore(p => p.RowVersion);
            var jsonOptions = new System.Text.Json.JsonSerializerOptions();
            builder.Property(p => p.Extras).HasConversion(
                v => System.Text.Json.JsonSerializer.Serialize(v, jsonOptions),
                v => System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, ExtraValue>>(v, jsonOptions) ?? new Dictionary<string, ExtraValue>()
            );
            builder.Property(p => p.Logs).HasConversion(
                v => System.Text.Json.JsonSerializer.Serialize(v, jsonOptions),
                v => System.Text.Json.JsonSerializer.Deserialize<List<OrderLog>>(v, jsonOptions) ?? new List<OrderLog>()
            );
        }

        builder.HasIndex(p => p.SellerId);
        builder.HasIndex(p => p.ManufacturerId);

        // Retention (slim) job'ı arşivlenme zamanına göre tarama yapar.
        builder.HasIndex(p => p.ArchivedAt);

        // Arşiv sayfası: kullanıcı bazlı, ArchivedAt'e göre sıralı sayfalama.
        builder.HasIndex(p => new { p.SellerId, p.ArchivedAt });
        builder.HasIndex(p => new { p.ManufacturerId, p.ArchivedAt });

        // İleriye dönük hazırlık: durum sekmesi + tarih sıralaması ile keyset sayfalama için bileşik
        // indeksler (bugünkü tam-liste sorgusunu etkilemez; gelecekteki server-pagination'ı hızlandırır).
        builder.HasIndex(p => new { p.SellerId, p.Status, p.CreatedAt });
        builder.HasIndex(p => new { p.ManufacturerId, p.Status, p.CreatedAt });

        // Etsy senkronizasyonu: aynı transaction'ın iki kez siparişe dönüşmesini veritabanı engeller
        // (elle açılan siparişlerde alan NULL'dır, NULL'lar çakışmaz); receipt indeksi iptal eşleştirmesi içindir.
        builder.HasIndex(p => new { p.SellerId, p.EtsyTransactionId }).IsUnique();
        builder.HasIndex(p => new { p.SellerId, p.EtsyReceiptId });
    }
}
