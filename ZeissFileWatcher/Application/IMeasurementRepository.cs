using ZeissFileWatcher.Domain;

namespace ZeissFileWatcher.Application;

/// <summary>
/// Storage for the measurement table. The prototype uses a local JSON file
/// (Infrastructure/Persistence/JsonMeasurementRepository); later an MS SQL implementation replaces it
/// without changing anything else.
/// </summary>
public interface IMeasurementRepository
{
    /// <summary>All rows of one DMC on one machine.</summary>
    IReadOnlyList<CalypsoMeasurement> Find(string dmcCode, string machineNumber);

    IReadOnlyList<CalypsoMeasurement> GetAll();

    /// <summary>Adds a new row (it gets its Id when saved).</summary>
    void Add(CalypsoMeasurement measurement);

    /// <summary>
    /// Saves all changes durably. If it throws, nothing was saved and the in-memory state is rolled back,
    /// so the same file can safely be processed again later.
    /// </summary>
    void Save();
}
