namespace Dienstplan.Core.Tests;

public class EmployeeValidatorTests
{
    [Fact]
    public void RejectsEmptyAndDuplicateNamesCaseInsensitive()
    {
        var errors = EmployeeValidator.Validate(new[]
        {
            new Employee("MA001", "Anna", true, "Vollzeit", 1),
            new Employee("", " anna ", true, "Aushilfe", 2),
            new Employee("", "  ", true, "Vollzeit", 3)
        });

        Assert.Equal(2, errors.Count);
    }

    [Fact]
    public void NextOrderFollowsHighestOrder()
    {
        Assert.Equal(1, EmployeeValidator.NextOrder(Array.Empty<Employee>()));
        Assert.Equal(6, EmployeeValidator.NextOrder(new[]
        {
            new Employee("MA001", "A", true, "Vollzeit", 5),
            new Employee("MA002", "B", true, "Vollzeit", 2)
        }));
    }

    [Fact]
    public void DatabasePersistsMoreThanTwoEmployeesWithGeneratedIds()
    {
        var path = Path.Combine(Path.GetTempPath(), $"dienstplan-emp-{Guid.NewGuid():N}.sqlite");
        try
        {
            using (var database = new AppDatabase(path))
            {
                database.SaveEmployee(new Employee("", "Eins", true, "Vollzeit", 1));
                database.SaveEmployee(new Employee("", "Zwei", true, "Vollzeit", 2));
                database.SaveEmployee(new Employee("", "Drei", true, "Aushilfe", 3, "drei@example.com"));
                database.SaveEmployee(new Employee("", "Vier", true, "Vollzeit", 4));
            }

            using (var database = new AppDatabase(path))
            {
                var loaded = database.LoadEmployees();
                Assert.Equal(4, loaded.Count);
                Assert.Equal(4, loaded.Select(employee => employee.Id).Distinct().Count());
                Assert.Equal("Aushilfe", loaded.Single(employee => employee.Name == "Drei").Role);

                var id = loaded.Single(employee => employee.Name == "Vier").Id;
                database.DeleteEmployee(id, new DateOnly(2026, 12, 1));
                Assert.Equal(3, database.LoadEmployees().Count);
            }
        }
        finally
        {
            foreach (var file in new[] { path, path + "-wal", path + "-shm" })
                if (File.Exists(file))
                    File.Delete(file);
        }
    }

    [Fact]
    public void StaffingAndHoursWorkWithAnyEmployeeIds()
    {
        var date = new DateOnly(2026, 12, 7);
        Assert.Empty(StaffingWarnings.Find(date, date, "MA003", AssignmentKind.Work, "MA004", AssignmentKind.Work));
        Assert.Single(StaffingWarnings.Find(date, date, "MA003", AssignmentKind.Work, "MA004", AssignmentKind.Sick));
    }
}
