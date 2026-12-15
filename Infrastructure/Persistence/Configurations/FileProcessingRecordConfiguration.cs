using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ZeissFileWatcher.Domain;

namespace ZeissFileWatcher.Infrastructure.Persistence.Configurations;

internal sealed class FileProcessingRecordConfiguration : IEntityTypeConfiguration<FileProcessingRecord>
{
    public void Configure(EntityTypeBuilder<FileProcessingRecord> b)
    {
        b.ToTable("FileProcessingLog");
        b.HasKey(r => r.Id);
        b.Property(r => r.Id).HasColumnName("ProcessingId");
        b.Property(r => r.SourceFileName).HasMaxLength(260).IsRequired();
        b.Property(r => r.SourceFilePath).HasMaxLength(1000).IsRequired();
        b.Property(r => r.FileFingerprint).HasMaxLength(64).IsRequired();
        b.Property(r => r.DetectedAt).HasColumnType("datetime2(3)");
        b.Property(r => r.ProcessedAt).HasColumnType("datetime2(3)");
        b.Property(r => r.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(r => r.ErrorMessage).HasMaxLength(2000);

        b.HasOne(r => r.MeasurementEvent).WithMany().HasForeignKey(r => r.MeasurementEventId).OnDelete(DeleteBehavior.SetNull);

        // Idempotency: one file version is processed once – also across restarts and duplicate notifications.
        b.HasIndex(r => r.FileFingerprint).IsUnique();
    }
}
