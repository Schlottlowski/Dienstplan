using Microsoft.Data.Sqlite;

namespace Dienstplan.Core.Tests;

public class AppDatabaseTests
{
    [Fact]
    public void ReplaceEmployeeDayAssignmentsPersistsAnonymousAssignments()
    {
        var databasePath = Path.Combine(
            Path.GetTempPath(),
            $"dienstplan-anonymous-{Guid.NewGuid():N}.sqlite");
        var date = new DateOnly(2026, 12, 14);

        try
        {
            using (var database = new AppDatabase(databasePath))
            {
                database.ReplaceEmployeeDayAssignments(
                    date,
                    date,
                    new[]
                    {
                        new EmployeeDayAssignment(date, null, null, AssignmentKind.Vacation)
                    });
            }

            using (var database = new AppDatabase(databasePath))
            {
                var assignment = Assert.Single(database.LoadEmployeeDayAssignments(date, date));
                Assert.Null(assignment.EmployeeId);
                Assert.Null(assignment.Shift);
                Assert.Equal(AssignmentKind.Vacation, assignment.Kind);
            }
        }
        finally
        {
            foreach (var path in new[] {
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

    [Fact]
    public void PersistsWarningThresholdAuditLogAndHolidayConflictProtection()
    {
        var databasePath = Path.Combine(
            Path.GetTempPath(),
            $"dienstplan-section8-{Guid.NewGuid():N}.sqlite");

        try
        {
            using (var database = new AppDatabase(databasePath))
            {
                var settings = database.LoadSettings();
                settings.WarningThresholdMinutes = 45;
                database.SaveSettings(settings);

                database.SaveChangeLog(
                    "2026-12-07/S1",
                    "13:00-18:30",
                    "13:15-18:30",
                    "manuell",
                    "Nutzer");

                database.AddHoliday("Manuelle Ferien", new DateOnly(2026, 7, 20),
                    new DateOnly(2026, 7, 31), true);

                var result = database.ReplaceImportedHolidays(
                    new[]
                    {
                        new Holiday("Manuelle Ferien", new DateOnly(2026, 7, 20),
                            new DateOnly(2026, 8, 5), false)
                    },
                    false);

                Assert.Single(result.ManualConflicts);
            }

            using (var database = new AppDatabase(databasePath))
            {
                Assert.Equal(45, database.LoadSettings().WarningThresholdMinutes);
                var log = Assert.Single(database.LoadChangeLog());
                Assert.Equal("manuell", log.ChangeKind);
                Assert.Equal("Nutzer", log.Source);
                Assert.Contains(database.LoadHolidays(),
                    holiday => holiday.Manual && holiday.Name == "Manuelle Ferien");
            }
        }
        finally
        {
            foreach (var path in new[] {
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

    [Fact]
    public void DatabasePersistsMultipleEmployeesPerShiftAndAbsences()
    {
        var databasePath = Path.Combine(
            Path.GetTempPath(),
            $"dienstplan-{Guid.NewGuid():N}.sqlite");
        var date = new DateOnly(2026, 12, 7);
        var assignments = new[]
        {
            new EmployeeDayAssignment(date, "MA001", ShiftType.Shift1, AssignmentKind.Work),
            new EmployeeDayAssignment(date, "MA002", ShiftType.Shift1, AssignmentKind.Work),
            new EmployeeDayAssignment(date, "MA003", null, AssignmentKind.Vacation),
            new EmployeeDayAssignment(date, "MA004", null, AssignmentKind.Sick)
        };

        try
        {
            using (var database = new AppDatabase(databasePath))
            {
                for (var index = 1; index <= 4; index++)
                {
                    database.SaveEmployee(new Employee(
                        $"MA00{index}",
                        $"Mitarbeiter {index}",
                        true,
                        "Mitarbeiter",
                        index));
                }

                database.ReplaceEmployeeDayAssignments(date, date, assignments);
            }

            using (var database = new AppDatabase(databasePath))
            {
                var loaded = database.LoadEmployeeDayAssignments(date, date);
                Assert.Equal(4, loaded.Count);
                Assert.Equal(2, loaded.Count(a => a.Shift == ShiftType.Shift1));
                Assert.Contains(loaded, a => a.Kind == AssignmentKind.Vacation && a.Shift == null);
                Assert.Contains(loaded, a => a.Kind == AssignmentKind.Sick && a.Shift == null);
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

    [Fact]
    public void NewEmployeesReceiveAnAutomaticallyGeneratedId()
    {
        var databasePath = Path.Combine(
            Path.GetTempPath(),
            $"dienstplan-{Guid.NewGuid():N}.sqlite");

        try
        {
            using var database = new AppDatabase(databasePath);
            database.SaveEmployee(new Employee("MA001", "Nicolai", true, "Vollzeit", 1));
            database.SaveEmployee(new Employee("MA004", "Lotterschmid", true, "Aushilfe", 2));

            var generatedId = database.SaveEmployee(
                new Employee("", "Neue Person", true, "Vollzeit", 3));

            Assert.Equal("MA005", generatedId);
            Assert.Contains(database.LoadEmployees(), employee => employee.Id == generatedId);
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

    [Fact]
    public void DeletingEmployeeAnonymizesPastAssignmentsAndRemovesFutureOnes()
    {
        var databasePath = Path.Combine(
            Path.GetTempPath(),
            $"dienstplan-{Guid.NewGuid():N}.sqlite");
        var today = new DateOnly(2026, 12, 13);
        var pastDate = today.AddDays(-1);
        var futureDate = today.AddDays(1);

        try
        {
            using (var connection = new SqliteConnection(
                       new SqliteConnectionStringBuilder
                       {
                           DataSource = databasePath,
                           ForeignKeys = true,
                           Pooling = false
                       }.ToString()))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = """
                    CREATE TABLE employees (
                        id TEXT PRIMARY KEY,
                        name TEXT NOT NULL,
                        active INTEGER NOT NULL DEFAULT 1,
                        role TEXT NOT NULL DEFAULT '',
                        sort_order INTEGER NOT NULL DEFAULT 0,
                        email TEXT NOT NULL DEFAULT ''
                    );
                    CREATE TABLE employee_day_assignments (
                        date TEXT NOT NULL,
                        employee_id TEXT NOT NULL,
                        shift INTEGER,
                        kind INTEGER NOT NULL,
                        PRIMARY KEY (date, employee_id),
                        FOREIGN KEY (employee_id) REFERENCES employees(id)
                    );
                    INSERT INTO employees (id, name)
                    VALUES ('MA001', 'Nicolai'), ('MA002', 'Lotterschmid');
                    """;
                command.ExecuteNonQuery();

                command.CommandText = """
                    INSERT INTO employee_day_assignments (date, employee_id, shift, kind)
                    VALUES
                        ($pastDate, 'MA001', 0, 0),
                        ($pastDate, 'MA002', 0, 0),
                        ($futureDate, 'MA001', 1, 0);
                    """;
                command.Parameters.AddWithValue("$pastDate", pastDate.ToString("yyyy-MM-dd"));
                command.Parameters.AddWithValue("$futureDate", futureDate.ToString("yyyy-MM-dd"));
                command.ExecuteNonQuery();
            }

            using var database = new AppDatabase(databasePath);
            database.SaveShift(new ShiftAssignment
            {
                Date = pastDate,
                Shift = ShiftType.Shift1,
                EmployeeId = "MA001"
            });
            database.SaveShift(new ShiftAssignment
            {
                Date = futureDate,
                Shift = ShiftType.Shift2,
                EmployeeId = "MA001"
            });

            database.DeleteEmployee("MA001", today);
            database.DeleteEmployee("MA002", today);

            Assert.Empty(database.LoadEmployees());
            var assignments = database.LoadEmployeeDayAssignments(pastDate, futureDate);
            Assert.Equal(2, assignments.Count);
            Assert.All(assignments, assignment =>
            {
                Assert.Null(assignment.EmployeeId);
                Assert.Equal(pastDate, assignment.Date);
                Assert.Equal(ShiftType.Shift1, assignment.Shift);
                Assert.Equal(AssignmentKind.Work, assignment.Kind);
            });
            var shifts = database.LoadShifts();
            Assert.Equal(2, shifts.Count);
            Assert.All(shifts, shift => Assert.Null(shift.EmployeeId));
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
