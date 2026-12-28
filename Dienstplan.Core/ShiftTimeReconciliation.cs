namespace Dienstplan.Core;

public enum TimeReconcileDecision
{
    ApplyAutomatically,
    KeepManual,
    Cancel
}

public enum ShiftBoundary
{
    Start,
    End
}

public sealed record ShiftTimeChange(
    DateOnly Date,
    ShiftType Shift,
    ShiftBoundary Boundary,
    TimeSpan OldTime,
    TimeSpan NewTime)
{
    public string Describe()
    {
        var shift = Shift == ShiftType.Shift1 ? "Schicht 1" : "Schicht 2";
        var boundary = Boundary == ShiftBoundary.Start ? "Beginn" : "Ende";
        return $"{Date:dd.MM.yyyy} {shift} {boundary}: {OldTime:hh\\:mm} → {NewTime:hh\\:mm}";
    }
}

public static class ShiftTimeReconciliation
{
    public static IReadOnlyList<ShiftTimeChange> FindChanges(
        ShiftPlanEngine oldEngine,
        Func<DateOnly, ShiftType, ShiftAssignment> getOld,
        ShiftPlanEngine newEngine,
        Func<DateOnly, ShiftType, ShiftAssignment> getNew,
        DateOnly from,
        DateOnly to)
    {
        var changes = new List<ShiftTimeChange>();
        for (var date = from; date <= to; date = date.AddDays(1))
        {
            var oldShift1 = getOld(date, ShiftType.Shift1);
            var newShift1 = getNew(date, ShiftType.Shift1);
            var oldResolved = new[]
            {
                oldEngine.Resolve(date, ShiftType.Shift1, oldShift1),
                oldEngine.Resolve(date, ShiftType.Shift2, getOld(date, ShiftType.Shift2), oldShift1)
            };
            var newResolved = new[]
            {
                newEngine.Resolve(date, ShiftType.Shift1, newShift1),
                newEngine.Resolve(date, ShiftType.Shift2, getNew(date, ShiftType.Shift2), newShift1)
            };

            for (var index = 0; index < 2; index++)
            {
                var shift = (ShiftType)index;
                if (oldResolved[index].Start != newResolved[index].Start)
                    changes.Add(new ShiftTimeChange(date, shift, ShiftBoundary.Start,
                        oldResolved[index].Start, newResolved[index].Start));
                if (oldResolved[index].End != newResolved[index].End)
                    changes.Add(new ShiftTimeChange(date, shift, ShiftBoundary.End,
                        oldResolved[index].End, newResolved[index].End));
            }
        }
        return changes;
    }

    // Fixiert die alten Zeiten aller Grenzen, die noch automatisch berechnet würden.
    public static IReadOnlyList<ShiftAssignment> KeepOldTimes(
        IEnumerable<ShiftTimeChange> changes,
        Func<DateOnly, ShiftType, ShiftAssignment> getNew)
    {
        var touched = new Dictionary<(DateOnly, ShiftType), ShiftAssignment>();
        foreach (var change in changes)
        {
            var key = (change.Date, change.Shift);
            if (!touched.TryGetValue(key, out var assignment))
            {
                assignment = getNew(change.Date, change.Shift);
                touched[key] = assignment;
            }

            if (change.Boundary == ShiftBoundary.Start && !assignment.StartIsManual)
            {
                assignment.ManualStart = change.OldTime;
                assignment.StartIsManual = true;
            }
            else if (change.Boundary == ShiftBoundary.End && !assignment.EndIsManual)
            {
                assignment.ManualEnd = change.OldTime;
                assignment.EndIsManual = true;
            }
        }
        return touched.Values.ToArray();
    }
}
