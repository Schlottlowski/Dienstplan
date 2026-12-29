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

public class ExcelExporterMacroTemplateTests
{
    [Fact]
    public void ExportFromMacroTemplateProducesPlainXlsx()
    {
        var template = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "Dienstplan_Template_Makros_Repariert.xlsm"));
        if (!File.Exists(template))
            return;

        var databasePath = Path.Combine(Path.GetTempPath(), $"dienstplan-export-{Guid.NewGuid():N}.db");
        var outputPath = Path.Combine(Path.GetTempPath(), $"dienstplan-export-{Guid.NewGuid():N}.xlsx");
        try
        {
            using var database = new AppDatabase(databasePath);
            database.SaveEmployee(new Employee("MA001", "Nicolai", true, "Vollzeit", 1));
            new ExcelExporter(database).Export(new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31), outputPath, template);

            using (var zip = System.IO.Compression.ZipFile.OpenRead(outputPath))
            {
                Assert.DoesNotContain(zip.Entries, e => e.FullName.Contains("vbaProject", StringComparison.OrdinalIgnoreCase));
                using var contentTypes = new StreamReader(zip.GetEntry("[Content_Types].xml")!.Open());
                var text = contentTypes.ReadToEnd();
                Assert.DoesNotContain("macroEnabled", text);
                Assert.DoesNotContain("vbaProject", text);
            }

            using var workbook = new XLWorkbook(outputPath);
            Assert.DoesNotContain(
                workbook.Worksheets.SelectMany(s => s.CellsUsed(XLCellsUsedOptions.All)),
                c => c.HasFormula);
        }
        finally
        {
            foreach (var path in new[] { databasePath, outputPath })
                if (File.Exists(path))
                    File.Delete(path);
        }
    }
}

public class ExportPeriodTests
{
    [Fact]
    public void DefaultCoversCurrentAndNextMonth()
    {
        var period = ExportPeriod.Default(new DateOnly(2026, 12, 27));
        Assert.Equal(new DateOnly(2026, 12, 1), period.From);
        Assert.Equal(new DateOnly(2027, 1, 31), period.To);
    }

    [Fact]
    public void FullYearAndCustomNormalizeToWholeMonths()
    {
        var year = ExportPeriod.FullYear(2027);
        Assert.Equal(12, year.MonthCount);
        var custom = ExportPeriod.Custom(new DateOnly(2027, 2, 15), new DateOnly(2027, 3, 3));
        Assert.Equal(new DateOnly(2027, 2, 1), custom.From);
        Assert.Equal(new DateOnly(2027, 3, 31), custom.To);
    }

    [Fact]
    public void CustomRejectsInvalidRanges()
    {
        Assert.Throws<ArgumentException>(() =>
            ExportPeriod.Custom(new DateOnly(2027, 3, 1), new DateOnly(2027, 2, 1)));
        Assert.Throws<ArgumentException>(() =>
            ExportPeriod.Custom(new DateOnly(2027, 1, 1), new DateOnly(2028, 1, 1)));
    }
}

public class ExcelExporterContentTests
{
    [Fact]
    public void ExportSeparatesWorkedFromCreditsAndIncludesEvents()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"dienstplan-export-{Guid.NewGuid():N}.db");
        var outputPath = Path.Combine(Path.GetTempPath(), $"dienstplan-export-{Guid.NewGuid():N}.xlsx");
        try
        {
            using var database = new AppDatabase(databasePath);
            database.SaveEmployee(new Employee("MA001", "Nicolai", true, "Vollzeit", 1));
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

            var kinds = new[] { AssignmentKind.Work, AssignmentKind.Vacation, AssignmentKind.Sick };
            for (var i = 0; i < kinds.Length; i++)
            {
                var date = new DateOnly(2027, 1, 4).AddDays(i);
                database.SaveShift(new ShiftAssignment
                {
                    Date = date,
                    Shift = ShiftType.Shift1,
                    EmployeeId = "MA001",
                    Kind = kinds[i]
                });
                database.ReplaceEmployeeDayAssignments(
                    date,
                    date,
                    new[] { new EmployeeDayAssignment(date, "MA001", ShiftType.Shift1, kinds[i]) });
            }

            database.SaveSpecialEvent(new SpecialEvent
            {
                SourceKey = "manual-test",
                Date = new DateOnly(2027, 1, 4),
                StartTime = new TimeSpan(14, 0, 0),
                ImportedStartTime = new TimeSpan(14, 0, 0),
                Kind = "Filmgespräch",
                Cinema = "Kino 1",
                Remarks = "Gast kommt",
                ManualFieldsJson = "[]",
                ImportedSnapshotJson = "{}"
            });

            var result = new ExcelExporter(database).Export(
                new DateOnly(2026, 12, 1),
                new DateOnly(2027, 1, 31),
                outputPath);

            Assert.Equal(2, result.MonthCount);
            using var workbook = new XLWorkbook(outputPath);
            Assert.Equal(new[] { "Januar", "Dezember" }, workbook.Worksheets.Select(s => s.Name).ToArray());

            var january = workbook.Worksheet("Januar");
            Assert.Equal(5.5d, january.Cell(6, 41).GetDouble());
            Assert.Equal(8d, january.Cell(7, 41).GetDouble());
            Assert.Equal(8d, january.Cell(8, 41).GetDouble());
            Assert.Equal(5.5d, january.Cell(6, 42).GetDouble());
            Assert.Equal(0d, january.Cell(7, 42).GetDouble());
            Assert.Equal(21.5d, january.Cell(34, 4).GetDouble());
            Assert.Equal(21.5d, january.Cell(34, 41).GetDouble());
            Assert.Equal(5.5d, january.Cell(34, 42).GetDouble());

            Assert.Equal(21.5d, january.Cell(39, 2).GetDouble());
            Assert.Equal(5.5d, january.Cell(39, 3).GetDouble());
            Assert.Equal(8d, january.Cell(39, 4).GetDouble());
            Assert.Equal(8d, january.Cell(39, 5).GetDouble());
            Assert.Equal(21.5d, january.Cell(40, 2).GetDouble());

            Assert.Contains("Filmgespräch", january.Cell(6, 43).GetString());
            Assert.Contains("Gast kommt", january.Cell(6, 43).GetString());
            Assert.Equal("Sonderveranstaltungen", january.Cell(42, 1).GetString());
            Assert.Equal("Filmgespräch", january.Cell(43, 3).GetString());
            Assert.Equal("14:00", january.Cell(43, 2).GetString());
        }
        finally
        {
            foreach (var path in new[] { databasePath, outputPath })
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
        }
    }

    [Fact]
    public void ExportRejectsMoreThanTwelveMonths()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"dienstplan-export-{Guid.NewGuid():N}.db");
        try
        {
            using var database = new AppDatabase(databasePath);
            Assert.Throws<ArgumentException>(() => new ExcelExporter(database).Export(
                new DateOnly(2027, 1, 1),
                new DateOnly(2028, 1, 31),
                Path.Combine(Path.GetTempPath(), "unused.xlsx")));
        }
        finally
        {
            if (File.Exists(databasePath))
                File.Delete(databasePath);
        }
    }
}
