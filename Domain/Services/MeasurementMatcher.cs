namespace ZeissFileWatcher.Domain.Services;

public enum MatchOutcome
{
    /// <summary>START opened a new measurement (InProgress).</summary>
    Started,

    /// <summary>END completed a running (or previously incomplete) measurement.</summary>
    Completed,

    /// <summary>START arrived after its END; the measurement is now complete.</summary>
    CompletedLateStart,

    /// <summary>END without START: new measurement WaitingForStart.</summary>
    WaitingForStart,

    /// <summary>The same timestamp is already stored for this DMC/machine – nothing changed.</summary>
    Duplicate,

    /// <summary>Stored and linked, but more than one pairing was possible (or it conflicts) – flagged for review.</summary>
    NeedsReview
}

/// <param name="Measurement">The measurement the event was linked to (null for Duplicate).</param>
/// <param name="IsNew">True if <paramref name="Measurement"/> was created by this call (the caller must add it to the store).</param>
/// <param name="MarkedIncomplete">Older running measurements that became Incomplete because of a newer START.</param>
public sealed record MatchResult(
    MatchOutcome Outcome,
    Measurement? Measurement,
    bool IsNew,
    IReadOnlyList<Measurement> MarkedIncomplete,
    string? Note = null);

/// <summary>
/// Pairs START and END events into measurement cycles. Pure domain logic: no database, no files – the caller
/// passes in the existing measurements of the same DMC on the same machine ("candidates").
///
/// Rules (same DMC + same machine, by time; a START and an END further apart than MaxMeasurementDuration never pair):
///
///   START at t
///     • a measurement already starting at t → Duplicate
///     • exactly one END-only measurement ending at/after t, with no other START in between → the START belongs to it
///     • several such END-only measurements → ambiguous: new measurement, flagged for review (not guessed)
///     • otherwise → new running measurement
///     • afterwards, every running measurement that is not the latest START of this DMC/machine becomes Incomplete
///       (a machine cannot measure the same part twice at the same time)
///
///   END at t
///     • a measurement already ending at t → Duplicate
///     • the latest START at/before t is still open → it is completed (duration = END − START)
///     • the latest START at/before t already has a different END → conflict: END stored as its own
///       measurement, flagged for review
///     • no START at/before t → new measurement WaitingForStart (a late START can still complete it)
/// </summary>
public sealed class MeasurementMatcher
{
    private readonly TimeSpan _maxDuration;

    public MeasurementMatcher(TimeSpan maxMeasurementDuration)
    {
        if (maxMeasurementDuration <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(maxMeasurementDuration));
        _maxDuration = maxMeasurementDuration;
    }

    public MatchResult Match(MeasurementEvent e, IEnumerable<Measurement> candidates, DateTime now)
    {
        var t = e.ResolvedDateTime ?? throw new ArgumentException("Only events with a resolved date can be matched.", nameof(e));
        var same = candidates.Where(m => m.DmcId == e.DmcId && m.MachineNumber == e.MachineNumber).ToList();

        return e.EventType == MeasurementEventType.Start ? MatchStart(e, t, same, now) : MatchEnd(e, t, same, now);
    }

    private MatchResult MatchStart(MeasurementEvent start, DateTime t, List<Measurement> same, DateTime now)
    {
        if (same.FirstOrDefault(m => m.StartedAt == t) is { } existing)
            return new MatchResult(MatchOutcome.Duplicate, existing, false, []);

        var waiting = same
            .Where(m => m.StartedAt is null && m.FinishedAt is { } f && f >= t && f - t <= _maxDuration
                        && !same.Any(o => o.StartedAt is { } s && s > t && s <= f))   // another START in between owns that END
            .ToList();

        MatchResult result;
        if (waiting.Count == 1)
        {
            waiting[0].AttachStart(start, now);
            result = new MatchResult(MatchOutcome.CompletedLateStart, waiting[0], false, []);
        }
        else
        {
            var measurement = Measurement.FromStart(start, now);
            same.Add(measurement);
            if (waiting.Count > 1)
            {
                var note = $"Ambiguous: {waiting.Count} END-only measurements could belong to this START – not paired automatically.";
                measurement.FlagForReview(note, now);
                start.MarkNeedsReview(note, measurement);
                result = new MatchResult(MatchOutcome.NeedsReview, measurement, true, [], note);
            }
            else
            {
                result = new MatchResult(MatchOutcome.Started, measurement, true, []);
            }
        }

        return result with { MarkedIncomplete = CloseSupersededRuns(same, now) };
    }

    private MatchResult MatchEnd(MeasurementEvent end, DateTime t, List<Measurement> same, DateTime now)
    {
        if (same.FirstOrDefault(m => m.FinishedAt == t) is { } existing)
            return new MatchResult(MatchOutcome.Duplicate, existing, false, []);

        var latestStart = same
            .Where(m => m.StartedAt is { } s && s <= t && t - s <= _maxDuration)
            .MaxBy(m => m.StartedAt);

        if (latestStart is { FinishedAt: null })
        {
            latestStart.Complete(end, now);
            return new MatchResult(MatchOutcome.Completed, latestStart, false, []);
        }

        var measurement = Measurement.FromEndOnly(end, now);
        if (latestStart is not null)
        {
            var note = $"Conflict: the latest START ({latestStart.StartedAt:yyyy-MM-dd HH:mm:ss}, measurement {latestStart.Id}) " +
                       $"already has an END ({latestStart.FinishedAt:yyyy-MM-dd HH:mm:ss}).";
            measurement.FlagForReview(note, now);
            end.MarkNeedsReview(note, measurement);
            return new MatchResult(MatchOutcome.NeedsReview, measurement, true, [], note);
        }

        return new MatchResult(MatchOutcome.WaitingForStart, measurement, true, []);
    }

    /// <summary>Only the latest START of a DMC/machine can still be running; older running ones become Incomplete.</summary>
    private static IReadOnlyList<Measurement> CloseSupersededRuns(List<Measurement> same, DateTime now)
    {
        var latest = same.Where(m => m.StartedAt.HasValue).Max(m => m.StartedAt);
        var superseded = same.Where(m => m.Status == MeasurementStatus.InProgress && m.StartedAt < latest).ToList();
        foreach (var m in superseded)
            m.MarkIncomplete($"No END before a newer START of the same DMC on this machine ({latest:yyyy-MM-dd HH:mm:ss}).", now);
        return superseded;
    }
}
