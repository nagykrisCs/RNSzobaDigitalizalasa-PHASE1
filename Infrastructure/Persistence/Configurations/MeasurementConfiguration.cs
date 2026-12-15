using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ZeissFileWatcher.Domain;

namespace ZeissFileWatcher.Infrastructure.Persistence.Configurations;

internal sealed class MeasurementConfiguration : IEntityTypeConfiguration<Measurement>
{
    public void Configure(EntityTypeBuilder<Measurement> b)
    {
        b.ToTable("Measurements", t =>
            t.HasCheckConstraint("CK_Measurements_EndAfterStart", "[StartedAt] IS NULL OR [FinishedAt] IS NULL OR [FinishedAt] >= [StartedAt]"));

        b.HasKey(m => m.Id);
        b.Property(m => m.Id).HasColumnName("MeasurementId");
        b.Property(m => m.DmcId).HasMaxLength(100).IsRequired();
        b.Property(m => m.MachineNumber).HasMaxLength(50).IsRequired();
        b.Property(m => m.PartsId);
        b.Property(m => m.StartedAt).HasColumnType("datetime2(0)");
        b.Property(m => m.FinishedAt).HasColumnType("datetime2(0)");
        b.Property(m => m.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(m => m.ReviewReason).HasMaxLength(1000);
        b.Property(m => m.CreatedAt).HasColumnType("datetime2(3)");
        b.Property(m => m.UpdatedAt).HasColumnType("datetime2(3)");

        b.HasMany(m => m.Events).WithOne(e => e.Measurement).HasForeignKey(e => e.MeasurementId).OnDelete(DeleteBehavior.SetNull);

        // Matching looks up measurements of one DMC on one machine around a point in time.
        b.HasIndex(m => new { m.DmcId, m.MachineNumber, m.StartedAt });
        b.HasIndex(m => new { m.DmcId, m.MachineNumber, m.FinishedAt });
        b.HasIndex(m => new { m.Status, m.StartedAt });
        b.HasIndex(m => m.PartsId);
    }
}
