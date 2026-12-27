using Dienstplan.Core;

namespace Dienstplan.Core.Tests;

public class EmployeeDayAssignmentEditorTests
{
    [Fact]
    public void WeekdayComplementCandidatesAreActiveFullTimeEmployeesOtherThanSelectedEmployee()
    {
        var employees = new[]
        {
            new Employee("MA001", "Ausgewählt", true, "Vollzeit", 1),
            new Employee("MA002", "Vollzeit 2", true, "Vollzeit", 2),
            new Employee("MA003", "Aushilfe", true, "Aushilfe", 3),
            new Employee("MA004", "Inaktiv", false, "Vollzeit", 4),
            new Employee("MA005", "Alte Rolle", true, "Mitarbeiter", 5)
        };

        var candidates = EmployeeDayAssignmentEditor.GetWeekdayComplementCandidates(
            employees,
            "MA001");

        Assert.Equal(new[] { "MA002", "MA005" }, candidates.Select(employee => employee.Id));
    }

    private static readonly Employee[] Team =
    {
        new("MA001", "Nicolai", true, "Vollzeit", 1),
        new("MA002", "Lotterschmid", true, "Vollzeit", 2),
        new("MA003", "Drei", true, "Vollzeit", 3),
        new("MA004", "Aushilfe", true, "Aushilfe", 4)
    };

    [Fact]
    public void CounterShiftCandidatesAreFreeFullTimeEmployeesOnWeekday()
    {
        var date = new DateOnly(2026, 12, 7);
        var source = new EmployeeDayAssignment(date, "MA001", ShiftType.Shift1, AssignmentKind.Work);

        var candidates = EmployeeDayAssignmentEditor.GetCounterShiftCandidates(new[] { source }, Team, source);

        Assert.Equal(new[] { "MA002", "MA003" }, candidates.Select(e => e.Id));
        var created = EmployeeDayAssignmentEditor.CreateCounterShift(source, candidates[0]);
        Assert.Equal(new EmployeeDayAssignment(date, "MA002", ShiftType.Shift2, AssignmentKind.Work), created);
    }

    [Fact]
    public void CounterShiftCandidatesIncludeAllActiveEmployeesOnWeekend()
    {
        var date = new DateOnly(2026, 12, 12);
        var source = new EmployeeDayAssignment(date, "MA001", ShiftType.Shift1, AssignmentKind.Work);
        var team = Team.Append(new Employee("MA005", "Inaktiv", false, "Vollzeit", 5)).ToArray();

        var candidates = EmployeeDayAssignmentEditor.GetCounterShiftCandidates(new[] { source }, team, source);

        Assert.Equal(new[] { "MA002", "MA003", "MA004" }, candidates.Select(e => e.Id));
    }

    [Fact]
    public void CounterShiftCandidatesExcludeBlockedEmployees()
    {
        var date = new DateOnly(2026, 12, 12);
        var source = new EmployeeDayAssignment(date, "MA001", ShiftType.Shift1, AssignmentKind.Work);
        var day = new[] { source, new EmployeeDayAssignment(date, "MA004", ShiftType.Shift1, AssignmentKind.Blocked) };

        var candidates = EmployeeDayAssignmentEditor.GetCounterShiftCandidates(day, Team, source);

        Assert.DoesNotContain(candidates, e => e.Id == "MA004");
        Assert.Empty(EmployeeDayAssignmentEditor.GetCounterShiftCandidates(day, Team, day[1]));
    }

    [Fact]
    public void CounterShiftCandidatesIncludeSourceEmployeeOnWeekendWhenAllowed()
    {
        var date = new DateOnly(2026, 12, 12);
        var source = new EmployeeDayAssignment(date, "MA002", ShiftType.Shift1, AssignmentKind.Work);

        var candidates = EmployeeDayAssignmentEditor.GetCounterShiftCandidates(
            new[] { source }, Team, source, allowSourceEmployee: true);

        Assert.Equal(new[] { "MA001", "MA002", "MA003", "MA004" }, candidates.Select(e => e.Id));
        Assert.DoesNotContain("MA002",
            EmployeeDayAssignmentEditor.GetCounterShiftCandidates(new[] { source }, Team, source).Select(e => e.Id));
        var both = EmployeeDayAssignmentEditor.CreateCounterShift(source, candidates[1]);
        Assert.Equal(new EmployeeDayAssignment(date, "MA002", ShiftType.Both, AssignmentKind.Work), both);
    }

