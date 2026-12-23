using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace TuteClass.Infrastructure.Persistence.Configurations.Curriculum;

public class TextbookSeriesConfiguration : IEntityTypeConfiguration<TextbookSeries>
{
    public void Configure(EntityTypeBuilder<TextbookSeries> builder)
    {
        builder.ToTable("TextbookSeries");

        builder.HasKey(series => series.TextbookSeriesId);

        builder.Property(series => series.Code).HasMaxLength(20).IsRequired();
        builder.Property(series => series.Name).HasMaxLength(255).IsRequired();

        builder.HasIndex(series => series.Code)
            .IsUnique()
            .HasDatabaseName("UX_TextbookSeries_Code");
    }
}
