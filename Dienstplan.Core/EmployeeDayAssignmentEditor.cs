namespace Dienstplan.Core;

public static class EmployeeDayAssignmentEditor
{
    public static bool IsFullTime(Employee employee)
        => !employee.Role.Trim().Equals("Aushilfe", StringComparison.OrdinalIgnoreCase);

    public static IReadOnlyList<Employee> GetWeekdayComplementCandidates(
        IEnumerable<Employee> employees,
        string employeeId)
    {
        return employees
            .Where(employee =>
                employee.Active &&
                employee.Id != employeeId &&
                IsFullTime(employee))
            .OrderBy(employee => employee.Order)
            .ThenBy(employee => employee.Name)
            .ToArray();
    }

    // Gegenschicht: Am Wochenende ergänzt eine Arbeitsschicht die komplementäre Schicht
    // mit der ersten freien Vollzeitkraft (Standardpaar MA001/MA002), nur wenn sie leer ist.
    public static EmployeeDayAssignment? CreateWeekendComplement(
        IEnumerable<EmployeeDayAssignment> assignments,
        IEnumerable<Employee> employees,
        EmployeeDayAssignment source)
    {
        if (source.Kind != AssignmentKind.Work ||
            source.EmployeeId is null ||
            source.Shift is null ||
            source.Date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            return null;

        var complementShift = source.Shift == ShiftType.Shift1 ? ShiftType.Shift2 : ShiftType.Shift1;
        var sameDay = assignments.Where(assignment => assignment.Date == source.Date).ToArray();
        if (sameDay.Any(assignment => assignment.Shift == complementShift))
            return null;

        var partner = GetWeekdayComplementCandidates(employees, source.EmployeeId)
            .FirstOrDefault(employee => sameDay.All(assignment => assignment.EmployeeId != employee.Id));

        return partner is null
            ? null
            : new EmployeeDayAssignment(source.Date, partner.Id, complementShift, AssignmentKind.Work);
    }

    public static IReadOnlyList<EmployeeDayAssignment> CaptureLegacySlot(
        IEnumerable<EmployeeDayAssignment> assignments,
        DateOnly date,
        ShiftType shift,
        string? previousEmployeeId,
        string? employeeId,
        AssignmentKind kind)
    {
        var result = assignments.ToList();
        if (previousEmployeeId is not null)
            result.RemoveAll(assignment =>
                assignment.Date == date && assignment.EmployeeId == previousEmployeeId);

        if (!string.IsNullOrWhiteSpace(employeeId))
        {
            result.RemoveAll(assignment =>
                assignment.Date == date && assignment.EmployeeId == employeeId);
            result.Add(new EmployeeDayAssignment(date, employeeId, shift, kind));
        }

        return result;
    }
}
