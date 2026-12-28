using Dienstplan.Core;

namespace Dienstplan.Core.Tests;

public sealed class MonthCopyPlannerTests
{
    private static EmployeeDayAssignment Work(string date, string employee, ShiftType shift)
        => new(DateOnly.Parse(date), employee, shift, AssignmentKind.Work);

    private static readonly IReadOnlySet<string> Active = new HashSet<string> { "A", "B" };

    [Fact]
    public void FindDefaultSource_SkipsEmptyMonthsAndIgnoresLaterOnes()
    {
        var months = new[] { new DateOnly(2026, 1, 1), new DateOnly(2026, 3, 1), new DateOnly(2026, 6, 1) };

        Assert.Equal(new DateOnly(2026, 3, 1), MonthCopyPlanner.FindDefaultSource(new DateOnly(2026, 5, 1), months));
        Assert.Null(MonthCopyPlanner.FindDefaultSource(new DateOnly(2026, 1, 1), months));
    }

    [Fact]
    public void PlanCopy_AlignsWeekdaysAndKeepsWeeklyRotation()
    {
        // Mai 2026: 1.5. = Freitag. Juni 2026: 1.6. = Montag.
        var source = new[]
        {
            Work("2026-05-01", "A", ShiftType.Shift1), // Fr, Woche 0
            Work("2026-05-04", "A", ShiftType.Shift2), // Mo, Woche 1
        };

        var plan = MonthCopyPlanner.PlanCopy(source, new DateOnly(2026, 5, 1), new DateOnly(2026, 6, 1), [], Active);

        // Ziel-Woche 0 (Mo 1.6.) <- Quell-Woche 0 hat nur Fr; Mo 1.6. liegt vor dem Quellmonat → +14 Tage = Mo 18.5. (leer)
        // Fr 5.6. (Woche 0) <- Fr 1.5.
        Assert.Contains(plan, a => a.Date == new DateOnly(2026, 6, 5) && a.Shift == ShiftType.Shift1);
        // Mo 8.6. (Woche 1) <- Mo 4.5.
        Assert.Contains(plan, a => a.Date == new DateOnly(2026, 6, 8) && a.Shift == ShiftType.Shift2);
    }

    [Fact]
    public void PlanCopy_CopiesOnlyActiveWorkAndKeepsExistingEntries()
    {
        var source = new[]
        {
            Work("2026-05-04", "A", ShiftType.Shift1),
            Work("2026-05-04", "X", ShiftType.Shift2),
            new EmployeeDayAssignment(new DateOnly(2026, 5, 4), "B", null, AssignmentKind.Vacation)
        };
        var existing = new[] { new EmployeeDayAssignment(new DateOnly(2026, 6, 8), "A", null, AssignmentKind.Sick) };

        var plan = MonthCopyPlanner.PlanCopy(source, new DateOnly(2026, 5, 1), new DateOnly(2026, 6, 1), existing, Active);

        Assert.DoesNotContain(plan, a => a.EmployeeId == "X" || a.EmployeeId == "B");
        Assert.DoesNotContain(plan, a => a.Date == new DateOnly(2026, 6, 8) && a.EmployeeId == "A");
    }
}

