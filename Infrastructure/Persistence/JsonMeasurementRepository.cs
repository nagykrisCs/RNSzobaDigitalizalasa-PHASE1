using System.Text.Json;
using System.Text.Json.Serialization;
using ZeissFileWatcher.Application;
using ZeissFileWatcher.Domain;

namespace ZeissFileWatcher.Infrastructure.Persistence;

/// <summary>
/// The prototype's "database": one JSON file with the rows of the future MS SQL table
/// (see sql/CreateCalypsoMeasurement.sql – same columns). To be replaced by an SQL implementation of
/// IMeasurementRepository; nothing else has to change.
///
/// Saving is atomic: written to a temporary file, then swapped in (a .bak copy of the previous version is kept).
/// If saving fails, the in-memory state is reloaded from disk, so no half-saved change remains.
/// </summary>
public sealed class JsonMeasurementRepository : IMeasurementRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _path;
    private List<CalypsoMeasurement> _rows = [];

    public JsonMeasurementRepository(string path)
    {
        _path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        Load();
    }

    public string FilePath => _path;

    public IReadOnlyList<CalypsoMeasurement> Find(string dmcCode, string machineNumber) =>
        _rows.Where(r => r.DmcCode == dmcCode && r.MachineNumber == machineNumber).ToList();

    public IReadOnlyList<CalypsoMeasurement> GetAll() => _rows.OrderBy(r => r.Id).ToList();

    public void Add(CalypsoMeasurement measurement) => _rows.Add(measurement);

    public void Save()
    {
        try
        {
            var nextId = _rows.Select(r => r.Id).DefaultIfEmpty().Max() + 1;
            foreach (var row in _rows.Where(r => r.Id == 0))
                row.AssignId(nextId++);

            var temp = _path + ".tmp";
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, _rows.OrderBy(r => r.Id).Select(Row.From).ToList(), JsonOptions);
                stream.Flush(flushToDisk: true);
            }
            if (File.Exists(_path)) File.Replace(temp, _path, _path + ".bak", ignoreMetadataErrors: true);
            else File.Move(temp, _path);
        }
        catch
        {
            Load();   // discard the unsaved change, so the same file can be processed again later
            throw;
        }
    }

    private void Load()
    {
        if (!File.Exists(_path)) { _rows = []; return; }
        using var stream = File.OpenRead(_path);
        _rows = (JsonSerializer.Deserialize<List<Row>>(stream, JsonOptions) ?? []).Select(r => r.ToEntity()).ToList();
    }

    /// <summary>File format = the columns of the future SQL table.</summary>
    private sealed record Row(int Id, string DmcCode, string MachineNumber, DateTime? StartedAt, DateTime? FinishedAt,
        MeasurementStatus Status, string? StartFile, string? EndFile, DateTime CreatedAt, DateTime UpdatedAt)
    {
        public static Row From(CalypsoMeasurement m) =>
            new(m.Id, m.DmcCode, m.MachineNumber, m.StartedAt, m.FinishedAt, m.Status, m.StartFile, m.EndFile, m.CreatedAt, m.UpdatedAt);

        public CalypsoMeasurement ToEntity() =>
            CalypsoMeasurement.Restore(Id, DmcCode, MachineNumber, StartedAt, FinishedAt, Status, StartFile, EndFile, CreatedAt, UpdatedAt);
    }
}
