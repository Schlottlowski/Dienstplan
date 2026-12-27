namespace Dienstplan.Core;

public enum CellHintKind
{
    Warning,
    ImportNote,
    Event,
    Handover,
    Preparation,
    ManualTime
}

/// <summary>Ein Zustand einer Tageszeile; <see cref="Shift"/> ist null bei tagesbezogenen Hinweisen.</summary>
public sealed record CellHint(CellHintKind Kind, ShiftType? Shift, string Text)
{
    public RuleSeverity Severity => Kind == CellHintKind.Warning ? RuleSeverity.Warning : RuleSeverity.Info;

    public string Symbol => Kind switch
    {
        CellHintKind.Warning => "⚠",
        CellHintKind.ImportNote => "ⓘ",
        CellHintKind.Event => "●",
        CellHintKind.Handover => "⇄",
        CellHintKind.Preparation => "◷",
        _ => "✎"
    };
}

public static class ShiftCellHints
{
    private static readonly Dictionary<string, string> FieldLabels = new()
    {
        ["StartTime"] = "Uhrzeit",
        ["Kind"] = "Art",
        ["Cinema"] = "Kino",
        ["Film35"] = "Film/35 mm",
        ["Price"] = "Preis",
        ["Visitors"] = "Besucher",
        ["Contact"] = "Kontakt",
        ["Remarks"] = "Bemerkung"
    };

    public static IReadOnlyList<CellHint> Build(
        ShiftPlanEngine engine,
        DateOnly date,
        Func<DateOnly, IReadOnlyList<SpecialEvent>> eventsOn,
        Func<DateOnly, ShiftType, ShiftAssignment> getShift)
    {
        var hints = new List<CellHint>();
        foreach (var source in new[] { date, date.AddDays(1) })
        {
            foreach (var eventItem in eventsOn(source))
            {
                var shift1 = getShift(source, ShiftType.Shift1);
                var shift2 = getShift(source, ShiftType.Shift2);
                var shiftHints = EventShiftHints.Build(engine, eventItem, shift1, shift2)
                    .Where(h => h.Date == date)
                    .ToList();

                if (source == date)
                {
                    if (eventItem.StartTime is null)
                        hints.Add(new CellHint(CellHintKind.Warning, null, $"Uhrzeit fehlt ({eventItem.Kind})"));
                    else if (EventShiftHints.IsOutsideRegularShifts(engine, eventItem, shift1, shift2))
                        hints.Add(new CellHint(CellHintKind.Warning, null,
                            $"{eventItem.StartTime:h\\:mm} außerhalb der Schichten ({eventItem.Kind})"));

                    var note = ImportNote(eventItem);
                    if (note is not null)
                    {
                        var shifts = shiftHints.Where(h => h.Kind == ShiftHintKind.Event).Select(h => h.Shift).ToList();
                        if (shifts.Count == 0)
                            hints.Add(new CellHint(CellHintKind.ImportNote, null, note));
                        foreach (var shift in shifts)
                            hints.Add(new CellHint(CellHintKind.ImportNote, shift, note));
                    }
                }

                foreach (var hint in shiftHints)
                    hints.Add(new CellHint(ToCellKind(hint.Kind), hint.Shift, hint.Text));
            }
        }

        foreach (var shift in new[] { ShiftType.Shift1, ShiftType.Shift2 })
        {
            if (getShift(date, shift) is { StartIsManual: true } or { EndIsManual: true })
                hints.Add(new CellHint(CellHintKind.ManualTime, shift, "Zeit manuell"));
        }
        return hints;
    }

    /// <summary>Hinweis, wenn ein importiertes Event manuell korrigierte Felder enthält; sonst null.</summary>
    public static string? ImportNote(SpecialEvent eventItem)
    {
        if (eventItem.SourceKey.StartsWith("manual-", StringComparison.OrdinalIgnoreCase))
            return null;
        var fields = SpecialEventImporter.ParseManualFields(eventItem);
        if (eventItem.StartTimeIsManual)
            fields.Add("StartTime");
        if (fields.Count == 0)
            return null;

        var labels = FieldLabels
            .Where(pair => fields.Contains(pair.Key))
            .Select(pair => pair.Value);
        var text = $"Korrektur: {string.Join(", ", labels)} manuell";
        return eventItem.StartTimeIsManual && eventItem.ImportedStartTime is { } imported
            ? $"{text} (Import: {imported:h\\:mm})"
            : text;
    }

    public static string Format(IEnumerable<CellHint> hints)
        => string.Join("  |  ", hints
            .OrderBy(h => h.Shift is null ? 0 : 1)
            .ThenBy(h => h.Shift)
            .ThenBy(h => h.Kind)
            .Select(h => $"{(h.Shift is { } s ? $"S{(s == ShiftType.Shift1 ? 1 : 2)} " : "")}{h.Symbol} {h.Text}"));

    private static CellHintKind ToCellKind(ShiftHintKind kind) => kind switch
    {
        ShiftHintKind.Handover => CellHintKind.Handover,
        ShiftHintKind.Preparation => CellHintKind.Preparation,
        _ => CellHintKind.Event
    };
}
