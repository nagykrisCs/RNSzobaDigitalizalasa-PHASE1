using System.Text;
using ZeissFileWatcher.Domain;
using ZeissFileWatcher.Infrastructure.Files;

namespace ZeissFileWatcher.Tests;

public class ParserTests
{
    private const string Dmc = "45320306810000000000z09052314150853";

    [Theory]
    [InlineData(Dmc + "start.txt", MeasurementEventType.Start)]
    [InlineData(Dmc + "end.txt", MeasurementEventType.End)]
    [InlineData(Dmc + "START.TXT", MeasurementEventType.Start)]
    public void FileName_GivesDmcAndType(string fileName, MeasurementEventType expected)
    {
        Assert.True(CalypsoFileParser.TryParseFileName(fileName, out var dmc, out var type));
        Assert.Equal(Dmc, dmc);
        Assert.Equal(expected, type);
    }

    [Theory]
    [InlineData("start.txt")]          // no DMC
    [InlineData("notes.txt")]
    [InlineData(Dmc + "start.csv")]
    public void OtherFiles_AreIgnored(string fileName) =>
        Assert.False(CalypsoFileParser.TryParseFileName(fileName, out _, out _));

    [Theory]
    [InlineData("14:33:51\t192161\r\n")]                                   // confirmed format: TAB
    [InlineData("14:33:51                192161                    \r\n")] // spaces, as in an earlier real sample
    public void Content_TabOrSpaces(string content)
    {
        Assert.True(CalypsoFileParser.TryParseContent(content, null, out var parsed, out _));
        Assert.Equal(new TimeOnly(14, 33, 51), parsed!.RawTime);
        Assert.Equal("192161", parsed.MachineNumber);
        Assert.Null(parsed.ExplicitDateTime);
    }

    [Fact]
    public void Content_WithFullDate_IsTakenAsIs()
    {
        Assert.True(CalypsoFileParser.TryParseContent("2026-12-15 14:33:51\t192161", null, out var parsed, out _));
        Assert.Equal(new DateTime(2026, 12, 15, 14, 33, 51), parsed!.ExplicitDateTime);
    }

    [Fact]
    public void MachineMissing_UsesFolderMachine_OrFails()
    {
        Assert.True(CalypsoFileParser.TryParseContent("14:33:51", "192162", out var parsed, out _));
        Assert.Equal("192162", parsed!.MachineNumber);
        Assert.False(CalypsoFileParser.TryParseContent("14:33:51", null, out _, out var error));
        Assert.Contains("machine", error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("14:3")]           // half written
    [InlineData("garbage 192161")]
    [InlineData("25:00:00\t1")]
    public void InvalidContent_ReturnsError(string content) =>
        Assert.False(CalypsoFileParser.TryParseContent(content, null, out _, out _));

    [Fact]
    public void Fingerprint_SameNameAndContent_Equal_OtherwiseDifferent()
    {
        var a = Encoding.ASCII.GetBytes("14:33:51\t192161");
        var b = Encoding.ASCII.GetBytes("15:00:00\t192161");
        Assert.Equal(CalypsoFileParser.Fingerprint("Xstart.txt", a), CalypsoFileParser.Fingerprint("XSTART.TXT", a));
        Assert.NotEqual(CalypsoFileParser.Fingerprint("Xstart.txt", a), CalypsoFileParser.Fingerprint("Xstart.txt", b));
        Assert.NotEqual(CalypsoFileParser.Fingerprint("Xstart.txt", a), CalypsoFileParser.Fingerprint("Xend.txt", a));
    }
}
