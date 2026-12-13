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
