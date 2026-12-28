namespace Dienstplan.Core;

public enum ShiftHintKind
{
    Event,
    Handover,
    Preparation
}

public sealed record ShiftHint(
    DateOnly Date,
    ShiftType Shift,
    ShiftHintKind Kind,
    SpecialEvent Event)
{
    public string Text => Kind switch
    {
        ShiftHintKind.Handover => "Übergabe",
        ShiftHintKind.Preparation =>
            $"Vorbereitung: {Describe(Event)} ({Event.Date:dd.MM.})",
        _ => Describe(Event)
    };

    private static string Describe(SpecialEvent item)
        => $"{item.Kind} · {item.Cinema} · {item.StartTime:h\\:mm}";
}

public static class EventShiftHints
{
    /// <summary>
    /// Berechnet Markierungen für die Schichten, in denen eine Vorstellung startet,
    /// sowie den Vorbereitungshinweis für die chronologisch vorhergehende Schicht
    /// (kann am Vortag liegen). Events ohne Uhrzeit oder außerhalb der Schichten liefern keine Hinweise.
    /// </summary>
    public static IReadOnlyList<ShiftHint> Build(
        ShiftPlanEngine engine,
        SpecialEvent eventItem,
        ShiftAssignment shift1,
        ShiftAssignment shift2)
    {
        if (eventItem.StartTime is not { } start)
            return Array.Empty<ShiftHint>();

        var date = eventItem.Date;
        var eventTime = new DateTimeOffset(date.Year, date.Month, date.Day, start.Hours, start.Minutes, 0, TimeSpan.Zero);
        var matches1 = engine.HasOverlappingShift(eventTime, engine.Resolve(date, ShiftType.Shift1, shift1));
        var matches2 = engine.HasOverlappingShift(eventTime, engine.Resolve(date, ShiftType.Shift2, shift2, shift1));

        var hints = new List<ShiftHint>();
        if (matches1)
            hints.Add(new ShiftHint(date, ShiftType.Shift1, ShiftHintKind.Event, eventItem));
        if (matches2)
            hints.Add(new ShiftHint(date, ShiftType.Shift2, ShiftHintKind.Event, eventItem));
        if (matches1 && matches2)
        {
            hints.Add(new ShiftHint(date, ShiftType.Shift1, ShiftHintKind.Handover, eventItem));
            hints.Add(new ShiftHint(date, ShiftType.Shift2, ShiftHintKind.Handover, eventItem));
        }

        if (matches1)
            hints.Add(new ShiftHint(date.AddDays(-1), ShiftType.Shift2, ShiftHintKind.Preparation, eventItem));
        else if (matches2)
            hints.Add(new ShiftHint(date, ShiftType.Shift1, ShiftHintKind.Preparation, eventItem));

        return hints;
    }

    /// <summary>
    /// Events ab <paramref name="today"/>, die keine Uhrzeit haben oder außerhalb der regulären Schichten liegen.
    /// </summary>
    public static IReadOnlyList<SpecialEvent> FindEventsNeedingAttention(
        ShiftPlanEngine engine,
        IEnumerable<SpecialEvent> events,
        Func<DateOnly, ShiftType, ShiftAssignment> getShift,
        DateOnly today)
        => events
            .Where(e => e.Date >= today)
            .Where(e => e.StartTime is null ||
                        IsOutsideRegularShifts(
                            engine, e, getShift(e.Date, ShiftType.Shift1), getShift(e.Date, ShiftType.Shift2)))
            .OrderBy(e => e.Date)
            .ThenBy(e => e.StartTime)
            .ToList();

    /// <summary>
    /// Liefert true, wenn die Uhrzeit des Events in keine reguläre Schicht fällt.
    /// </summary>
    public static bool IsOutsideRegularShifts(
        ShiftPlanEngine engine,
        SpecialEvent eventItem,
        ShiftAssignment shift1,
        ShiftAssignment shift2)
    {
        if (eventItem.StartTime is not { } start)
            return false;
        var date = eventItem.Date;
        var eventTime = new DateTimeOffset(date.Year, date.Month, date.Day, start.Hours, start.Minutes, 0, TimeSpan.Zero);
        return !engine.HasOverlappingShift(eventTime, engine.Resolve(date, ShiftType.Shift1, shift1)) &&
               !engine.HasOverlappingShift(eventTime, engine.Resolve(date, ShiftType.Shift2, shift2, shift1));
    }
}
