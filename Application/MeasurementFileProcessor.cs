using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ZeissFileWatcher.Domain;
using ZeissFileWatcher.Domain.Services;

namespace ZeissFileWatcher.Application;

public enum FileOutcome
{
    /// <summary>This file version was already handled (e.g. after a restart) – nothing done.</summary>
    AlreadyProcessed,

    /// <summary>Event stored and matched (see <see cref="FileProcessingResult.Match"/>).</summary>
    Stored,

    /// <summary>Event stored without a date (not paired) – needs review.</summary>
    StoredWithoutDate,

    /// <summary>The same event already exists; only the file was logged.</summary>
    Duplicate,

    /// <summary>The content could not be parsed; logged as invalid.</summary>
    Invalid
}

public sealed record FileProcessingResult(FileOutcome Outcome, MeasurementEvent? Event = null, MatchResult? Match = null, string? Note = null);

/// <summary>
/// Use case: process one CALYPSO file.
///   1. skip it if this exact file version was already handled (durable, survives restarts)
///   2. resolve the full date-time (CALYPSO writes only HH:mm:ss)
///   3. store the raw event
///   4. match it to a measurement and update status + duration
///   5. log the file as processed
/// Steps 3–5 are saved in ONE transaction. If saving fails (database down), nothing is stored, the exception
/// propagates and the caller retries the file later – the source file is never marked as done.
/// </summary>
public sealed class MeasurementFileProcessor
{
    private readonly IMeasurementStore _store;
    private readonly TimestampResolver _resolver;
    private readonly MeasurementMatcher _matcher;
    private readonly ProcessingOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger<MeasurementFileProcessor> _logger;

    public MeasurementFileProcessor(IMeasurementStore store, TimestampResolver resolver, IOptions<ProcessingOptions> options,
        TimeProvider time, ILogger<MeasurementFileProcessor> logger)
    {
        _store = store;
        _resolver = resolver;
        _options = options.Value;
        _matcher = new MeasurementMatcher(_options.MaxMeasurementDuration);
        _time = time;
        _logger = logger;
    }

    public async Task<FileProcessingResult> ProcessAsync(MeasurementFile file, CancellationToken ct)
    {
        if (await _store.IsFileProcessedAsync(file.Fingerprint, ct))
            return new FileProcessingResult(FileOutcome.AlreadyProcessed);

        var now = Now();
        var timestamp = _resolver.Resolve(file.RawTime, file.ExplicitDateTime, file.FileLastWriteTime, file.FileCreationTime);
        var e = new MeasurementEvent(file.DmcId, file.MachineNumber, file.EventType, timestamp,
            file.SourceFileName, file.SourceFilePath, file.Fingerprint, file.DetectedAt, now);

        if (timestamp.Value is not { } at)
        {
            e.MarkNeedsReview("Not paired: the calendar date could not be determined.");
            _store.Add(e);
            _store.Add(new FileProcessingRecord(file.SourceFileName, file.SourceFilePath, file.Fingerprint, file.DetectedAt, now,
                FileProcessingStatus.Processed, measurementEvent: e));
            await _store.SaveChangesAsync(ct);
            return new FileProcessingResult(FileOutcome.StoredWithoutDate, e, Note: timestamp.Note);
        }

        var window = _options.MaxMeasurementDuration;
        var candidates = await _store.GetCandidatesAsync(file.DmcId, file.MachineNumber, at - window, at + window, ct);
        var match = _matcher.Match(e, candidates, now);

        if (match.Outcome == MatchOutcome.Duplicate)
        {
            _store.Add(new FileProcessingRecord(file.SourceFileName, file.SourceFilePath, file.Fingerprint, file.DetectedAt, now,
                FileProcessingStatus.Duplicate, $"Same {file.EventType} already stored in measurement {match.Measurement?.Id}."));
            await _store.SaveChangesAsync(ct);
            return new FileProcessingResult(FileOutcome.Duplicate, Match: match);
        }

        if (match.IsNew) _store.Add(match.Measurement!);
        _store.Add(e);
        _store.Add(new FileProcessingRecord(file.SourceFileName, file.SourceFilePath, file.Fingerprint, file.DetectedAt, now,
            FileProcessingStatus.Processed, measurementEvent: e));
        await _store.SaveChangesAsync(ct);

        return new FileProcessingResult(FileOutcome.Stored, e, match, timestamp.Note);
    }

    /// <summary>Logs a file whose content could not be parsed, so it is not retried until it changes.</summary>
    public async Task RecordInvalidAsync(string fileName, string filePath, string fingerprint, DateTime detectedAt, string error, CancellationToken ct)
    {
        if (await _store.IsFileProcessedAsync(fingerprint, ct)) return;
        _store.Add(new FileProcessingRecord(fileName, filePath, fingerprint, detectedAt, Now(), FileProcessingStatus.Invalid, error));
        await _store.SaveChangesAsync(ct);
    }

    /// <summary>START without END: running measurements older than MaxMeasurementDuration become Incomplete.</summary>
    public async Task<int> CloseStaleMeasurementsAsync(CancellationToken ct)
    {
        var now = Now();
        var stale = await _store.GetRunningStartedBeforeAsync(now - _options.MaxMeasurementDuration, ct);
        foreach (var m in stale)
            m.MarkIncomplete($"No END within {_options.MaxMeasurementDuration.TotalHours:0.#} h of the START.", now);
        if (stale.Count > 0)
        {
            await _store.SaveChangesAsync(ct);
            _logger.LogWarning("{Count} measurement(s) had no END within {Hours} h and were marked Incomplete.", stale.Count, _options.MaxMeasurementDuration.TotalHours);
        }
        return stale.Count;
    }

    private DateTime Now() => DateTime.SpecifyKind(_time.GetLocalNow().DateTime, DateTimeKind.Unspecified);
}
