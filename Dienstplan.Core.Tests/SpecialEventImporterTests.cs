using ClosedXML.Excel;

namespace Dienstplan.Core.Tests;

public class SpecialEventImporterTests
{
    [Fact]
    public void ChangedSourceKeepsManualValueUntilConflictIsResolved()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"dienstplan-conflict-{Guid.NewGuid():N}.sqlite");
        var workbookPath = Path.Combine(Path.GetTempPath(), $"dienstplan-conflict-{Guid.NewGuid():N}.xlsx");
        try
        {
            using var database = new AppDatabase(databasePath);
            var importer = new SpecialEventImporter(database);
            WriteSource(workbookPath, "Premiere");
            importer.Import(workbookPath);

            var imported = Assert.Single(database.LoadSpecialEvents());
            imported.Kind = "Eigene Art";
            imported.ManualFieldsJson = "[\"Kind\"]";
            database.SaveSpecialEvent(imported);

            var unchanged = importer.Import(workbookPath);
            Assert.Empty(unchanged.FieldConflicts);

            WriteSource(workbookPath, "Neue Art");
            var result = importer.Import(workbookPath);
            var conflict = Assert.Single(result.FieldConflicts);
            Assert.Equal("Premiere", conflict.OriginalImportValue);
            Assert.Equal("Eigene Art", conflict.ManualValue);
            Assert.Equal("Neue Art", conflict.NewSourceValue);
            Assert.Equal("Eigene Art", Assert.Single(database.LoadSpecialEvents()).Kind);

            importer.ApplyNewSourceValues(result.FieldConflicts);
            var resolved = Assert.Single(database.LoadSpecialEvents());
            Assert.Equal("Neue Art", resolved.Kind);
            Assert.Equal("[]", resolved.ManualFieldsJson);
        }
        finally
        {
            foreach (var path in new[] { databasePath, databasePath + "-wal", databasePath + "-shm", workbookPath })
                if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void UnclearRowsAreReportedAndResolvedByOverrides()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"dienstplan-unclear-{Guid.NewGuid():N}.sqlite");
        var workbookPath = Path.Combine(Path.GetTempPath(), $"dienstplan-unclear-{Guid.NewGuid():N}.xlsx");
        try
        {
            using (var workbook = new XLWorkbook())
            {
                var sheet = workbook.Worksheets.Add("Veranstaltungen");
                sheet.Cell("A1").Value = "Sa 12.12.2026";
                sheet.Cell("C1").Value = "Premiere";
                sheet.Cell("A2").Value = "Anfang Januar";
                sheet.Cell("B2").Value = "19:00";
                sheet.Cell("C2").Value = "Lesung";
                sheet.Cell("A3").Value = "Irgendwann";
                sheet.Cell("C3").Value = "Quiz";
                workbook.SaveAs(workbookPath);
            }

            using var database = new AppDatabase(databasePath);
            var importer = new SpecialEventImporter(database);
            var first = importer.Import(workbookPath);

            Assert.Equal(1, first.ImportedCount);
            Assert.Equal(2, first.UnclearRows.Count);

            var lesung = first.UnclearRows.Single(r => r.Kind == "Lesung");
            var quiz = first.UnclearRows.Single(r => r.Kind == "Quiz");
            importer.SaveDateOverrides(new Dictionary<string, string>
            {
                [lesung.Fingerprint] = "05.01.2027",
                [quiz.Fingerprint] = ""
            });

            var second = importer.Import(workbookPath);

            Assert.Empty(second.UnclearRows);
            var events = database.LoadSpecialEvents();
            Assert.Equal(2, events.Count);
            var corrected = events.Single(e => e.Kind == "Lesung");
            Assert.Equal(new DateOnly(2027, 1, 5), corrected.Date);
            Assert.Equal(new TimeSpan(19, 0, 0), corrected.StartTime);
        }
        finally
        {
            foreach (var path in new[] { databasePath, databasePath + "-wal", databasePath + "-shm", workbookPath })
                if (File.Exists(path)) File.Delete(path);
        }
    }

    private static void WriteSource(string path, string kind)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Veranstaltungen");
        sheet.Cell("A1").Value = "Sa 12.12.2026";
        sheet.Cell("B1").Value = "18:30";
        sheet.Cell("C1").Value = kind;
        workbook.SaveAs(path);
    }

    [Fact]
    public void ParsesDateRangesAndTwoTimes()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Veranstaltungen");
        sheet.Cell("A1").Value = "Sa 12.12.2026 bis 13.12.2026";
        sheet.Cell("B1").Value = "18:30 Uhr\n21:00";
        sheet.Cell("C1").Value = "Kinopremiere";
        sheet.Cell("D1").Value = "Hauptkino";

        var events = SpecialEventImporter.ParseEvents(sheet);

        Assert.Equal(4, events.Count);
        Assert.All(events, e =>
        {
            Assert.Contains(e.Date, new[]
            {
                new DateOnly(2026, 12, 12),
                new DateOnly(2026, 12, 13)
            });
        });
        Assert.Equal(new TimeSpan(18, 30, 0), events[0].StartTime);
    }

    [Fact]
    public void PersistsSpecialEventsAndManualTime()
    {
        var databasePath = Path.Combine(
            Path.GetTempPath(),
            $"dienstplan-events-{Guid.NewGuid():N}.sqlite");

        try
        {
            using var database = new AppDatabase(databasePath);
            var importer = new SpecialEventImporter(database);
            var eventItem = new SpecialEvent
            {
                SourceKey = "1:2026-12-12:1",
                SourceRow = 1,
                PresentationIndex = 1,
                Date = new DateOnly(2026, 12, 12),
                StartTime = new TimeSpan(18, 30, 0),
                ImportedStartTime = new TimeSpan(18, 30, 0),
                StartTimeIsManual = true,
                Kind = "Premiere",
                Cinema = "Hauptkino"
            };

            database.SaveSpecialEvent(eventItem);
            var loaded = Assert.Single(database.LoadSpecialEvents());

            Assert.True(loaded.StartTimeIsManual);
            Assert.Equal(new TimeSpan(18, 30, 0), loaded.StartTime);
            Assert.Equal("Premiere", loaded.Kind);
            Assert.Equal("Hauptkino", loaded.Cinema);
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
    public void SeedsFourRepresentativeSpecialEvents()
    {
        var databasePath = Path.Combine(
            Path.GetTempPath(),
            $"dienstplan-event-seed-{Guid.NewGuid():N}.sqlite");

        try
        {
            using var database = new AppDatabase(databasePath);
            var reference = new DateOnly(2026, 12, 13);

            database.SeedSpecialEventExamples(reference);
            var events = database.LoadSpecialEvents();

            Assert.Equal(4, events.Count);
            Assert.Contains(events, e => e.Kind == "Kinopremiere" && e.Cinema == "Hauptkino");
            Assert.Contains(events, e => e.Kind == "Spätvorstellung" && e.StartTime == new TimeSpan(21, 15, 0));
            Assert.Contains(events, e => e.Kind == "Übergabe");
            Assert.Contains(events, e => e.Kind == "Filmfest");

            database.DeleteSpecialEvent(events[0].SourceKey, events[0].PresentationIndex);
            database.SeedSpecialEventExamples(reference);

            Assert.Equal(3, database.LoadSpecialEvents().Count);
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
    public void ExcelImportKeepsManuallyAddedSpecialEvents()
    {
            var databasePath = Path.Combine(
                Path.GetTempPath(),
                $"dienstplan-manual-event-{Guid.NewGuid():N}.sqlite");
            var workbookPath = Path.Combine(
                Path.GetTempPath(),
                $"dienstplan-empty-events-{Guid.NewGuid():N}.xlsx");

            try
            {
                using var database = new AppDatabase(databasePath);
                database.SaveSpecialEvent(new SpecialEvent
                {
                    SourceKey = "manual-" + Guid.NewGuid().ToString("N"),
                    PresentationIndex = 1,
                    Date = new DateOnly(2026, 12, 20),
                    StartTime = new TimeSpan(19, 30, 0),
                    ImportedStartTime = new TimeSpan(19, 30, 0),
                    StartTimeIsManual = true,
                    Kind = "Gesellschaftliche Veranstaltung",
                    Cinema = "Festsaal",
                    ManualFieldsJson = "[\"StartTime\",\"Kind\",\"Cinema\"]"
                });

                using (var workbook = new XLWorkbook())
                {
                    workbook.Worksheets.Add("Veranstaltungen");
                    workbook.SaveAs(workbookPath);
                }

                var importer = new SpecialEventImporter(database);
                importer.Import(workbookPath);

                var loaded = Assert.Single(database.LoadSpecialEvents());
                Assert.Equal("Gesellschaftliche Veranstaltung", loaded.Kind);
                Assert.Equal("Festsaal", loaded.Cinema);
                Assert.True(loaded.StartTimeIsManual);
            }
            finally
            {
                foreach (var path in new[]
                {
                    databasePath,
                    databasePath + "-wal",
                    databasePath + "-shm",
                    workbookPath
                })
                {
                    if (File.Exists(path))
                        File.Delete(path);
            }
        }
    }
}
