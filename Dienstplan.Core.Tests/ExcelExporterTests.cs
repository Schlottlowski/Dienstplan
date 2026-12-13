using ClosedXML.Excel;

namespace Dienstplan.Core.Tests;

public class ExcelExporterTests
{
    [Fact]
    public void ExportWritesMonthlyAndHrTotals()
    {
        var databasePath = Path.Combine(
            Path.GetTempPath(),
            $"dienstplan-export-{Guid.NewGuid():N}.db");
        var outputPath = Path.Combine(
            Path.GetTempPath(),
            $"dienstplan-export-{Guid.NewGuid():N}.xlsx");
        var templatePath = Path.Combine(
            Path.GetTempPath(),
            $"dienstplan-template-{Guid.NewGuid():N}.xlsx");

        try
        {
            using (var template = new XLWorkbook())
            {
                var templateJanuary = template.Worksheets.Add("Januar");
                templateJanuary.Cell(6, 2).Style.Fill.BackgroundColor = XLColor.LightGreen;
                templateJanuary.Cell(6, 3).Style.Fill.BackgroundColor = XLColor.LightBlue;
                template.SaveAs(templatePath);
            }

            using var database = new AppDatabase(databasePath);
            database.SaveEmployee(new Employee("MA001", "Nicolai", true, "Vollzeit", 1));
            database.SaveEmployee(new Employee("MA002", "Inaktiv", false, "Vollzeit", 2));
            database.SaveSettings(new DienstplanSettings
            {
                Shift1Start = new TimeSpan(13, 0, 0),
                Shift1End = new TimeSpan(18, 30, 0),
                Shift2Start = new TimeSpan(18, 0, 0),
                Shift2End = TimeSpan.Zero,
                FridaySaturdayShift2End = new TimeSpan(1, 0, 0),
                VacationHours = 8m,
                SickHours = 8m
            });

            var date = new DateOnly(2027, 1, 4);
            database.SaveShift(new ShiftAssignment
            {
                Date = date,
                Shift = ShiftType.Shift1,
                EmployeeId = "MA001",
                Kind = AssignmentKind.Work
            });
            database.SaveShift(new ShiftAssignment
            {
                Date = date,
                Shift = ShiftType.Shift2,
                EmployeeId = "MA002",
                Kind = AssignmentKind.Work
            });
            database.ReplaceEmployeeDayAssignments(
                date,
                date,
                new[]
                {
                    new EmployeeDayAssignment(date, "MA001", ShiftType.Shift1, AssignmentKind.Work),
                    new EmployeeDayAssignment(date, "MA002", ShiftType.Shift2, AssignmentKind.Work)
                });

            var vacationDate = new DateOnly(2027, 1, 5);
            database.SaveShift(new ShiftAssignment
            {
                Date = vacationDate,
                Shift = ShiftType.Shift1,
                EmployeeId = "MA001",
                Kind = AssignmentKind.Vacation
            });
            database.ReplaceEmployeeDayAssignments(
                vacationDate,
                vacationDate,
                new[]
                {
                    new EmployeeDayAssignment(vacationDate, "MA001", ShiftType.Shift1, AssignmentKind.Vacation)
                });

            var exporter = new ExcelExporter(database);
            var result = exporter.Export(
                new DateOnly(2027, 1, 1),
                new DateOnly(2027, 1, 31),
                outputPath,
                templatePath);

            Assert.True(File.Exists(result.OutputPath));
            using var workbook = new XLWorkbook(outputPath);
            Assert.Contains(workbook.Worksheets, sheet => sheet.Name == "Januar");

            var january = workbook.Worksheet("Januar");
            Assert.Equal("Nicolai", january.Cell(2, 2).GetString());
            Assert.False(january.Column(2).IsHidden);
            Assert.True(january.Column(5).IsHidden);
            Assert.Equal(new TimeSpan(13, 0, 0), january.Cell(6, 2).GetTimeSpan());
            Assert.Equal(new TimeSpan(18, 30, 0), january.Cell(6, 3).GetTimeSpan());
            Assert.Equal(5.5d, january.Cell(6, 4).GetDouble());
            Assert.Equal(XLColor.LightGreen, january.Cell(6, 2).Style.Fill.BackgroundColor);
            Assert.Equal(XLColor.LightBlue, january.Cell(6, 3).Style.Fill.BackgroundColor);
            Assert.Equal("Urlaub", january.Cell(7, 2).GetString());
            Assert.Equal(8d, january.Cell(7, 4).GetDouble());
            Assert.Equal(5.5d, january.Cell(6, 41).GetDouble());
            Assert.Equal(13.5d, january.Cell(39, 2).GetDouble());
        }
        finally
        {
            foreach (var path in new[] { databasePath, outputPath, templatePath })
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
        }
    }
}
