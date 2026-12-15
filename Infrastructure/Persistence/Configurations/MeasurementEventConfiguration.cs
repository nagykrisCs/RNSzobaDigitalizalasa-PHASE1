using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ZeissFileWatcher.Domain;

namespace ZeissFileWatcher.Infrastructure.Persistence.Configurations;

internal sealed class MeasurementEventConfiguration : IEntityTypeConfiguration<MeasurementEvent>
{
    public void Configure(EntityTypeBuilder<MeasurementEvent> b)
    {
        b.ToTable("MeasurementEvents");
        b.HasKey(e => e.Id);
        b.Property(e => e.Id).HasColumnName("EventId");
        b.Property(e => e.DmcId).HasMaxLength(100).IsRequired();
        b.Property(e => e.MachineNumber).HasMaxLength(50).IsRequired();
        b.Property(e => e.EventType).HasConversion<string>().HasMaxLength(10).IsRequired();
        b.Property(e => e.RawTime).HasColumnType("time(0)");                       // exactly as CALYPSO wrote it
        b.Property(e => e.ResolvedDateTime).HasColumnType("datetime2(0)");
        b.Property(e => e.DateResolutionMethod).HasConversion<string>().HasMaxLength(30).IsRequired();
        b.Property(e => e.DateReferenceTime).HasColumnType("datetime2(3)");
        b.Property(e => e.SourceFileName).HasMaxLength(260).IsRequired();
        b.Property(e => e.SourceFilePath).HasMaxLength(1000).IsRequired();
        b.Property(e => e.FileFingerprint).HasMaxLength(64).IsRequired();
        b.Property(e => e.DetectedAt).HasColumnType("datetime2(3)");
        b.Property(e => e.ProcessedAt).HasColumnType("datetime2(3)");
        b.Property(e => e.ProcessingStatus).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(e => e.Note).HasMaxLength(2000);

        b.HasIndex(e => new { e.DmcId, e.MachineNumber, e.EventType, e.ResolvedDateTime });
        b.HasIndex(e => e.ProcessingStatus);
    }
}
