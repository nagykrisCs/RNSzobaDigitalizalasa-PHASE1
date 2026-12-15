using Microsoft.Extensions.Options;
using ZeissFileWatcher.Domain;

namespace ZeissFileWatcher.Application;

/// <summary>
/// Builds the full date-time of an event. CALYPSO only writes HH:mm:ss, so the calendar date comes from a file
/// timestamp (provisional – to be validated against real CALYPSO behaviour):
///
///   1. If the file contains a full date-time, it is used as is (ExplicitInFile).
///   2. Otherwise the configured file timestamp (default: last-write time) is the reference, and the date is the
///      day (yesterday / today / tomorrow of the reference) on which the CALYPSO time is CLOSEST to it.
///      → 23:59:50 written at 00:00:03 resolves to the previous day; midnight-crossing measurements work.
///   3. If the chosen time is further from the reference than MaxDeviation, the date is flagged unreliable.
///   4. Without any usable timestamp the event stays without a date (Unresolved) and is not paired.
///
/// The current system date is never used: files may be processed late, after midnight, or after a restart.
/// </summary>
public sealed class TimestampResolver
{
    private static readonly DateTime EarliestPlausible = new(2000, 1, 1);
    private readonly DateResolutionOptions _options;

    public TimestampResolver(IOptions<ProcessingOptions> options) => _options = options.Value.DateResolution;

    public TimestampResolver(DateResolutionOptions options) => _options = options;

    public ResolvedTimestamp Resolve(TimeOnly rawTime, DateTime? explicitDateTime, DateTime? lastWriteTime, DateTime? creationTime)
    {
        if (explicitDateTime is { } exact)
            return new ResolvedTimestamp(rawTime, Plain(exact), DateResolutionMethod.ExplicitInFile, null, null, true);

        var sources = _options.Source == DateReferenceSource.LastWriteTime
            ? new[] { (DateResolutionMethod.FileLastWriteTime, lastWriteTime), (DateResolutionMethod.FileCreationTime, creationTime) }
            : new[] { (DateResolutionMethod.FileCreationTime, creationTime), (DateResolutionMethod.FileLastWriteTime, lastWriteTime) };

        foreach (var (method, value) in sources)
        {
            if (value is not { } reference || reference < EarliestPlausible) continue;   // e.g. 1601-01-01 = "no timestamp"
            reference = Plain(reference);

            var resolved = ClosestOccurrence(rawTime, reference);
            var deviation = resolved - reference;
            var reliable = deviation.Duration() <= _options.MaxDeviation;
            var note = reliable ? null
                : $"CALYPSO time {rawTime:HH:mm:ss} is {Format(deviation)} away from the file's {Describe(method)} " +
                  $"({reference:yyyy-MM-dd HH:mm:ss}); the file may have been written or copied later – date is a best guess.";
            if (method != (_options.Source == DateReferenceSource.LastWriteTime ? DateResolutionMethod.FileLastWriteTime : DateResolutionMethod.FileCreationTime))
                note = $"Preferred timestamp not available, used {Describe(method)}. {note}".Trim();

            return new ResolvedTimestamp(rawTime, resolved, method, reference, deviation, reliable, note);
        }

        return new ResolvedTimestamp(rawTime, null, DateResolutionMethod.Unresolved, null, null, false,
            "No usable file timestamp – the calendar date could not be determined.");
    }

    private static DateTime ClosestOccurrence(TimeOnly time, DateTime reference) =>
        new[] { -1, 0, 1 }
            .Select(days => reference.Date.AddDays(days) + time.ToTimeSpan())
            .MinBy(candidate => (candidate - reference).Duration());

    /// <summary>All times are plain local factory time (no time zone), like the existing database.</summary>
    private static DateTime Plain(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Unspecified);

    private static string Describe(DateResolutionMethod method) =>
        method == DateResolutionMethod.FileLastWriteTime ? "last-write time" : "creation time";

    private static string Format(TimeSpan span) =>
        $"{(span < TimeSpan.Zero ? "-" : "+")}{span.Duration():hh\\:mm\\:ss}";
}
