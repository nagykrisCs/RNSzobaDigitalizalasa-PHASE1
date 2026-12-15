using Microsoft.Extensions.DependencyInjection;
using ZeissFileWatcher.Application;
using ZeissFileWatcher.Domain;
using ZeissFileWatcher.Infrastructure.Configuration;

namespace ZeissFileWatcher.Tests;

/// <summary>
/// End-to-end against a real SQL Server: CALYPSO files in a folder → watcher → parser → date resolution →
/// matching → EF Core → SQL Server. Every scenario from the brief that involves storage or restarts.
/// </summary>
public class SqlIntegrationTests
{
    private const string Dmc = "45320306810000000000z09052314150853";
    private static readonly DateTime T0 = new(2026, 12, 15, 14, 33, 51);

    [SqlFact]
    public async Task StartThenEnd_StoredInSql_WithRawEventsAndFileLog()
    {
        await using var env = await TestEnvironment.CreateAsync();
        env.Write(MeasurementEventType.Start, Dmc, T0);
        env.Write(MeasurementEventType.End, Dmc, T0.AddMinutes(6));
        await env.RunOnceAsync();

        var m = Assert.Single(await env.MeasurementsAsync());
        Assert.Equal((Dmc, "192161", T0, T0.AddMinutes(6), 360, MeasurementStatus.Completed),
            (m.DmcId, m.MachineNumber, m.StartedAt!.Value, m.FinishedAt!.Value, m.ActualDurationSeconds!.Value, m.Status));

        var events = await env.EventsAsync();
        Assert.Equal(2, events.Count);
        Assert.All(events, e =>
        {
            Assert.Equal(m.Id, e.MeasurementId);
            Assert.Equal(EventProcessingStatus.Matched, e.ProcessingStatus);
            Assert.Equal(DateResolutionMethod.FileLastWriteTime, e.DateResolutionMethod);
            Assert.True(e.DateIsReliable);
        });
        Assert.Equal(new TimeOnly(14, 33, 51), events[0].RawTime);
        Assert.All(await env.FileLogAsync(), r => Assert.Equal(FileProcessingStatus.Processed, r.Status));
    }

    [SqlFact]
    public async Task Restart_SameFilesSeenAgain_NothingDuplicated()
    {
        await using var env = await TestEnvironment.CreateAsync();
        env.Write(MeasurementEventType.Start, Dmc, T0);
        env.Write(MeasurementEventType.End, Dmc, T0.AddMinutes(6));
        await env.RunOnceAsync();

        await env.RestartAsync();
        await env.RunOnceAsync();
        await env.RunOnceAsync();

        Assert.Single(await env.MeasurementsAsync());
        Assert.Equal(2, (await env.EventsAsync()).Count);
        Assert.Equal(2, (await env.FileLogAsync()).Count);
    }

    [SqlFact]
    public async Task RestartDuringActiveMeasurement_EndStillCompletesIt()
    {
        await using var env = await TestEnvironment.CreateAsync();
        env.Write(MeasurementEventType.Start, Dmc, T0);
        await env.RunOnceAsync();
        Assert.Equal(MeasurementStatus.InProgress, Assert.Single(await env.MeasurementsAsync()).Status);

        await env.RestartAsync();
        env.Write(MeasurementEventType.End, Dmc, T0.AddMinutes(9));
        await env.RunOnceAsync();

        var m = Assert.Single(await env.MeasurementsAsync());
        Assert.Equal((MeasurementStatus.Completed, 540), (m.Status, m.ActualDurationSeconds!.Value));
    }

    [SqlFact]
    public async Task EndProcessedBeforeStart_IsCompletedLater()
    {
        await using var env = await TestEnvironment.CreateAsync();
        env.Write(MeasurementEventType.End, Dmc, T0.AddMinutes(6));
        await env.RunOnceAsync();
        Assert.Equal(MeasurementStatus.WaitingForStart, Assert.Single(await env.MeasurementsAsync()).Status);

        env.Write(MeasurementEventType.Start, Dmc, T0);
        await env.RunOnceAsync();
        Assert.Equal(360, Assert.Single(await env.MeasurementsAsync()).ActualDurationSeconds);
    }

    [SqlFact]
    public async Task SameDmcMeasuredAgain_FilesOverwritten_SecondCycle()
    {
        await using var env = await TestEnvironment.CreateAsync();
        env.Write(MeasurementEventType.Start, Dmc, T0);
        env.Write(MeasurementEventType.End, Dmc, T0.AddMinutes(6));
        await env.RunOnceAsync();

        env.Write(MeasurementEventType.Start, Dmc, T0.AddHours(1));                 // CALYPSO overwrites the same file names
        env.Write(MeasurementEventType.End, Dmc, T0.AddHours(1).AddMinutes(7));
        await env.RunOnceAsync();

        Assert.Equal([360, 420], (await env.MeasurementsAsync()).Select(m => m.ActualDurationSeconds!.Value));
    }

    [SqlFact]
    public async Task MeasurementAcrossMidnight_DatesFromFileTimes()
    {
        await using var env = await TestEnvironment.CreateAsync();
        env.Write(MeasurementEventType.Start, Dmc, new DateTime(2026, 12, 15, 23, 55, 0), writtenAt: new DateTime(2026, 12, 15, 23, 55, 1));
        env.Write(MeasurementEventType.End, Dmc, new DateTime(2026, 12, 16, 0, 7, 30), writtenAt: new DateTime(2026, 12, 16, 0, 7, 31));
        await env.RunOnceAsync();

        var m = Assert.Single(await env.MeasurementsAsync());
        Assert.Equal(new DateTime(2026, 12, 16, 0, 7, 30), m.FinishedAt);
        Assert.Equal(750, m.ActualDurationSeconds);
    }

