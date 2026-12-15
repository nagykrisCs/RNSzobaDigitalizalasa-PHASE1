using ZeissFileWatcher.Domain;

namespace ZeissFileWatcher.Application;

/// <summary>
/// Storage used by the processing logic. Implemented with EF Core + SQL Server in Infrastructure; the matching and
/// processing rules do not know about EF Core. A different schema (e.g. the final Bosch table) means a different
/// implementation of this interface, not different processing logic.
///
/// Changes are collected and written by <see cref="SaveChangesAsync"/> in ONE transaction.
/// </summary>
public interface IMeasurementStore
{
    /// <summary>Was this exact file version (fingerprint) already handled?</summary>
    Task<bool> IsFileProcessedAsync(string fingerprint, CancellationToken ct);

    /// <summary>Measurements of this DMC on this machine with a START or END inside [from, to], plus running ones.</summary>
    Task<IReadOnlyList<Measurement>> GetCandidatesAsync(string dmcId, string machineNumber, DateTime from, DateTime to, CancellationToken ct);

    /// <summary>Running measurements whose START is older than <paramref name="startedBefore"/>.</summary>
    Task<IReadOnlyList<Measurement>> GetRunningStartedBeforeAsync(DateTime startedBefore, CancellationToken ct);

    Task<IReadOnlyList<Measurement>> GetLatestAsync(int count, CancellationToken ct);

    void Add(Measurement measurement);
    void Add(MeasurementEvent measurementEvent);
    void Add(FileProcessingRecord record);

    Task SaveChangesAsync(CancellationToken ct);
}
