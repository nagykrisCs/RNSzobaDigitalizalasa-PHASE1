using ZeissFileWatcher.Domain;

namespace ZeissFileWatcher.Application;

public enum RecordOutcome
{
    /// <summary>Start file → new running measurement.</summary>
    Started,

    /// <summary>End file → running measurement completed.</summary>
    Completed,

    /// <summary>Start file arrived after its end file → measurement completed.</summary>
    CompletedLateStart,

    /// <summary>End file without a matching start → stored with status EndWithoutStart.</summary>
    EndWithoutStart,

    /// <summary>The same event is already stored (e.g. the file was read twice) → nothing changed.</summary>
    Duplicate
}

public sealed record RecordResult(RecordOutcome Outcome, CalypsoMeasurement Measurement, CalypsoMeasurement? Replaced = null);

/// <summary>
/// Use case: record one CALYPSO start/end file in the measurement table.
///
/// Pairing rules (always the same DMC on the same machine):
///  - START: if an identical start is stored → duplicate. If an earlier start of this DMC is still running,
///    it is marked StartWithoutEnd (aborted / restarted). If an end without start is waiting (files processed in
///    the wrong order) and fits, the start is added to it. Otherwise → a new running measurement.
///  - END: if an identical end is stored → duplicate. Otherwise it completes the latest running measurement that
///    started before it and not longer than MaxMeasurementDuration ago. If there is none → EndWithoutStart.
/// An end is never paired with a later start, so a negative duration cannot occur.
/// </summary>
public sealed class MeasurementRecorder
{
    private readonly IMeasurementRepository _repository;
    private readonly TimeSpan _maxMeasurementDuration;
    private readonly TimeProvider _time;

    public MeasurementRecorder(IMeasurementRepository repository, TimeSpan maxMeasurementDuration, TimeProvider? time = null)
    {
        _repository = repository;
        _maxMeasurementDuration = maxMeasurementDuration;
        _time = time ?? TimeProvider.System;
    }

    public RecordResult Record(MeasurementFileEvent e)
    {
        var now = _time.GetLocalNow().DateTime;
        var rows = _repository.Find(e.DmcCode, e.MachineNumber);

        var result = e.Kind == MeasurementEventKind.Start ? RecordStart(e, rows, now) : RecordEnd(e, rows, now);

        if (result.Outcome != RecordOutcome.Duplicate)
            _repository.Save();
        return result;
    }

    private RecordResult RecordStart(MeasurementFileEvent start, IReadOnlyList<CalypsoMeasurement> rows, DateTime now)
    {
        var duplicate = rows.FirstOrDefault(r => r.StartedAt == start.Timestamp);
        if (duplicate is not null) return new RecordResult(RecordOutcome.Duplicate, duplicate);

        var waitingEnd = rows
            .Where(r => r.Status == MeasurementStatus.EndWithoutStart
                        && r.FinishedAt >= start.Timestamp
                        && r.FinishedAt - start.Timestamp <= _maxMeasurementDuration)
            .OrderBy(r => r.FinishedAt)
            .FirstOrDefault();
        if (waitingEnd is not null)
        {
            waitingEnd.AddLateStart(start, now);
            return new RecordResult(RecordOutcome.CompletedLateStart, waitingEnd);
        }

        var stillRunning = rows
            .Where(r => r.Status == MeasurementStatus.Running && r.StartedAt < start.Timestamp)
            .OrderByDescending(r => r.StartedAt)
            .FirstOrDefault();
        stillRunning?.MarkStartWithoutEnd(now);

        var measurement = CalypsoMeasurement.FromStart(start, now);
        _repository.Add(measurement);
        return new RecordResult(RecordOutcome.Started, measurement, stillRunning);
    }

    private RecordResult RecordEnd(MeasurementFileEvent end, IReadOnlyList<CalypsoMeasurement> rows, DateTime now)
    {
        var duplicate = rows.FirstOrDefault(r => r.FinishedAt == end.Timestamp);
        if (duplicate is not null) return new RecordResult(RecordOutcome.Duplicate, duplicate);

        var running = rows
            .Where(r => r.Status == MeasurementStatus.Running
                        && r.StartedAt <= end.Timestamp
                        && end.Timestamp - r.StartedAt <= _maxMeasurementDuration)
            .OrderByDescending(r => r.StartedAt)
            .FirstOrDefault();
        if (running is not null)
        {
            running.Complete(end, now);
            return new RecordResult(RecordOutcome.Completed, running);
        }

        var orphan = CalypsoMeasurement.FromEndOnly(end, now);
        _repository.Add(orphan);
        return new RecordResult(RecordOutcome.EndWithoutStart, orphan);
    }
}
