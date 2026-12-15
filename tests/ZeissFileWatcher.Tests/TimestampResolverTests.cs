using ZeissFileWatcher.Application;
using ZeissFileWatcher.Domain;

namespace ZeissFileWatcher.Tests;

public class TimestampResolverTests
{
    private static readonly TimestampResolver Resolver = new(new DateResolutionOptions());
    private static TimeOnly T(string s) => TimeOnly.Parse(s);

    [Fact]
    public void SameDay_FromLastWriteTime_Reliable()
    {
        var r = Resolver.Resolve(T("14:33:51"), null, new DateTime(2026, 12, 15, 14, 33, 52), null);
        Assert.Equal(new DateTime(2026, 12, 15, 14, 33, 51), r.Value);
        Assert.Equal(DateResolutionMethod.FileLastWriteTime, r.Method);
        Assert.True(r.IsReliable);
        Assert.Equal(TimeSpan.FromSeconds(-1), r.Deviation);
    }

    [Fact]
    public void BeforeMidnight_WrittenAfterMidnight_PreviousDay()
    {
        var r = Resolver.Resolve(T("23:59:50"), null, new DateTime(2026, 12, 16, 0, 0, 4), null);
        Assert.Equal(new DateTime(2026, 12, 15, 23, 59, 50), r.Value);
        Assert.True(r.IsReliable);
    }

    [Fact]
    public void AfterMidnight_FileClockSlightlyBehind_NextDay()
    {
        var r = Resolver.Resolve(T("00:00:02"), null, new DateTime(2026, 12, 15, 23, 59, 58), null);
        Assert.Equal(new DateTime(2026, 12, 16, 0, 0, 2), r.Value);
    }

    [Fact]
    public void ProcessedDaysLater_StillUsesTheFileDate_NotToday()
    {
        // The application reads the file long after it was written (e.g. after downtime) – the date stays the file's.
        var r = Resolver.Resolve(T("10:00:00"), null, new DateTime(2026, 1, 3, 10, 0, 1), null);
        Assert.Equal(new DateTime(2026, 1, 3, 10, 0, 0), r.Value);
    }

    [Fact]
    public void LargeDeviation_IsFlaggedUnreliable_WithReason()
    {
        var r = Resolver.Resolve(T("10:00:00"), null, new DateTime(2026, 12, 15, 14, 0, 0), null);
        Assert.False(r.IsReliable);
        Assert.Contains("best guess", r.Note);
    }

    [Fact]
    public void FallsBackToCreationTime_AndSaysSo()
    {
        var r = Resolver.Resolve(T("10:00:00"), null, null, new DateTime(2026, 12, 15, 10, 0, 3));
        Assert.Equal(DateResolutionMethod.FileCreationTime, r.Method);
        Assert.Equal(new DateTime(2026, 12, 15, 10, 0, 0), r.Value);
        Assert.Contains("Preferred timestamp not available", r.Note);
    }

    [Fact]
    public void NoUsableTimestamp_IsUnresolved()
    {
        var r = Resolver.Resolve(T("10:00:00"), null, new DateTime(1601, 1, 1), null);   // Windows "no timestamp"
        Assert.Null(r.Value);
        Assert.Equal(DateResolutionMethod.Unresolved, r.Method);
        Assert.False(r.IsReliable);
    }

    [Fact]
    public void ExplicitDateInFile_WinsOverFileTimestamps()
    {
        var r = Resolver.Resolve(T("10:00:00"), new DateTime(2026, 12, 15, 10, 0, 0), new DateTime(2027, 5, 5), null);
        Assert.Equal(DateResolutionMethod.ExplicitInFile, r.Method);
        Assert.Equal(new DateTime(2026, 12, 15, 10, 0, 0), r.Value);
    }
}
