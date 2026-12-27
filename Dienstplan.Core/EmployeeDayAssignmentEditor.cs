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

    // Gegenschicht: Nach einer gesetzten Arbeitsschicht werden Vollzeitkräfte angeboten, die an
    // diesem Tag noch keinen Eintrag (Schicht, Urlaub, Krank) haben. Ist die Gegenschicht belegt
    // oder die Quelle keine Arbeitsschicht, gibt es keine Kandidaten.
    public static IReadOnlyList<Employee> GetCounterShiftCandidates(
        IEnumerable<EmployeeDayAssignment> assignments,
        IEnumerable<Employee> employees,
        EmployeeDayAssignment source)
    {
        if (source.Kind != AssignmentKind.Work || source.EmployeeId is null || source.Shift is null)
            return Array.Empty<Employee>();

        var complementShift = GetComplementShift(source.Shift.Value);
        var sameDay = assignments.Where(assignment => assignment.Date == source.Date).ToArray();
        if (sameDay.Any(assignment => assignment.Kind == AssignmentKind.Work && assignment.Shift == complementShift && assignment.EmployeeId is not null))
            return Array.Empty<Employee>();

        return GetWeekdayComplementCandidates(employees, source.EmployeeId)
            .Where(employee => sameDay.All(assignment => assignment.EmployeeId != employee.Id))
            .ToArray();
    }

    public static EmployeeDayAssignment CreateCounterShift(EmployeeDayAssignment source, Employee employee)
        => new(source.Date, employee.Id, GetComplementShift(source.Shift!.Value), AssignmentKind.Work);

    private static ShiftType GetComplementShift(ShiftType shift)
        => shift == ShiftType.Shift1 ? ShiftType.Shift2 : ShiftType.Shift1;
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
