using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ZeissFileWatcher.Application;
using ZeissFileWatcher.Domain.Services;
using ZeissFileWatcher.Infrastructure.Files;

namespace ZeissFileWatcher.Infrastructure.Hosting;

/// <summary>
/// Connects the folder watcher to the processing use case. Every file gets its own DI scope (fresh DbContext),
/// so a failed save never leaves half-tracked changes behind. Errors are classified for the log:
/// storage/database problems (retry later) vs. application errors (a bug – also retried, but logged as such).
/// </summary>
public sealed class MeasurementFileSink(IServiceScopeFactory scopes, ILogger<MeasurementFileSink> logger) : IMeasurementFileSink
{
    public async Task<SinkResult> HandleAsync(MeasurementFile file, CancellationToken ct)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var result = await scope.ServiceProvider.GetRequiredService<MeasurementFileProcessor>().ProcessAsync(file, ct);
            Log(file, result);
            return SinkResult.Done;
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            logger.LogError("DATABASE: could not store {File} ({Message}). The file is kept and retried.", file.SourceFileName, Innermost(ex).Message);
            return SinkResult.RetryLater;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "APPLICATION ERROR while processing {File}. The file is kept and retried.", file.SourceFileName);
            return SinkResult.RetryLater;
        }
    }

    public async Task<SinkResult> HandleInvalidAsync(string fileName, string filePath, string fingerprint, DateTime detectedAt, string error, CancellationToken ct)
    {
        try
        {
            using var scope = scopes.CreateScope();
            await scope.ServiceProvider.GetRequiredService<MeasurementFileProcessor>().RecordInvalidAsync(fileName, filePath, fingerprint, detectedAt, error, ct);
            return SinkResult.Done;
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            logger.LogError("DATABASE: could not log invalid file {File} ({Message}).", fileName, Innermost(ex).Message);
            return SinkResult.RetryLater;
        }
    }

    private void Log(MeasurementFile file, FileProcessingResult result)
    {
        var e = result.Event;
        var m = result.Match?.Measurement;
        var when = e?.ResolvedDateTime is { } t ? $"{t:yyyy-MM-dd HH:mm:ss}" : $"{file.RawTime:HH:mm:ss} (no date)";
        var head = $"[{file.MachineNumber}] {file.EventType.ToString().ToUpperInvariant(),-5} {file.DmcId} {when}";

        switch (result.Outcome)
        {
            case FileOutcome.AlreadyProcessed:
                logger.LogDebug("{Head} → already processed", head);
                return;
            case FileOutcome.Duplicate:
                logger.LogInformation("{Head} → duplicate of measurement {Id}, skipped", head, m?.Id);
                return;
            case FileOutcome.StoredWithoutDate:
                logger.LogWarning("{Head} → stored WITHOUT date, not paired: {Note}", head, result.Note);
                return;
        }

        var text = result.Match!.Outcome switch
        {
            MatchOutcome.Started => $"measurement {m!.Id} started",
            MatchOutcome.Completed => $"measurement {m!.Id} completed, duration {Duration(m.ActualDurationSeconds)}",
            MatchOutcome.CompletedLateStart => $"START added to measurement {m!.Id} (END came first), duration {Duration(m.ActualDurationSeconds)}",
            MatchOutcome.WaitingForStart => $"measurement {m!.Id} waiting for its START",
            _ => $"measurement {m?.Id} NEEDS REVIEW: {result.Match.Note}"
        };
        if (result.Match.Outcome == MatchOutcome.NeedsReview) logger.LogWarning("{Head} → {Text}", head, text);
        else logger.LogInformation("{Head} → {Text}", head, text);

        foreach (var old in result.Match.MarkedIncomplete)
            logger.LogWarning("Measurement {Id} ({Dmc}) never got an END → Incomplete.", old.Id, old.DmcId);
        if (e is { DateIsReliable: false })
            logger.LogWarning("{File}: date is uncertain – {Note}", file.SourceFileName, e.Note);
    }

    private static string Duration(int? seconds) => seconds is { } s ? TimeSpan.FromSeconds(s).ToString(@"hh\:mm\:ss") : "?";

    private static bool IsStorageError(Exception ex) =>
        ex is DbUpdateException or SqlException or TimeoutException
        || ex is InvalidOperationException && Innermost(ex) is SqlException          // EF retry strategy exhausted
        || ex.InnerException is not null && IsStorageError(ex.InnerException);

    private static Exception Innermost(Exception ex) => ex.InnerException is null ? ex : Innermost(ex.InnerException);
}
