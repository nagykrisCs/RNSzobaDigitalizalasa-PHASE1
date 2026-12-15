using Microsoft.EntityFrameworkCore;
using ZeissFileWatcher.Application;
using ZeissFileWatcher.Domain;

namespace ZeissFileWatcher.Infrastructure.Persistence;

/// <summary>SQL Server implementation of <see cref="IMeasurementStore"/> (one instance per processed file / DI scope).</summary>
public sealed class EfMeasurementStore(MeasurementDbContext db) : IMeasurementStore
{
    public Task<bool> IsFileProcessedAsync(string fingerprint, CancellationToken ct) =>
        db.FileProcessingLog.AnyAsync(r => r.FileFingerprint == fingerprint, ct);

    public async Task<IReadOnlyList<Measurement>> GetCandidatesAsync(string dmcId, string machineNumber, DateTime from, DateTime to, CancellationToken ct) =>
        await db.Measurements
            .Where(m => m.DmcId == dmcId && m.MachineNumber == machineNumber
                        && ((m.StartedAt >= from && m.StartedAt <= to)
                            || (m.FinishedAt >= from && m.FinishedAt <= to)
                            || m.Status == MeasurementStatus.InProgress))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Measurement>> GetRunningStartedBeforeAsync(DateTime startedBefore, CancellationToken ct) =>
        await db.Measurements
            .Where(m => m.Status == MeasurementStatus.InProgress && m.StartedAt < startedBefore)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Measurement>> GetLatestAsync(int count, CancellationToken ct) =>
        await db.Measurements.AsNoTracking().OrderByDescending(m => m.Id).Take(count).ToListAsync(ct);

    public void Add(Measurement measurement) => db.Measurements.Add(measurement);
    public void Add(MeasurementEvent measurementEvent) => db.MeasurementEvents.Add(measurementEvent);
    public void Add(FileProcessingRecord record) => db.FileProcessingLog.Add(record);

    /// <summary>One SaveChanges = one transaction: event, measurement changes and file log are stored together or not at all.</summary>
    public Task SaveChangesAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
