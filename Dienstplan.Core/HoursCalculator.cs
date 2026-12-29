namespace Dienstplan.Core;

public sealed record DailyHours(
    DateOnly Date,
    decimal WorkedHours,
    decimal VacationHours,
    decimal SickHours,
    decimal BonusHours = 0m)
{
    public decimal TotalHours => WorkedHours + VacationHours + SickHours + BonusHours;
}

public sealed record PeriodHours(
    decimal WorkedHours,
    decimal VacationHours,
    decimal SickHours,
    decimal BonusHours = 0m)
{
    public decimal TotalHours => WorkedHours + VacationHours + SickHours + BonusHours;
}

public sealed class HoursCalculator
{
    private readonly DienstplanSettings _settings;

    public HoursCalculator(DienstplanSettings settings)
    {
        _settings = settings;
    }

    public DailyHours CalculateDay(
        DateOnly date,
        IEnumerable<ShiftAssignment> assignments,
        IEnumerable<ResolvedShift> resolvedShifts,
        IEnumerable<Employee>? employees = null,
        bool isHolidayBonusDay = false)
    {
        var resolvedByShift = resolvedShifts.ToDictionary(s => s.Shift);
        decimal worked = 0m;
        decimal vacation = 0m;
        decimal sick = 0m;

        foreach (var assignment in assignments.Where(a => a.Date == date))
        {
            switch (assignment.Kind)
            {
                case AssignmentKind.Vacation:
                    vacation += _settings.VacationHours;
                    break;
                case AssignmentKind.Sick:
                    sick += _settings.SickHours;
                    break;
                case AssignmentKind.Work:
                    var found = assignment.Shift == ShiftType.Both
                        ? resolvedByShift.TryGetValue(ShiftType.Shift1, out var first) &&
                          resolvedByShift.TryGetValue(ShiftType.Shift2, out var second)
                            ? ShiftPlanEngine.CombineBoth(first!, second!)
                            : null
                        : resolvedByShift.GetValueOrDefault(assignment.Shift);
                    if (found is { } resolved)
                    {
                        var engine = new ShiftPlanEngine(_settings);
                        worked += engine.CalculateWorkedHours(resolved);
                    }
                    break;
            }
        }

        // Zuschlag einmal je Mitarbeiter und Tag, unabhängig von der Schichtanzahl.
        decimal bonus = 0m;
        if (employees is not null && isHolidayBonusDay)
        {
            var workers = assignments
                .Where(a => a.Date == date && a.Kind == AssignmentKind.Work && a.EmployeeId is not null)
                .Select(a => a.EmployeeId!)
                .ToHashSet(StringComparer.Ordinal);
            bonus = employees
                .Where(e => workers.Contains(e.Id))
                .Sum(e => HolidayBonusPolicy.BonusFor(e, isBonusDay: true));
        }

        return new DailyHours(date, worked, vacation, sick, bonus);
    }

    public PeriodHours CalculatePeriod(
        IEnumerable<DailyHours> dailyHours)
    {
        var values = dailyHours.ToArray();
        return new PeriodHours(
            values.Sum(v => v.WorkedHours),
            values.Sum(v => v.VacationHours),
            values.Sum(v => v.SickHours),
            values.Sum(v => v.BonusHours));
    }
}
