namespace Dienstplan.Core;

public static class MonthCopyPlanner
{
    // Vorauswahl: der direkt vorhergehende Monat mit Einträgen; leere Monate werden übersprungen.
    public static DateOnly? FindDefaultSource(DateOnly targetMonth, IEnumerable<DateOnly> monthsWithEntries)
    {
        var target = FirstOfMonth(targetMonth);
        return monthsWithEntries
            .Select(FirstOfMonth)
            .Where(month => month < target)
            .Cast<DateOnly?>()
            .Max();
    }

    // Wochentag-ausgerichtet: Die Woche (Mo–So) mit dem Ersten des Zielmonats entspricht der Woche mit
    // dem Ersten des Quellmonats, danach Woche für Woche. Liegt das Quelldatum außerhalb des Quellmonats,
    // wird in 14-Tage-Schritten verschoben, damit der wöchentliche Wechsel erhalten bleibt.
    // Kopiert werden nur Arbeitsschichten aktiver Mitarbeitender; vorhandene Einträge im Zielmonat bleiben bestehen.
    public static IReadOnlyList<EmployeeDayAssignment> PlanCopy(
        IEnumerable<EmployeeDayAssignment> sourceAssignments,
        DateOnly sourceMonth,
        DateOnly targetMonth,
        IEnumerable<EmployeeDayAssignment> existingTarget,
        IReadOnlySet<string> activeEmployeeIds)
    {
        var source = FirstOfMonth(sourceMonth);
        var target = FirstOfMonth(targetMonth);
        var sourceEnd = source.AddMonths(1).AddDays(-1);
        var bySourceDate = sourceAssignments
            .Where(a => a.Kind == AssignmentKind.Work && a.Shift is not null && a.EmployeeId is not null &&
                        activeEmployeeIds.Contains(a.EmployeeId) && a.Date >= source && a.Date <= sourceEnd)
            .ToLookup(a => a.Date);
        var existing = existingTarget.ToArray();
        var sourceWeekStart = WeekStart(source);
        var targetWeekStart = WeekStart(target);
        var result = new List<EmployeeDayAssignment>();

        for (var date = target; date < target.AddMonths(1); date = date.AddDays(1))
        {
            var sourceDate = sourceWeekStart.AddDays(date.DayNumber - targetWeekStart.DayNumber);
            while (sourceDate > sourceEnd)
                sourceDate = sourceDate.AddDays(-14);
            while (sourceDate < source)
                sourceDate = sourceDate.AddDays(14);
            if (sourceDate > sourceEnd)
                continue;

            var sameDay = existing.Where(a => a.Date == date).ToArray();
            foreach (var item in bySourceDate[sourceDate])
            {
                if (sameDay.Any(a => a.EmployeeId == item.EmployeeId ||
                                     (a.Kind == AssignmentKind.Work && a.Shift.Overlaps(item.Shift))))
                    continue;
                result.Add(new EmployeeDayAssignment(date, item.EmployeeId, item.Shift, AssignmentKind.Work));
            }
        }

        return result;
    }

    private static DateOnly FirstOfMonth(DateOnly date) => new(date.Year, date.Month, 1);

    private static DateOnly WeekStart(DateOnly date)
        => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));
}
