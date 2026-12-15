using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ZeissFileWatcher.Domain;
using ZeissFileWatcher.Infrastructure.Configuration;
using ZeissFileWatcher.Infrastructure.Files;
using ZeissFileWatcher.Infrastructure.Hosting;
using ZeissFileWatcher.Infrastructure.Persistence;

namespace ZeissFileWatcher.Tests;

/// <summary>
/// SQL Server for integration tests: set ZEISS_TEST_SQL to a server connection string WITHOUT a database, e.g.
///   Server=localhost,1433;User Id=sa;Password=...;TrustServerCertificate=True
/// Each test environment creates its own database (ZeissTest_{guid}) and drops it afterwards.
/// </summary>
public sealed class SqlFactAttribute : FactAttribute
{
    public static readonly string? Server = Environment.GetEnvironmentVariable("ZEISS_TEST_SQL");

    public SqlFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Server)) Skip = "ZEISS_TEST_SQL not set – SQL Server integration test skipped.";
    }
}

/// <summary>Temporary CALYPSO folders + a fresh database + the real service wiring of the application.</summary>
public sealed class TestEnvironment : IAsyncDisposable
{
    public string Root { get; } = Directory.CreateTempSubdirectory("zeiss-test").FullName;
    public string MachineFolder => Path.Combine(Root, "calypso", "192161");
    public string ArchiveFolder => Path.Combine(Root, "archive");
    private readonly string _connectionString;
    private readonly AfterProcessingAction _after;
    private ServiceProvider _services;

    private TestEnvironment(string connectionString, AfterProcessingAction after)
    {
        _connectionString = connectionString;
        _after = after;
        Directory.CreateDirectory(MachineFolder);
        _services = Build(connectionString);
    }

    public static async Task<TestEnvironment> CreateAsync(AfterProcessingAction after = AfterProcessingAction.Keep, string? connectionString = null)
    {
        var cs = connectionString ?? $"{SqlFactAttribute.Server};Database=ZeissTest_{Guid.NewGuid():N}";
        var env = new TestEnvironment(cs, after);
        if (connectionString is null)
        {
            using var scope = env._services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<MeasurementDbContext>().Database.MigrateAsync();
        }
        return env;
    }

    private ServiceProvider Build(string connectionString)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:MeasurementDb"] = connectionString,
            ["Monitoring:Folders:0:Path"] = MachineFolder,
            ["Monitoring:Folders:0:MachineNumber"] = "192161",
            ["Monitoring:AfterProcessing"] = _after.ToString(),
            ["Monitoring:ArchiveFolder"] = ArchiveFolder,
            ["Monitoring:RetryDelay"] = "00:00:00.020",
            ["Monitoring:MaxReadAttempts"] = "3",
            ["Monitoring:PauseAfterStorageError"] = "00:00:00.050",
        }).Build();

        return new ServiceCollection()
            .AddLogging(b => b.SetMinimumLevel(LogLevel.Warning))
            .AddMeasurementTracking(config)
            .BuildServiceProvider();
    }

    public IServiceProvider Services => _services;

    /// <summary>Simulates an application restart: everything in memory is gone, only the database remains.</summary>
    public async Task RestartAsync()
    {
        await _services.DisposeAsync();
        _services = Build(_connectionString);
    }

    /// <summary>Scans the folder once and processes everything (like a rescan of the running service).</summary>
    public Task RunOnceAsync() => _services.GetRequiredService<FolderWatcher>().RunOnceAsync(CancellationToken.None);

    /// <summary>Writes a CALYPSO file; the file timestamp is set to <paramref name="writtenAt"/> (as if CALYPSO wrote it then).</summary>
    public string Write(MeasurementEventType type, string dmc, DateTime eventTime, DateTime? writtenAt = null, string? content = null)
    {
        var path = Path.Combine(MachineFolder, dmc + (type == MeasurementEventType.Start ? "start.txt" : "end.txt"));
        File.WriteAllText(path, content ?? $"{eventTime:HH:mm:ss}\t192161\r\n");
        File.SetLastWriteTime(path, writtenAt ?? eventTime);
        return path;
    }

    public async Task<List<Measurement>> MeasurementsAsync()
    {
        using var scope = _services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<MeasurementDbContext>().Measurements.AsNoTracking().OrderBy(m => m.Id).ToListAsync();
    }

    public async Task<List<MeasurementEvent>> EventsAsync()
    {
        using var scope = _services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<MeasurementDbContext>().MeasurementEvents.AsNoTracking().OrderBy(e => e.Id).ToListAsync();
    }

    public async Task<List<FileProcessingRecord>> FileLogAsync()
    {
        using var scope = _services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<MeasurementDbContext>().FileProcessingLog.AsNoTracking().OrderBy(r => r.Id).ToListAsync();
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            using var scope = _services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<MeasurementDbContext>().Database.EnsureDeletedAsync();
        }
        catch { /* database unreachable in the "database down" test */ }
        await _services.DisposeAsync();
        Directory.Delete(Root, recursive: true);
    }
}
