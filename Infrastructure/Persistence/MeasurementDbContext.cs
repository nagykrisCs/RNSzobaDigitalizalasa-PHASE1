using Microsoft.EntityFrameworkCore;
using ZeissFileWatcher.Domain;

namespace ZeissFileWatcher.Infrastructure.Persistence;

/// <summary>
/// EF Core context for the LOCAL / provisional schema (Measurements, MeasurementEvents, FileProcessingLog).
/// The final Bosch production schema is not confirmed; mapping to it later means changing the configurations
/// (or the IMeasurementStore implementation), not the processing logic.
/// </summary>
public sealed class MeasurementDbContext(DbContextOptions<MeasurementDbContext> options) : DbContext(options)
{
    public DbSet<Measurement> Measurements => Set<Measurement>();
    public DbSet<MeasurementEvent> MeasurementEvents => Set<MeasurementEvent>();
    public DbSet<FileProcessingRecord> FileProcessingLog => Set<FileProcessingRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(MeasurementDbContext).Assembly);
}
