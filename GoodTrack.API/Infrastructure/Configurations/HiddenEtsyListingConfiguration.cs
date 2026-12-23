using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using GoodTrack.API.Models;

namespace GoodTrack.API.Infrastructure.Configurations;

public sealed class HiddenEtsyListingConfiguration : IEntityTypeConfiguration<HiddenEtsyListing>
{
    public void Configure(EntityTypeBuilder<HiddenEtsyListing> builder)
    {
        builder.ToTable("hidden_etsy_listings");
        builder.HasKey(h => new { h.SellerId, h.ListingId });

        builder.Property(h => h.SellerId).HasMaxLength(100);
        builder.Property(h => h.ListingId).ValueGeneratedNever();
        builder.Property(h => h.ProductCode).IsRequired().HasMaxLength(100);
        builder.Property(h => h.DeletedAt).IsRequired();

        builder.HasOne<User>()
              .WithMany()
              .HasForeignKey(h => h.SellerId)
              .OnDelete(DeleteBehavior.Cascade);
    }
}
