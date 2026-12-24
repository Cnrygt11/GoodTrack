using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using GoodTrack.API.Models;

namespace GoodTrack.API.Infrastructure.Configurations;

public sealed class CreditTransactionConfiguration : IEntityTypeConfiguration<CreditTransaction>
{
    public void Configure(EntityTypeBuilder<CreditTransaction> builder)
    {
        builder.ToTable("credit_transactions");
        builder.HasKey(t => t.Id);

        builder.Property(t => t.UserId).IsRequired().HasMaxLength(100);
        builder.Property(t => t.Type).IsRequired().HasMaxLength(30);
        builder.Property(t => t.OrderCode).HasMaxLength(100);
        builder.Property(t => t.Plan).HasMaxLength(50);
        builder.Property(t => t.Price).HasPrecision(10, 2);

        builder.HasIndex(t => new { t.UserId, t.Id });
        builder.HasIndex(t => t.RequestId).IsUnique();

        builder.HasOne<User>()
              .WithMany()
              .HasForeignKey(t => t.UserId)
              .OnDelete(DeleteBehavior.Cascade);
    }
}
