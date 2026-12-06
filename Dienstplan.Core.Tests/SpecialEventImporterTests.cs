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
}
