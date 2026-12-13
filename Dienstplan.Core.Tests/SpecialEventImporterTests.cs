using ClosedXML.Excel;

namespace Dienstplan.Core.Tests;

public class SpecialEventImporterTests
{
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
