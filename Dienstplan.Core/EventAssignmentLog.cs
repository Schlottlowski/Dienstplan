namespace Dienstplan.Core;

public static class EventAssignmentLog
{
    /// <summary>Protokolliert, welchen Schichten die Events automatisch zugeordnet wurden.</summary>
    public static void Write(AppDatabase database, IEnumerable<SpecialEvent> events)
    {
        var engine = new ShiftPlanEngine(database.LoadSettings(), database.LoadSchoolCinemaPeriods());
        foreach (var item in events.Where(e => e.StartTime is not null))
        {
            var shifts = database.LoadShifts(item.Date.AddDays(-1), item.Date)
                .ToDictionary(s => (s.Date, s.Shift));
            ShiftAssignment GetShift(DateOnly date, ShiftType shift)
                => shifts.TryGetValue((date, shift), out var found)
                    ? found
                    : new ShiftAssignment { Date = date, Shift = shift };

            var hints = EventShiftHints.Build(
                engine, item, GetShift(item.Date, ShiftType.Shift1), GetShift(item.Date, ShiftType.Shift2));
            if (hints.Count == 0)
            {
                database.SaveChangeLog($"{item.Date:dd.MM.yyyy} {item.Kind} {item.Cinema}", "",
                    $"Keine Schicht zugeordnet ({item.StartTime:hh\\:mm})", "automatisch", "Regel/Einstellung");
                continue;
            }

            foreach (var hint in hints)
                database.SaveChangeLog(
                    $"{hint.Date:dd.MM.yyyy} {(hint.Shift == ShiftType.Shift1 ? "Schicht 1" : "Schicht 2")}",
                    "", hint.Text, "automatisch", "Regel/Einstellung");
        }
    }
}
