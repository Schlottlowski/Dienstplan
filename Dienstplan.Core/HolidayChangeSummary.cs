namespace Dienstplan.Core;

public sealed record HolidayChangeSummary(
    IReadOnlyList<Holiday> Added,
    IReadOnlyList<Holiday> Removed,
    IReadOnlyList<Holiday> ManualKept,
    int Unchanged)
{
    public bool HasChanges => Added.Count > 0 || Removed.Count > 0;

    public static HolidayChangeSummary Build(
        IReadOnlyList<Holiday> existing,
        IReadOnlyList<Holiday> imported,
        IReadOnlyList<Holiday> manualConflicts)
    {
        var current = existing.Where(h => !h.Manual).ToArray();
        var added = imported.Where(i => !current.Contains(i with { Manual = false })).ToArray();
        var removed = current.Where(c => !imported.Any(i => i with { Manual = false } == c)).ToArray();
        var unchanged = current.Length - removed.Length;
        return new HolidayChangeSummary(added, removed, manualConflicts, unchanged);
    }
}

public static class SettingsChangeLog
{
    public static IReadOnlyList<(string Field, string Old, string New)> Diff(
        DienstplanSettings before,
        DienstplanSettings after)
    {
        var result = new List<(string, string, string)>();
        void Add(string field, string oldValue, string newValue)
        {
            if (oldValue != newValue)
                result.Add((field, oldValue, newValue));
        }
        static string T(TimeSpan time) => time.ToString(@"hh\:mm");

        Add("Beginn Schicht 1", T(before.Shift1Start), T(after.Shift1Start));
        Add("Ende Schicht 1", T(before.Shift1End), T(after.Shift1End));
        Add("Beginn Schicht 2", T(before.Shift2Start), T(after.Shift2Start));
        Add("Ende Schicht 2", T(before.Shift2End), T(after.Shift2End));
        Add("Ende Schicht 2 Fr/Sa", T(before.FridaySaturdayShift2End), T(after.FridaySaturdayShift2End));
        Add("Beginn Schicht 1 Schulkinowoche", T(before.SchoolCinemaShift1Start), T(after.SchoolCinemaShift1Start));
        Add("Gutschrift Urlaub (Stunden)", before.VacationHours.ToString("0.##"), after.VacationHours.ToString("0.##"));
        Add("Gutschrift Krank (Stunden)", before.SickHours.ToString("0.##"), after.SickHours.ToString("0.##"));
        Add("Warngrenze (Minuten)", before.WarningThresholdMinutes.ToString(), after.WarningThresholdMinutes.ToString());
        return result;
    }
}
