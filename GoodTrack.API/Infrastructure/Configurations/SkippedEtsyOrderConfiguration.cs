using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using GoodTrack.API.Models;

namespace GoodTrack.API.Infrastructure.Configurations;

public sealed class SkippedEtsyOrderConfiguration : IEntityTypeConfiguration<SkippedEtsyOrder>
{
    public void Configure(EntityTypeBuilder<SkippedEtsyOrder> builder)
    {
        builder.ToTable("skipped_etsy_orders");
        builder.HasKey(s => new { s.SellerId, s.TransactionId });

        builder.Property(s => s.SellerId).HasMaxLength(100);
        builder.Property(s => s.TransactionId).ValueGeneratedNever();
        builder.Property(s => s.ShopId).IsRequired().HasMaxLength(100);

        builder.HasOne<User>()
              .WithMany()
              .HasForeignKey(s => s.SellerId)
              .OnDelete(DeleteBehavior.Cascade);
    }
}
