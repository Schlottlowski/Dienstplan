using Dienstplan.Core;

namespace Dienstplan.Core.Tests;

public class HolidayCalendarTests
{
    private static readonly Holiday Summer = new("Sommerferien", new DateOnly(2026, 8, 3), new DateOnly(2026, 9, 14), false);

    [Fact]
    public void MarksDaysInsideRangeInclusiveAndNotOutside()
    {
        var calendar = new HolidayCalendar([Summer]);

        Assert.True(calendar.IsHoliday(new DateOnly(2026, 8, 3)));
        Assert.True(calendar.IsHoliday(new DateOnly(2026, 9, 14)));
        Assert.False(calendar.IsHoliday(new DateOnly(2026, 8, 2)));
        Assert.False(calendar.IsHoliday(new DateOnly(2026, 9, 15)));
        Assert.Null(calendar.Describe(new DateOnly(2026, 10, 1)));
    }

    [Fact]
    public void DescribeListsOverlappingNamesOnceAndSchoolCinema()
    {
        var other = new Holiday("Sommerferien", new DateOnly(2026, 8, 10), new DateOnly(2026, 8, 12), true);
        var calendar = new HolidayCalendar(
            [Summer, other, new Holiday("Brückentag", new DateOnly(2026, 8, 11), new DateOnly(2026, 8, 11), true)],
            [new SchoolCinemaPeriod(new DateOnly(2026, 8, 11), new DateOnly(2026, 8, 13))]);

        Assert.Equal("Sommerferien\nBrückentag\nSchulkinowoche", calendar.Describe(new DateOnly(2026, 8, 11)));
        Assert.Equal("Schulkinowoche", new HolidayCalendar([], calendar_cinema()).Describe(new DateOnly(2026, 8, 12)));
    }

    private static SchoolCinemaPeriod[] calendar_cinema()
        => [new SchoolCinemaPeriod(new DateOnly(2026, 8, 11), new DateOnly(2026, 8, 13))];
}
