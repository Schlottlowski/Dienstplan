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

    // Gegenschicht: Nach einer gesetzten Arbeitsschicht werden an Wochentagen Vollzeitkräfte, am
    // Wochenende alle aktiven Mitarbeiter angeboten, die an diesem Tag noch keinen Eintrag
    // (Schicht, Urlaub, Krank, Blocker) haben. Ist die Gegenschicht belegt oder die Quelle keine
    // Arbeitsschicht, gibt es keine Kandidaten.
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

        IEnumerable<Employee> candidates = IsWeekend(source.Date)
            ? employees
                .Where(employee => employee.Active && employee.Id != source.EmployeeId)
                .OrderBy(employee => employee.Order)
                .ThenBy(employee => employee.Name)
            : GetWeekdayComplementCandidates(employees, source.EmployeeId);
        return candidates
            .Where(employee => sameDay.All(assignment => assignment.EmployeeId != employee.Id))
            .ToArray();
    }

    public static bool IsWeekend(DateOnly date)
        => date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

    // Monats-Preset wird angeboten, wenn die Quelle die erste Arbeitsschicht Mo–Fr im Monat ist.
    public static bool IsFirstWeekdayShiftOfMonth(
        IEnumerable<EmployeeDayAssignment> assignments,
        EmployeeDayAssignment source)
    {
        if (source.Kind != AssignmentKind.Work || IsWeekend(source.Date))
            return false;

        return !assignments.Any(assignment =>
            assignment.Kind == AssignmentKind.Work &&
            !IsWeekend(assignment.Date) &&
            assignment.Date.Year == source.Date.Year &&
            assignment.Date.Month == source.Date.Month &&
            !(assignment.Date == source.Date && assignment.EmployeeId == source.EmployeeId));
    }

    // Schicht 1 = employee1, Schicht 2 = employee2 für alle Mo–Fr des Monats. Bestehende Einträge
    // der beiden Mitarbeiter sowie bereits belegte Schichten werden nicht überschrieben.
    public static IReadOnlyList<EmployeeDayAssignment> CreateMonthPreset(
        IEnumerable<EmployeeDayAssignment> assignments,
        int year,
        int month,
        string employee1Id,
        string employee2Id)
    {
        var existing = assignments.ToArray();
        var created = new List<EmployeeDayAssignment>();
        for (var day = 1; day <= DateTime.DaysInMonth(year, month); day++)
        {
            var date = new DateOnly(year, month, day);
            if (IsWeekend(date))
                continue;

            var sameDay = existing.Where(assignment => assignment.Date == date).ToArray();
            foreach (var (employeeId, shift) in new[]
                     {
                         (employee1Id, ShiftType.Shift1),
                         (employee2Id, ShiftType.Shift2)
                     })
            {
                var occupied = sameDay.Any(assignment =>
                    assignment.EmployeeId == employeeId ||
                    (assignment.Kind == AssignmentKind.Work && assignment.Shift == shift));
                if (!occupied)
                    created.Add(new EmployeeDayAssignment(date, employeeId, shift, AssignmentKind.Work));
            }
        }

        return created;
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
