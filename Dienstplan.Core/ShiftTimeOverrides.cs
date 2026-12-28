namespace Dienstplan.Core;

/// <summary>Automatische und manuelle Zeiten der Grenzen, die eine Zuordnung (Schicht 1, 2 oder Beide) betreffen.</summary>
public sealed record ShiftTimeSpan(
    TimeSpan AutoStart,
    TimeSpan AutoEnd,
    TimeSpan? ManualStart,
    TimeSpan? ManualEnd,
    bool StartIsDerived = false)
{
    public TimeSpan Start => ManualStart ?? AutoStart;
    public TimeSpan End => ManualEnd ?? AutoEnd;
    public bool HasOverride => ManualStart is not null || ManualEnd is not null;
}

/// <summary>
/// Manuelle Zeiten pro Tag und Schicht-Slot. "Beide" nutzt den Beginn von Schicht 1 und das Ende von Schicht 2,
/// entspricht also der Gesamtspanne aus <see cref="ShiftPlanEngine.CombineBoth"/>.
/// </summary>
public static class ShiftTimeOverrides
{
    public static ShiftType StartSlot(ShiftType shift) => shift == ShiftType.Shift2 ? ShiftType.Shift2 : ShiftType.Shift1;

    public static ShiftType EndSlot(ShiftType shift) => shift == ShiftType.Shift1 ? ShiftType.Shift1 : ShiftType.Shift2;

    public static ShiftTimeSpan Describe(
        ShiftPlanEngine engine,
        DateOnly date,
        ShiftType shift,
        Func<DateOnly, ShiftType, ShiftAssignment> getShift)
    {
        var shift1 = getShift(date, ShiftType.Shift1);
        var auto1 = engine.Resolve(date, ShiftType.Shift1, new ShiftAssignment { Date = date, Shift = ShiftType.Shift1 });
        var auto2 = engine.Resolve(date, ShiftType.Shift2, new ShiftAssignment { Date = date, Shift = ShiftType.Shift2 }, shift1);
        var startSlot = getShift(date, StartSlot(shift));
        var endSlot = getShift(date, EndSlot(shift));
        // Beginn von Schicht 2 folgt dem Ende von Schicht 1 (30 Min. davor), solange er nicht manuell gesetzt ist.
        var standard2 = engine.Resolve(date, ShiftType.Shift2, new ShiftAssignment { Date = date, Shift = ShiftType.Shift2 },
            new ShiftAssignment { Date = date, Shift = ShiftType.Shift1 });
        var startIsDerived = StartSlot(shift) == ShiftType.Shift2 && !startSlot.StartIsManual && auto2.Start != standard2.Start;
        return new ShiftTimeSpan(
            StartSlot(shift) == ShiftType.Shift1 ? auto1.Start : auto2.Start,
            EndSlot(shift) == ShiftType.Shift1 ? auto1.End : auto2.End,
            startSlot.StartIsManual ? startSlot.ManualStart : null,
            endSlot.EndIsManual ? endSlot.ManualEnd : null,
            startIsDerived);
    }

    /// <summary>Setzt die Zeiten; null oder eine Zeit gleich der automatischen entfernt die Anpassung.</summary>
    public static void Apply(
        ShiftType shift,
        DateOnly date,
        ShiftTimeSpan current,
        TimeSpan? start,
        TimeSpan? end,
        Func<DateOnly, ShiftType, ShiftAssignment> getOrCreateShift)
    {
        SetTimes(getOrCreateShift(date, StartSlot(shift)), start == current.AutoStart ? null : start, null, keepEnd: true);
        SetTimes(getOrCreateShift(date, EndSlot(shift)), null, end == current.AutoEnd ? null : end, keepStart: true);
    }

    public static void SetTimes(
        ShiftAssignment assignment,
        TimeSpan? start,
        TimeSpan? end,
        bool keepStart = false,
        bool keepEnd = false)
    {
        if (!keepStart)
        {
            assignment.ManualStart = start;
            assignment.StartIsManual = start is not null;
        }

        if (!keepEnd)
        {
            assignment.ManualEnd = end;
            assignment.EndIsManual = end is not null;
        }
    }

    /// <summary>
    /// Matrix-Kurzform: nur Beginn "ab 14:00", nur Ende "bis 19:30", beide "14:00–19:30"; ohne Anpassung leer.
    /// Ein automatisch abgeleiteter Beginn (Schicht 2) wird mit "(auto)" gekennzeichnet.
    /// </summary>
    public static string FormatLabel(ShiftTimeSpan span)
    {
        var start = span.ManualStart is { } manual ? $"{manual:h\\:mm}"
            : span.StartIsDerived ? $"{span.AutoStart:h\\:mm} (auto)"
            : null;
        return (start, span.ManualEnd) switch
        {
            ({ } s, { } end) => $"{s}–{end:h\\:mm}",
            ({ } s, null) => $"ab {s}",
            (null, { } end) => $"bis {end:h\\:mm}",
            _ => ""
        };
    }

    /// <summary>
    /// Liest "HH:mm-HH:mm" (auch "+" vor dem Ende, einzelne Seite leer erlaubt); leerer Text setzt auf automatisch zurück.
    /// Zeiten gleich der automatischen Zeit gelten nicht als Anpassung.
    /// </summary>
    public static bool TryParseRange(string? text, ShiftTimeSpan span, out TimeSpan? start, out TimeSpan? end)
    {
        start = null;
        end = null;
        var cleaned = (text ?? "").Replace("+", "").Replace("–", "-").Replace(" ", "");
        if (cleaned.Length == 0)
            return true;

        var parts = cleaned.Split('-');
        if (parts.Length != 2 ||
            !TryParseTime(parts[0], out var parsedStart) ||
            !TryParseTime(parts[1], out var parsedEnd))
            return false;

        start = parsedStart == span.AutoStart ? null : parsedStart;
        end = parsedEnd == span.AutoEnd ? null : parsedEnd;
        return true;
    }

    private static bool TryParseTime(string text, out TimeSpan? time)
    {
        time = null;
        if (text.Length == 0)
            return true;
        if (!TimeSpan.TryParseExact(text, new[] { "h\\:mm", "hh\\:mm" }, null, out var parsed) ||
            parsed >= TimeSpan.FromDays(1))
            return false;
        time = parsed;
        return true;
    }
}
