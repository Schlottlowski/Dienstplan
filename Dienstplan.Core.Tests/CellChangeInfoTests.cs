namespace Dienstplan.Core.Tests;

public class CellChangeInfoTests
{
    private static ChangeLogEntry Entry(long id, int minute, string target, string previous = "18:30", string next = "19:00")
        => new(id, new DateTimeOffset(2026, 12, 1, 10, minute, 0, TimeSpan.Zero), target, previous, next, "manuell", "Nutzer");

    [Fact]
    public void LatestChangePerDateWinsAndNonDateTargetsAreIgnored()
    {
        var entries = new[]
        {
            Entry(3, 5, "07.12.2026 Schicht 1 Beginn", "18:00", "18:30"),
            Entry(2, 1, "07.12.2026 Schicht 2"),
            Entry(1, 9, "Einstellung Schichtbeginn"),
            Entry(4, 2, "08.12.2026 Premiere Saal 1")
        };

        var latest = CellChangeInfo.LatestByDate(entries);

        Assert.Equal(2, latest.Count);
        Assert.Equal(3, latest[new DateOnly(2026, 12, 7)].Id);
        Assert.Equal(4, latest[new DateOnly(2026, 12, 8)].Id);
    }

    [Fact]
    public void SameTimestampPrefersHigherId()
    {
        var latest = CellChangeInfo.LatestByDate(new[] { Entry(1, 0, "07.12.2026 A"), Entry(2, 0, "07.12.2026 B") });
        Assert.Equal(2, latest[new DateOnly(2026, 12, 7)].Id);
    }

    [Fact]
    public void TooltipShowsValuesAndSourceWithPlaceholderForEmpty()
    {
        var tip = CellChangeInfo.FormatTooltip(Entry(1, 0, "07.12.2026 Schicht 1", "", "Max"));
        Assert.Contains("07.12.2026 Schicht 1", tip);
        Assert.Contains("– → Max", tip);
        Assert.Contains("manuell (Nutzer)", tip);
    }

    [Fact]
    public void ShortOrInvalidTargetsHaveNoDate()
    {
        Assert.False(CellChangeInfo.TryGetDate("Ferien", out _));
        Assert.False(CellChangeInfo.TryGetDate("99.99.2026 x", out _));
    }
}
