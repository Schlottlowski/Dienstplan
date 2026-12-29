using ClosedXML.Excel;

namespace Dienstplan.Core.Tests;

public class HolidayBonusTests
{
    private static readonly DateOnly Sunday = new(2027, 1, 3);
    private static readonly DateOnly Monday = new(2027, 1, 4);
    private static readonly DateOnly Holiday = new(2027, 1, 6);

    private static readonly Employee Full = new("MA001", "Voll", true, "Vollzeit", 1);
    private static readonly Employee Part = new("MA002", "Aushilfe", true, "Aushilfe", 2);

    private static DailyHours Hours(DateOnly date, bool bonusDay, params ShiftAssignment[] assignments)
    {
        var settings = new DienstplanSettings();
        var engine = new ShiftPlanEngine(settings);
        var resolved = new[] { engine.Resolve(date, ShiftType.Shift1), engine.Resolve(date, ShiftType.Shift2) };
        return new HoursCalculator(settings).CalculateDay(date, assignments, resolved, [Full, Part], bonusDay);
    }

    private static ShiftAssignment Work(string id, ShiftType shift, DateOnly date)
        => new() { Date = date, Shift = shift, EmployeeId = id, Kind = AssignmentKind.Work };

    [Fact]
    public void BonusDayIsSundayOrPublicHoliday()
    {
        var holidays = new HashSet<DateOnly> { Holiday };

        Assert.True(HolidayBonusPolicy.IsBonusDay(Sunday, holidays));
        Assert.True(HolidayBonusPolicy.IsBonusDay(Holiday, holidays));
        Assert.False(HolidayBonusPolicy.IsBonusDay(Monday, holidays));
    }

    [Fact]
    public void FullTimeGetsBonusOncePerDayAndPartTimeGetsNone()
    {
        var hours = Hours(Sunday, true,
            Work("MA001", ShiftType.Shift1, Sunday), Work("MA001", ShiftType.Shift2, Sunday),
            Work("MA002", ShiftType.Shift2, Sunday));

        Assert.Equal(8m, hours.BonusHours);
        Assert.Equal(hours.WorkedHours + 8m, hours.TotalHours);
    }

    [Fact]
    public void NoBonusOnNormalDayOrWithoutWork()
    {
        Assert.Equal(0m, Hours(Monday, false, Work("MA001", ShiftType.Both, Monday)).BonusHours);
        var vacation = new ShiftAssignment { Date = Sunday, EmployeeId = "MA001", Kind = AssignmentKind.Vacation };
        Assert.Equal(0m, Hours(Sunday, true, vacation).BonusHours);
    }

    [Fact]
    public void PeriodSumsBonus()
    {
        var days = new[] { Hours(Sunday, true, Work("MA001", ShiftType.Both, Sunday)), Hours(Holiday, true, Work("MA001", ShiftType.Both, Holiday)) };
        Assert.Equal(16m, new HoursCalculator(new DienstplanSettings()).CalculatePeriod(days).BonusHours);
    }

    [Fact]
    public void ParseKeepsNationwideAndBavariaButSkipsLocalHolidays()
    {
        const string json = """
            [{"type":"Public","startDate":"2026-01-01","endDate":"2026-01-01","name":[{"language":"DE","text":"Neujahr"}],"nationwide":true},
             {"type":"Public","startDate":"2026-06-04","endDate":"2026-06-04","name":[{"language":"DE","text":"Fronleichnam"}],"nationwide":false,"subdivisions":[{"code":"DE-HE"},{"code":"DE-BY"}]},
             {"type":"Public","startDate":"2026-08-08","endDate":"2026-08-08","name":[{"language":"DE","text":"Friedensfest"}],"nationwide":false,"subdivisions":[{"code":"DE-BY-AU"}]}]
            """;

        var result = OpenHolidaysPublicHolidayClient.Parse(json);

        Assert.Equal(["Neujahr", "Fronleichnam"], result.Select(h => h.Name));
    }

    [Fact]
    public void DatabaseReplacesPublicHolidaysWithinRange()
    {
        var path = Path.Combine(Path.GetTempPath(), $"dienstplan-ph-{Guid.NewGuid():N}.db");
        try
        {
            using var database = new AppDatabase(path);
            database.ReplacePublicHolidays([new(Holiday, "A"), new(new DateOnly(2028, 1, 6), "B")], new(2027, 1, 1), new(2028, 12, 31));
            database.ReplacePublicHolidays([new(new DateOnly(2027, 5, 1), "C")], new(2027, 1, 1), new(2027, 12, 31));

            Assert.Equal(["C", "B"], database.LoadPublicHolidays(new(2027, 1, 1), new(2028, 12, 31)).Select(h => h.Name));
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public void ExportAddsBonusForFullTimeOnSundayAndHoliday()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"dienstplan-ph-{Guid.NewGuid():N}.db");
        var outputPath = Path.Combine(Path.GetTempPath(), $"dienstplan-ph-{Guid.NewGuid():N}.xlsx");
        try
        {
            using (var database = new AppDatabase(databasePath))
            {
                database.SaveEmployee(Full);
                database.ReplacePublicHolidays([new(Holiday, "Heilige Drei Könige")], new(2027, 1, 1), new(2027, 12, 31));
                database.ReplaceEmployeeDayAssignments(Sunday, Holiday, new[]
                {
                    new EmployeeDayAssignment(Sunday, "MA001", ShiftType.Shift1, AssignmentKind.Work),
                    new EmployeeDayAssignment(Monday, "MA001", ShiftType.Shift1, AssignmentKind.Work),
                    new EmployeeDayAssignment(Holiday, "MA001", ShiftType.Shift1, AssignmentKind.Work)
                });

                new ExcelExporter(database).Export(new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31), outputPath);
            }

            using var workbook = new XLWorkbook(outputPath);
            var january = workbook.Worksheet("Januar");
            Assert.Equal(5.5d + 8d, january.Cell(5, 4).GetDouble());
            Assert.Equal(5.5d, january.Cell(6, 4).GetDouble());
            Assert.Equal(5.5d + 8d, january.Cell(8, 4).GetDouble());
            Assert.Equal(5.5d, january.Cell(8, 42).GetDouble());
            Assert.Equal(16d, january.Cell(39, 6).GetDouble());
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