    [Fact]
    public void CounterShiftCandidatesExcludeSourceEmployeeOnWeekdayEvenWhenAllowed()
    {
        var source = new EmployeeDayAssignment(new DateOnly(2026, 12, 7), "MA001", ShiftType.Shift1, AssignmentKind.Work);

        var candidates = EmployeeDayAssignmentEditor.GetCounterShiftCandidates(
            new[] { source }, Team, source, allowSourceEmployee: true);

        Assert.Equal(new[] { "MA002", "MA003" }, candidates.Select(e => e.Id));
    }

    [Fact]
    public void FirstWeekdayShiftOfMonthIsDetected()
    {
        var first = new EmployeeDayAssignment(new DateOnly(2026, 12, 3), "MA001", ShiftType.Shift1, AssignmentKind.Work);
        var weekend = new EmployeeDayAssignment(new DateOnly(2026, 12, 5), "MA001", ShiftType.Shift1, AssignmentKind.Work);
        var otherMonth = new EmployeeDayAssignment(new DateOnly(2026, 11, 30), "MA002", ShiftType.Shift1, AssignmentKind.Work);
        var second = new EmployeeDayAssignment(new DateOnly(2026, 12, 4), "MA002", ShiftType.Shift1, AssignmentKind.Work);

        Assert.True(EmployeeDayAssignmentEditor.IsFirstWeekdayShiftOfMonth(new[] { first, weekend, otherMonth }, first));
        Assert.False(EmployeeDayAssignmentEditor.IsFirstWeekdayShiftOfMonth(new[] { first, second }, second));
        Assert.False(EmployeeDayAssignmentEditor.IsFirstWeekdayShiftOfMonth(new[] { weekend }, weekend));
    }

    [Fact]
    public void MonthPresetAlternatesWeeklyAndKeepsVacationAndBlockers()
    {
        var existing = new[]
        {
            new EmployeeDayAssignment(new DateOnly(2026, 12, 2), "MA002", null, AssignmentKind.Vacation),
            new EmployeeDayAssignment(new DateOnly(2026, 12, 9), "MA001", ShiftType.Shift1, AssignmentKind.Blocked),
            new EmployeeDayAssignment(new DateOnly(2026, 12, 3), "MA003", ShiftType.Shift1, AssignmentKind.Work)
        };

        var created = EmployeeDayAssignmentEditor.PlanMonthPreset(existing, 2026, 12, "MA001", "MA002", false);

        Assert.Empty(created.Replaced);
        Assert.All(created.Created, a => Assert.False(a.Date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday));
        Assert.Equal(23 * 2 - 3, created.Created.Count);
        Assert.Contains(created.Created, a => a.Date.Day == 1 && a.EmployeeId == "MA001" && a.Shift == ShiftType.Shift1);
        Assert.Contains(created.Created, a => a.Date.Day == 7 && a.EmployeeId == "MA001" && a.Shift == ShiftType.Shift2);
        Assert.Contains(created.Created, a => a.Date.Day == 7 && a.EmployeeId == "MA002" && a.Shift == ShiftType.Shift1);
        Assert.Contains(created.Created, a => a.Date.Day == 14 && a.EmployeeId == "MA001" && a.Shift == ShiftType.Shift1);
        Assert.DoesNotContain(created.Created, a => a.Date.Day == 2 && a.EmployeeId == "MA002");
        Assert.DoesNotContain(created.Created, a => a.Date.Day == 9 && a.EmployeeId == "MA001");
        Assert.DoesNotContain(created.Created, a => a.Date.Day == 3 && a.Shift == ShiftType.Shift1);
    }

