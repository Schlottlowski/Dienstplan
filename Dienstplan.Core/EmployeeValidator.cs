namespace Dienstplan.Core;

public static class EmployeeValidator
{
    // Leere Zeilen (ohne Name) gelten bei neuen Einträgen als nicht ausgefüllt und werden von der UI ignoriert.
    public static IReadOnlyList<string> Validate(IReadOnlyList<Employee> employees)
    {
        var errors = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var employee in employees)
        {
            var name = employee.Name?.Trim() ?? "";
            if (name.Length == 0)
            {
                errors.Add("Der Name darf nicht leer sein.");
                continue;
            }

            if (!seen.Add(name))
                errors.Add($"Der Name „{name}“ ist doppelt vergeben.");
        }

        return errors;
    }

    public static int NextOrder(IEnumerable<Employee> employees)
        => employees.Select(employee => employee.Order).DefaultIfEmpty(0).Max() + 1;
}
