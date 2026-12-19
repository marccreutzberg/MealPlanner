using MealPlanner.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MealPlanner.Api.Common.Data.Configurations;

public class OfferConfiguration : IEntityTypeConfiguration<Offer>
{
    public void Configure(EntityTypeBuilder<Offer> b)
    {
        b.Property(x => x.Source).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.TjekId).HasMaxLength(50);
        b.Property(x => x.CatalogLink).HasMaxLength(300);
        b.Property(x => x.Heading).HasMaxLength(500);
        b.Property(x => x.UnitPriceUnit).HasMaxLength(2);
        b.HasIndex(x => x.TjekId).IsUnique().HasFilter("[TjekId] IS NOT NULL");
        b.HasIndex(x => x.LocalOfferId).IsUnique().HasFilter("[LocalOfferId] IS NOT NULL");
        b.HasIndex(x => new { x.StoreId, x.ValidTo });
        // Ending a local offer removes its row through the job, never through the database.
        b.HasOne(x => x.LocalOffer).WithMany().HasForeignKey(x => x.LocalOfferId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class LocalOfferConfiguration : IEntityTypeConfiguration<LocalOffer>
{
    public void Configure(EntityTypeBuilder<LocalOffer> b)
    {
        b.Property(x => x.Heading).HasMaxLength(500);
        b.Property(x => x.Note).HasMaxLength(500);
        b.HasOne(x => x.Ingredient).WithMany().HasForeignKey(x => x.IngredientId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.StoreId, x.IngredientId });
    }
}

public class OfferIngredientConfiguration : IEntityTypeConfiguration<OfferIngredient>
{
    public void Configure(EntityTypeBuilder<OfferIngredient> b)
    {
        b.HasKey(x => new { x.OfferId, x.IngredientId });
        b.HasOne(x => x.Offer).WithMany(o => o.Ingredients).HasForeignKey(x => x.OfferId);
    }
}
