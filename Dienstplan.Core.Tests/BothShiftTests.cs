using ClosedXML.Excel;

namespace Dienstplan.Core.Tests;

public class BothShiftTests
{
    private static readonly DateOnly Monday = new(2027, 1, 4);
    private static readonly DateOnly Friday = new(2027, 1, 8);

    private static readonly Employee[] Team =
    {
        new("MA001", "Eins", true, "Vollzeit", 1),
        new("MA002", "Zwei", true, "Vollzeit", 2)
    };

    private static DailyHours Hours(DateOnly date, ShiftType shift, AssignmentKind kind = AssignmentKind.Work)
    {
        var settings = new DienstplanSettings();
        var engine = new ShiftPlanEngine(settings);
        var resolved = new[]
        {
            engine.Resolve(date, ShiftType.Shift1),
            engine.Resolve(date, ShiftType.Shift2)
        };
        var assignment = new ShiftAssignment { Date = date, Shift = shift, EmployeeId = "MA001", Kind = kind };
        return new HoursCalculator(settings).CalculateDay(date, new[] { assignment }, resolved);
    }

    [Fact]
    public void BothHoursSpanFromShift1StartToShift2End()
    {
        Assert.Equal(11m, Hours(Monday, ShiftType.Both).WorkedHours);
        Assert.Equal(12m, Hours(Friday, ShiftType.Both).WorkedHours);
    }

    [Fact]
    public void BothOnVacationStillCountsVacationHours()
    {
        var hours = Hours(Monday, ShiftType.Both, AssignmentKind.Vacation);
        Assert.Equal(0m, hours.WorkedHours);
        Assert.Equal(8m, hours.VacationHours);
    }

    [Fact]
    public void BothCoversShift1AndShift2ButNotItself()
    {
        var assignments = new[] { new EmployeeDayAssignment(Monday, "MA001", ShiftType.Both, AssignmentKind.Work) };

        Assert.Equal("MA001", EmployeeDayAssignmentEditor.FindSlotEmployeeId(assignments, Monday, ShiftType.Shift1, _ => 0));
        Assert.Equal("MA001", EmployeeDayAssignmentEditor.FindSlotEmployeeId(assignments, Monday, ShiftType.Shift2, _ => 0));
        Assert.Null(EmployeeDayAssignmentEditor.FindSlotEmployeeId(assignments, Monday.AddDays(1), ShiftType.Shift1, _ => 0));
    }

    [Fact]
    public void BothSatisfiesStaffingWarnings()
    {
        var warnings = StaffingWarnings.Find(
            Monday, Monday, "MA001", AssignmentKind.Work, "MA001", AssignmentKind.Work);

        Assert.Empty(warnings);
    }

    [Fact]
    public void NoCounterShiftIsOfferedForBothOrWhenBothCoversComplement()
    {
        var both = new EmployeeDayAssignment(Monday, "MA001", ShiftType.Both, AssignmentKind.Work);
        Assert.Empty(EmployeeDayAssignmentEditor.GetCounterShiftCandidates(new[] { both }, Team, both));

        var other = new EmployeeDayAssignment(Monday, "MA002", ShiftType.Shift1, AssignmentKind.Work);
        Assert.Empty(EmployeeDayAssignmentEditor.GetCounterShiftCandidates(new[] { both, other }, Team, other));
    }

    [Fact]
    public void MonthPresetReplacesBothAssignmentsOnlyWhenOverwriting()
    {
        var existing = new[] { new EmployeeDayAssignment(Monday, "MA001", ShiftType.Both, AssignmentKind.Work) };

        var keep = EmployeeDayAssignmentEditor.PlanMonthPreset(existing, 2027, 1, "MA001", "MA002", overwriteShifts: false);
        var overwrite = EmployeeDayAssignmentEditor.PlanMonthPreset(existing, 2027, 1, "MA001", "MA002", overwriteShifts: true);

        Assert.DoesNotContain(keep.Created, a => a.Date == Monday);
        Assert.Contains(existing[0], overwrite.Replaced);
        Assert.Contains(overwrite.Created, a => a.Date == Monday && a.EmployeeId == "MA002");
    }

    [Fact]
    public void DatabasePersistsBothAndKeepsLegacyValues()
    {
        var path = Path.Combine(Path.GetTempPath(), $"dienstplan-both-{Guid.NewGuid():N}.db");
        try
        {
            using (var database = new AppDatabase(path))
            {
                database.SaveEmployee(Team[0]);
                database.SaveEmployee(Team[1]);
                database.ReplaceEmployeeDayAssignments(Monday, Monday, new[]
                {
                    new EmployeeDayAssignment(Monday, "MA001", ShiftType.Both, AssignmentKind.Work),
                    new EmployeeDayAssignment(Monday, "MA002", ShiftType.Shift2, AssignmentKind.Work)
                });

                var loaded = database.LoadEmployeeDayAssignments(Monday, Monday);

                Assert.Equal(ShiftType.Both, loaded.Single(a => a.EmployeeId == "MA001").Shift);
                Assert.Equal(ShiftType.Shift2, loaded.Single(a => a.EmployeeId == "MA002").Shift);
            }
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public void ExportWritesCombinedTimesAndHoursForBoth()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"dienstplan-both-{Guid.NewGuid():N}.db");
        var outputPath = Path.Combine(Path.GetTempPath(), $"dienstplan-both-{Guid.NewGuid():N}.xlsx");
        try
        {
            using (var database = new AppDatabase(databasePath))
            {
                database.SaveEmployee(Team[0]);
                database.ReplaceEmployeeDayAssignments(Monday, Monday, new[]
                {
                    new EmployeeDayAssignment(Monday, "MA001", ShiftType.Both, AssignmentKind.Work)
                });

                new ExcelExporter(database).Export(
                    new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31), outputPath, null);
            }

            using var workbook = new XLWorkbook(outputPath);
            var january = workbook.Worksheet("Januar");
            Assert.Equal(new TimeSpan(13, 0, 0), january.Cell(6, 2).GetTimeSpan());
            Assert.Equal(TimeSpan.Zero, january.Cell(6, 3).GetTimeSpan());
            Assert.Equal(11d, january.Cell(6, 4).GetDouble());
            Assert.Equal(11d, january.Cell(6, 41).GetDouble());
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            foreach (var path in new[] { databasePath, outputPath })
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
        }
    }
}
