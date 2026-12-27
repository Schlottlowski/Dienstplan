namespace Dienstplan.Core;

public static class DuplicateShiftWarnings
{
    // Warnt, wenn eine Schicht am Tag von mehreren Mitarbeitenden belegt ist. "Beide" deckt Schicht 1
    // und 2 ab; derselbe Mitarbeiter löst damit keine Warnung aus. Urlaub, Krank und Blocker zählen nicht.
    public static IReadOnlyList<RuleWarning> Find(
        DateOnly date,
        IEnumerable<EmployeeDayAssignment> assignments,
        Func<string, string> employeeName)
    {
        var work = assignments
            .Where(item => item.Date == date &&
                           item.Kind == AssignmentKind.Work &&
                           !string.IsNullOrWhiteSpace(item.EmployeeId))
            .ToArray();

        var result = new List<RuleWarning>();
        foreach (var slot in new[] { ShiftType.Shift1, ShiftType.Shift2 })
        {
            var ids = work
                .Where(item => item.Shift.Covers(slot))
                .Select(item => item.EmployeeId!)
                .Distinct()
                .ToArray();
            if (ids.Length < 2)
                continue;

            var names = string.Join(", ", ids.Select(employeeName).OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase));
            var label = slot == ShiftType.Shift1 ? "Schicht 1" : "Schicht 2";
            result.Add(new RuleWarning(date, slot, $"{label} doppelt vergeben: {names}"));
        }

        return result;
    }
}