    [SqlFact]
    public async Task FileCopiedLater_DateFlaggedUncertain_MeasurementNeedsReview()
    {
        await using var env = await TestEnvironment.CreateAsync();
        env.Write(MeasurementEventType.Start, Dmc, T0, writtenAt: T0.AddHours(3));   // file timestamp far from the CALYPSO time
        await env.RunOnceAsync();

        var e = Assert.Single(await env.EventsAsync());
        Assert.False(e.DateIsReliable);
        Assert.Equal(EventProcessingStatus.NeedsReview, e.ProcessingStatus);
        Assert.Equal(-3 * 3600, e.DateDeviationSeconds);
        Assert.True(Assert.Single(await env.MeasurementsAsync()).RequiresReview);
    }

    [SqlFact]
    public async Task InvalidFile_LoggedOnce_NotRetried_FileKept()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var path = env.Write(MeasurementEventType.End, Dmc, T0, content: "garbage\r\n");
        await env.RunOnceAsync();
        await env.RestartAsync();
        await env.RunOnceAsync();

        var log = Assert.Single(await env.FileLogAsync());
        Assert.Equal(FileProcessingStatus.Invalid, log.Status);
        Assert.Contains("No valid time", log.ErrorMessage);
        Assert.Empty(await env.MeasurementsAsync());
        Assert.True(File.Exists(path));   // Keep mode: CALYPSO's file is never touched
    }

    [SqlFact]
    public async Task ArchiveMode_MovesFilesOnlyAfterTheyAreStored()
    {
        await using var env = await TestEnvironment.CreateAsync(AfterProcessingAction.Archive);
        var start = env.Write(MeasurementEventType.Start, Dmc, T0);
        await env.RunOnceAsync();

        Assert.False(File.Exists(start));
        Assert.Single(Directory.GetFiles(env.ArchiveFolder, "*", SearchOption.AllDirectories));
        Assert.Single(await env.MeasurementsAsync());
    }

    [SqlFact]
    public async Task UndeterminableDate_StoredButNotPaired()
    {
        await using var env = await TestEnvironment.CreateAsync();
        using var scope = env.Services.CreateScope();
        var processor = scope.ServiceProvider.GetRequiredService<MeasurementFileProcessor>();

        var result = await processor.ProcessAsync(new MeasurementFile(Dmc, MeasurementEventType.Start, new TimeOnly(14, 33, 51), null, "192161",
            Dmc + "start.txt", "/x", "fp-no-date", FileLastWriteTime: null, FileCreationTime: null, DetectedAt: T0), CancellationToken.None);

        Assert.Equal(FileOutcome.StoredWithoutDate, result.Outcome);
        var e = Assert.Single(await env.EventsAsync());
        Assert.Null(e.ResolvedDateTime);
        Assert.Equal(DateResolutionMethod.Unresolved, e.DateResolutionMethod);
        Assert.Empty(await env.MeasurementsAsync());
    }

    [SqlFact]
    public async Task StartWithoutEnd_ClosedAsIncompleteAfterMaxDuration()
    {
        await using var env = await TestEnvironment.CreateAsync();
        env.Write(MeasurementEventType.Start, Dmc, DateTime.Now.AddHours(-13));
        await env.RunOnceAsync();

        using var scope = env.Services.CreateScope();
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<MeasurementFileProcessor>().CloseStaleMeasurementsAsync(CancellationToken.None));
        var m = Assert.Single(await env.MeasurementsAsync());
        Assert.Equal(MeasurementStatus.Incomplete, m.Status);
        Assert.Contains("No END within 12 h", m.ReviewReason);
    }
}

/// <summary>"Database temporarily unavailable" – needs no SQL Server: the database simply does not answer.</summary>
public class DatabaseUnavailableTests
{
    [Fact]
    public async Task DatabaseDown_FileIsKept_NothingCrashes_ProcessedWhenBack()
    {
        // Port 1 on localhost: nothing listens → connection fails fast.
        const string unreachable = "Server=tcp:127.0.0.1,1;Database=Nope;User Id=x;Password=x;Connect Timeout=2;TrustServerCertificate=True";
        var dbDown = await TestEnvironment.CreateAsync(connectionString: unreachable);
        var start = dbDown.Write(MeasurementEventType.Start, "DMC-DOWN", new DateTime(2026, 12, 15, 10, 0, 0));

        await dbDown.RunOnceAsync();                 // must not throw
        Assert.True(File.Exists(start));             // file kept for retry

        if (SqlFactAttribute.Server is null) { await dbDown.DisposeAsync(); return; }

        // Database is back: the same file is processed on the next pass.
        await using var dbUp = await TestEnvironment.CreateAsync();
        File.Copy(start, Path.Combine(dbUp.MachineFolder, Path.GetFileName(start)));
        File.SetLastWriteTime(Path.Combine(dbUp.MachineFolder, Path.GetFileName(start)), new DateTime(2026, 12, 15, 10, 0, 0));
        await dbDown.DisposeAsync();
        await dbUp.RunOnceAsync();
        Assert.Single(await dbUp.MeasurementsAsync());
    }
}
