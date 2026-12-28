namespace Dienstplan.Core.Tests;

public class EventShiftHintsTests
{
    private static readonly DateOnly Monday = new(2026, 12, 7);
    private readonly ShiftPlanEngine _engine = new(new DienstplanSettings());

    private static ShiftAssignment Shift(DateOnly date, ShiftType type)
        => new() { Date = date, Shift = type };

    private static SpecialEvent Event(TimeSpan? time)
        => new() { SourceKey = "k", Date = Monday, StartTime = time, Kind = "Premiere", Cinema = "Saal 1" };

    private IReadOnlyList<ShiftHint> Build(SpecialEvent item)
        => EventShiftHints.Build(_engine, item, Shift(item.Date, ShiftType.Shift1), Shift(item.Date, ShiftType.Shift2));

    [Fact]
    public void EventInShift1PreparesPreviousDayShift2()
    {
        var hints = Build(Event(new TimeSpan(15, 0, 0)));

        Assert.Contains(hints, h => h.Kind == ShiftHintKind.Event && h.Shift == ShiftType.Shift1 && h.Date == Monday);
        var preparation = Assert.Single(hints, h => h.Kind == ShiftHintKind.Preparation);
        Assert.Equal(Monday.AddDays(-1), preparation.Date);
        Assert.Equal(ShiftType.Shift2, preparation.Shift);
    }

    [Fact]
    public void EventInShift2PreparesShift1OfSameDay()
    {
        var hints = Build(Event(new TimeSpan(20, 0, 0)));

        var preparation = Assert.Single(hints, h => h.Kind == ShiftHintKind.Preparation);
        Assert.Equal(Monday, preparation.Date);
        Assert.Equal(ShiftType.Shift1, preparation.Shift);
    }

    [Fact]
    public void EventDuringOverlapMarksHandoverInBothShifts()
    {
        var hints = Build(Event(new TimeSpan(18, 15, 0)));

        Assert.Equal(2, hints.Count(h => h.Kind == ShiftHintKind.Handover));
        Assert.Equal(2, hints.Count(h => h.Kind == ShiftHintKind.Event));
    }

    [Fact]
    public void EventWithoutTimeOrOutsideShiftsHasNoHintsButNeedsAttention()
    {
        Assert.Empty(Build(Event(null)));
        Assert.Empty(Build(Event(new TimeSpan(4, 0, 0))));

        var items = new[] { Event(null), Event(new TimeSpan(4, 0, 0)), Event(new TimeSpan(15, 0, 0)) };
        var found = EventShiftHints.FindEventsNeedingAttention(
            _engine, items, (date, type) => Shift(date, type), Monday);
        Assert.Equal(2, found.Count);

        var future = EventShiftHints.FindEventsNeedingAttention(
            _engine, items, (date, type) => Shift(date, type), Monday.AddDays(1));
        Assert.Empty(future);
    }
}
