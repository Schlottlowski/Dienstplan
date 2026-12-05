namespace Dienstplan.Core.Tests;

public class AppDatabaseTests
{
    [Fact]
    public void DatabasePersistsEmployeesSettingsAndManualShift()
    {
        var databasePath = Path.Combine(
            Path.GetTempPath(),
            $"dienstplan-{Guid.NewGuid():N}.sqlite");

        try
        {
            using (var database = new AppDatabase(databasePath))
            {
                database.SaveEmployee(new Employee(
                    "MA001",
                    "Nicolai",
                    true,
                    "Mitarbeiter",
                    1,
                    "nicolai@example.test"));

                var settings = new DienstplanSettings
                {
                    Shift1Start = new TimeSpan(8, 0, 0),
                    VacationHours = 8m,
                    SickHours = 8m
                };
                database.SaveSettings(settings);

                database.SaveShift(new ShiftAssignment
                {
                    Date = new DateOnly(2026, 12, 7),
                    Shift = ShiftType.Shift1,
                    EmployeeId = "MA001",
                    Kind = AssignmentKind.Work,
                    ManualStart = new TimeSpan(9, 15, 0),
                    StartIsManual = true
                });
            }

            using (var database = new AppDatabase(databasePath))
            {
                var employee = Assert.Single(database.LoadEmployees());
                Assert.Equal("Nicolai", employee.Name);
                Assert.Equal("nicolai@example.test", employee.Email);

                var settings = database.LoadSettings();
                Assert.Equal(new TimeSpan(8, 0, 0), settings.Shift1Start);
                Assert.Equal(8m, settings.VacationHours);

                var shift = Assert.Single(database.LoadShifts());
                Assert.True(shift.StartIsManual);
                Assert.Equal(new TimeSpan(9, 15, 0), shift.ManualStart);
                Assert.Equal("MA001", shift.EmployeeId);
            }
        }
        finally
        {
            foreach (var path in new[]
            {
                databasePath,
                databasePath + "-wal",
                databasePath + "-shm"
            })
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
        }
    }
}
