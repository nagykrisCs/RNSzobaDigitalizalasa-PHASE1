using ZeissFileWatcher.Domain;
using ZeissFileWatcher.Domain.Services;

namespace ZeissFileWatcher.Tests;

/// <summary>The matching rules, without a database: every scenario from the brief.</summary>
public class MatcherTests
{
    private static readonly DateTime T0 = new(2026, 12, 15, 10, 0, 0);
    private readonly MeasurementMatcher _matcher = new(TimeSpan.FromHours(12));
    private readonly List<Measurement> _db = [];
    private int _file;

    private MeasurementEvent Event(MeasurementEventType type, DateTime at, string dmc = "DMC1", string machine = "192161", bool reliable = true) =>
        new(dmc, machine, type,
            new ResolvedTimestamp(TimeOnly.FromDateTime(at), at, DateResolutionMethod.FileLastWriteTime, at, TimeSpan.Zero, reliable),
            $"f{++_file}.txt", "/x", $"fp{_file}", at, at);

    private MatchResult Apply(MeasurementEvent e)
    {
        var r = _matcher.Match(e, _db, T0);
        if (r.IsNew) _db.Add(r.Measurement!);
        return r;
    }

    private MatchResult Start(DateTime at, string dmc = "DMC1", string machine = "192161") => Apply(Event(MeasurementEventType.Start, at, dmc, machine));
    private MatchResult End(DateTime at, string dmc = "DMC1", string machine = "192161") => Apply(Event(MeasurementEventType.End, at, dmc, machine));

    [Fact]
    public void StartThenEnd_Completed_WithDuration()
    {
        Assert.Equal(MatchOutcome.Started, Start(T0).Outcome);
        var end = End(T0.AddMinutes(6));
        Assert.Equal(MatchOutcome.Completed, end.Outcome);
        var m = Assert.Single(_db);
        Assert.Equal(MeasurementStatus.Completed, m.Status);
        Assert.Equal(360, m.ActualDurationSeconds);
        Assert.False(m.RequiresReview);
    }

    [Fact]
    public void EndBeforeStart_WaitsThenCompletes()
    {
        Assert.Equal(MatchOutcome.WaitingForStart, End(T0.AddMinutes(6)).Outcome);
        Assert.Equal(MeasurementStatus.WaitingForStart, _db[0].Status);
        Assert.Equal(MatchOutcome.CompletedLateStart, Start(T0).Outcome);
        Assert.Equal(360, Assert.Single(_db).ActualDurationSeconds);
    }

    [Fact]
    public void StartWithoutEnd_NewerStart_MarksOldIncomplete()
    {
        Start(T0);
        var second = Start(T0.AddMinutes(20));
        Assert.Single(second.MarkedIncomplete);
        Assert.Equal(MeasurementStatus.Incomplete, _db[0].Status);
        Assert.Equal(MeasurementStatus.InProgress, _db[1].Status);
    }

    [Fact]
    public void LateEndOfAnOlderStart_StillCompletesIt()
    {
        Start(T0);                       // A
        Start(T0.AddMinutes(20));        // B → A Incomplete
        End(T0.AddMinutes(10));          // A's END arrives late
        Assert.Equal(MeasurementStatus.Completed, _db[0].Status);
        Assert.Equal(600, _db[0].ActualDurationSeconds);
        Assert.Equal(MeasurementStatus.InProgress, _db[1].Status);
    }

    [Fact]
    public void OlderStartArrivingAfterNewerStart_IsMarkedIncomplete()
    {
        Start(T0.AddMinutes(20));        // B first
        var a = Start(T0);               // A arrives late
        Assert.Equal(MeasurementStatus.Incomplete, a.Measurement!.Status);
        Assert.Equal(MeasurementStatus.InProgress, _db[0].Status);
    }

    [Fact]
    public void SameDmcMeasuredTwice_TwoCycles()
    {
        Start(T0); End(T0.AddMinutes(5));
        Start(T0.AddMinutes(30)); End(T0.AddMinutes(37));
        Assert.Equal([300, 420], _db.Select(m => m.ActualDurationSeconds ?? 0));
    }

    [Fact]
    public void DuplicateStartAndEnd_AreDetected()
    {
        Start(T0); End(T0.AddMinutes(5));
        Assert.Equal(MatchOutcome.Duplicate, Start(T0).Outcome);
        Assert.Equal(MatchOutcome.Duplicate, End(T0.AddMinutes(5)).Outcome);
        Assert.Single(_db);
    }

    [Fact]
    public void SecondDifferentEnd_IsFlaggedNotGuessed()
    {
        Start(T0); End(T0.AddMinutes(5));
        var r = End(T0.AddMinutes(8));
        Assert.Equal(MatchOutcome.NeedsReview, r.Outcome);
        Assert.True(r.Measurement!.RequiresReview);
        Assert.Contains("Conflict", r.Measurement.ReviewReason);
        Assert.Equal(300, _db[0].ActualDurationSeconds);   // the first pairing is untouched
    }

    [Fact]
    public void TwoWaitingEnds_OneStart_IsAmbiguous_NotGuessed()
    {
        End(T0.AddMinutes(5));
        End(T0.AddMinutes(9));
        var r = Start(T0);
        Assert.Equal(MatchOutcome.NeedsReview, r.Outcome);
        Assert.Contains("Ambiguous", r.Note);
        Assert.All(_db.Where(m => m.StartedAt is null), m => Assert.Equal(MeasurementStatus.WaitingForStart, m.Status));
    }

    [Fact]
    public void OtherMachine_OrBeyondMaxDuration_NotPaired()
    {
        Start(T0, machine: "192161");
        Assert.Equal(MatchOutcome.WaitingForStart, End(T0.AddMinutes(5), machine: "192162").Outcome);
        Assert.Equal(MatchOutcome.WaitingForStart, End(T0.AddHours(13)).Outcome);
    }

    [Fact]
    public void AcrossMidnight_Completes()
    {
        var start = new DateTime(2026, 12, 15, 23, 55, 0);
        Start(start);
        End(start.AddMinutes(12.5));
        Assert.Equal(750, Assert.Single(_db).ActualDurationSeconds);
    }

    [Fact]
    public void UncertainDate_IsLinkedButFlagged()
    {
        var r = Apply(Event(MeasurementEventType.Start, T0, reliable: false));
        Assert.True(r.Measurement!.RequiresReview);
        Assert.Contains("uncertain", r.Measurement.ReviewReason);
    }

    [Fact]
    public void NegativeDuration_IsImpossible()
    {
        var m = Measurement.FromStart(Event(MeasurementEventType.Start, T0), T0);
        Assert.Throws<InvalidOperationException>(() => m.Complete(Event(MeasurementEventType.End, T0.AddMinutes(-1)), T0));
    }
}
