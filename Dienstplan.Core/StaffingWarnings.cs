namespace Dienstplan.Core;

public static class StaffingWarnings
{
    public static IReadOnlyList<RuleWarning> Find(
        DateOnly date,
        DateOnly today,
        string? employee1,
        AssignmentKind kind1,
        string? employee2,
        AssignmentKind kind2)
    {
        var staffed1 = !string.IsNullOrWhiteSpace(employee1) && kind1 == AssignmentKind.Work;
        var staffed2 = !string.IsNullOrWhiteSpace(employee2) && kind2 == AssignmentKind.Work;
        var result = new List<RuleWarning>();

        if (string.IsNullOrWhiteSpace(employee1) && string.IsNullOrWhiteSpace(employee2))
        {
            if (date >= today)
                result.Add(new RuleWarning(date, null, "Keine Mitarbeiterzuordnung"));
            return result;
        }

        if (!staffed1)
            result.Add(new RuleWarning(date, ShiftType.Shift1, "Unvollständige Besetzung: Schicht 1"));
        if (!staffed2)
            result.Add(new RuleWarning(date, ShiftType.Shift2, "Unvollständige Besetzung: Schicht 2"));
        return result;
    }
}