    [Fact]
    public void MonthPresetOverwritesOnlyShiftsWhenRequested()
    {
        var foreign = new EmployeeDayAssignment(new DateOnly(2026, 12, 3), "MA003", ShiftType.Shift1, AssignmentKind.Work);
        var ownOther = new EmployeeDayAssignment(new DateOnly(2026, 12, 4), "MA001", ShiftType.Shift2, AssignmentKind.Work);
        var vacation = new EmployeeDayAssignment(new DateOnly(2026, 12, 2), "MA002", null, AssignmentKind.Vacation);

        var plan = EmployeeDayAssignmentEditor.PlanMonthPreset(
            new[] { foreign, ownOther, vacation }, 2026, 12, "MA001", "MA002", true);

        Assert.Equal(new[] { foreign, ownOther }, plan.Replaced.OrderBy(a => a.Date));
        Assert.Contains(plan.Created, a => a.Date.Day == 3 && a.EmployeeId == "MA001" && a.Shift == ShiftType.Shift1);
        Assert.Contains(plan.Created, a => a.Date.Day == 4 && a.EmployeeId == "MA001" && a.Shift == ShiftType.Shift1);
        Assert.DoesNotContain(plan.Created, a => a.Date.Day == 2 && a.EmployeeId == "MA002");
        Assert.DoesNotContain(plan.Replaced, a => a.Kind != AssignmentKind.Work);
    }

    [Fact]
    public void CounterShiftCandidatesExcludeAbsentAndAlreadyAssignedEmployees()
    {
        var date = new DateOnly(2026, 12, 7);
        var source = new EmployeeDayAssignment(date, "MA002", ShiftType.Shift2, AssignmentKind.Work);
        var day = new[]
        {
            source,
            new EmployeeDayAssignment(date, "MA001", ShiftType.Shift1, AssignmentKind.Vacation),
            new EmployeeDayAssignment(date.AddDays(1), "MA003", ShiftType.Shift1, AssignmentKind.Work)
        };

        var candidates = EmployeeDayAssignmentEditor.GetCounterShiftCandidates(day, Team, source);

        Assert.Equal(new[] { "MA003" }, candidates.Select(e => e.Id));
        Assert.Equal(ShiftType.Shift1, EmployeeDayAssignmentEditor.CreateCounterShift(source, candidates[0]).Shift);
    }

    [Fact]
    public void CounterShiftCandidatesAreEmptyWhenComplementIsOccupiedOrSourceIsNotWork()
    {
        var date = new DateOnly(2026, 12, 12);
        var source = new EmployeeDayAssignment(date, "MA001", ShiftType.Shift1, AssignmentKind.Work);
        var occupied = new[] { source, new EmployeeDayAssignment(date, "MA002", ShiftType.Shift2, AssignmentKind.Work) };
        var sick = new EmployeeDayAssignment(date, "MA001", ShiftType.Shift1, AssignmentKind.Sick);

        Assert.Empty(EmployeeDayAssignmentEditor.GetCounterShiftCandidates(occupied, Team, source));
        Assert.Empty(EmployeeDayAssignmentEditor.GetCounterShiftCandidates(new[] { sick }, Team, sick));
    }
    [Fact]
    public void CapturingLegacySlotBeforeManualTimeRefreshKeepsPendingEmployee()
    {
        var date = new DateOnly(2026, 12, 7);
        var assignments = new[]
        {
            new EmployeeDayAssignment(date, "MA001", ShiftType.Shift1, AssignmentKind.Work),
            new EmployeeDayAssignment(date, "MA002", ShiftType.Shift2, AssignmentKind.Work)
        };

        var captured = EmployeeDayAssignmentEditor.CaptureLegacySlot(
            assignments,
            date,
            ShiftType.Shift1,
            "MA001",
            "MA003",
            AssignmentKind.Work);

        Assert.Contains(captured, assignment =>
            assignment.EmployeeId == "MA003" &&
            assignment.Shift == ShiftType.Shift1);
        Assert.DoesNotContain(captured, assignment => assignment.EmployeeId == "MA001");
        Assert.Contains(captured, assignment => assignment.EmployeeId == "MA002");
    }
}
