using ClosedXML.Excel;

namespace Dienstplan.Core.Tests;

public class CellStateAndLogTests
{
    private static readonly DateOnly Monday = new(2026, 12, 7);
    private readonly ShiftPlanEngine _engine = new(new DienstplanSettings());

    private static SpecialEvent Event(DateOnly date, TimeSpan? time, string sourceKey = "k")
        => new() { SourceKey = sourceKey, Date = date, StartTime = time, Kind = "Premiere", Cinema = "Saal 1" };

    private IReadOnlyList<CellHint> Build(DateOnly date, params SpecialEvent[] events)
        => ShiftCellHints.Build(
            _engine,
            date,
            source => events.Where(e => e.Date == source).ToList(),
            (d, shift) => new ShiftAssignment { Date = d, Shift = shift });

    [Fact]
    public void PreparationIsSeparateStateInPreviousShiftEvenWhenUnstaffed()
    {
        var hints = Build(Monday.AddDays(-1), Event(Monday, new TimeSpan(15, 0, 0)));

        var preparation = Assert.Single(hints);
        Assert.Equal(CellHintKind.Preparation, preparation.Kind);
        Assert.Equal(ShiftType.Shift2, preparation.Shift);
        Assert.StartsWith("Vorbereitung:", preparation.Text);
        Assert.Contains("S2 ◷ Vorbereitung", ShiftCellHints.Format(hints));
    }

    [Fact]
    public void ManuallyCorrectedImportEventShowsImportNoteAlongsideEvent()
    {
        var item = Event(Monday, new TimeSpan(15, 0, 0));
        item.StartTimeIsManual = true;
        item.ImportedStartTime = new TimeSpan(14, 0, 0);
        item.ManualFieldsJson = "[\"Kind\"]";

        var hints = Build(Monday, item);

        var note = Assert.Single(hints, h => h.Kind == CellHintKind.ImportNote);
        Assert.Equal(ShiftType.Shift1, note.Shift);
        Assert.Equal("Korrektur: Uhrzeit, Art manuell (Import: 14:00)", note.Text);
        Assert.Contains(hints, h => h.Kind == CellHintKind.Event && h.Shift == ShiftType.Shift1);
    }

    [Fact]
    public void ManualAndUncorrectedEventsHaveNoImportNote()
    {
        var manual = Event(Monday, new TimeSpan(15, 0, 0), "manual-1");
        manual.ManualFieldsJson = "[\"Kind\"]";

        Assert.Null(ShiftCellHints.ImportNote(manual));
        Assert.Null(ShiftCellHints.ImportNote(Event(Monday, new TimeSpan(15, 0, 0))));
    }

    [Fact]
    public void MissingTimeWarnsAndManualShiftTimeIsMarked()
    {
        var hints = ShiftCellHints.Build(
            _engine,
            Monday,
            source => source == Monday ? new[] { Event(Monday, null) } : Array.Empty<SpecialEvent>(),
            (d, shift) => new ShiftAssignment { Date = d, Shift = shift, StartIsManual = shift == ShiftType.Shift2 });

        Assert.Contains(hints, h => h.Kind == CellHintKind.Warning && h.Text == "Uhrzeit fehlt (Premiere)");
        Assert.Contains(hints, h => h.Kind == CellHintKind.ManualTime && h.Shift == ShiftType.Shift2);
        Assert.StartsWith("⚠ Uhrzeit fehlt", ShiftCellHints.Format(hints));
        Assert.All(hints, h => Assert.Equal(
            h.Kind == CellHintKind.Warning ? RuleSeverity.Warning : RuleSeverity.Info, h.Severity));
        Assert.Contains(hints, h => h.Severity == RuleSeverity.Info);
    }

    [Fact]
    public void EventAssignmentIsWrittenToChangeLog()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"dienstplan-assign-{Guid.NewGuid():N}.sqlite");
        try
        {
            using var database = new AppDatabase(databasePath);
            EventAssignmentLog.Write(database, new[]
            {
                Event(Monday, new TimeSpan(15, 0, 0)),
                Event(Monday, null)
            });

            var entries = database.LoadChangeLog();
            Assert.Contains(entries, e =>
                e.Target == "06.12.2026 Schicht 2" && e.NewValue.StartsWith("Vorbereitung") &&
                e.ChangeKind == "automatisch" && e.Source == "Regel/Einstellung");
            Assert.Contains(entries, e => e.Target == "07.12.2026 Schicht 1" && e.NewValue.StartsWith("Premiere"));
            Assert.DoesNotContain(entries, e => e.NewValue.Contains("fehlt"));
        }
        finally
        {
            DeleteDatabase(databasePath);
        }
    }

    [Fact]
    public void ImportAndConflictResolutionAreLogged()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"dienstplan-importlog-{Guid.NewGuid():N}.sqlite");
        var workbookPath = Path.Combine(Path.GetTempPath(), $"dienstplan-importlog-{Guid.NewGuid():N}.xlsx");
        try
        {
            using var database = new AppDatabase(databasePath);
            var importer = new SpecialEventImporter(database);
            WriteSource(workbookPath, "Premiere", "18:30");
            var first = importer.Import(workbookPath);
            Assert.Single(first.ChangedEvents);
            Assert.Contains(database.LoadChangeLog(), e =>
                e.PreviousValue == "" && e.NewValue.StartsWith("neu importiert") && e.Source == "Excel-Import");

            var item = Assert.Single(database.LoadSpecialEvents());
            item.Kind = "Eigene Art";
            item.ManualFieldsJson = "[\"Kind\"]";
            database.SaveSpecialEvent(item);

            WriteSource(workbookPath, "Premiere", "19:00");
            var second = importer.Import(workbookPath);
            Assert.Single(second.ChangedEvents);
            Assert.Contains(database.LoadChangeLog(), e => e.PreviousValue == "18:30" && e.NewValue == "19:00");

            WriteSource(workbookPath, "Neue Art", "19:00");
            var third = importer.Import(workbookPath);
            Assert.Empty(third.ChangedEvents);
            importer.ApplyNewSourceValues(third.FieldConflicts);
            Assert.Contains(database.LoadChangeLog(), e =>
                e.PreviousValue == "Eigene Art" && e.NewValue == "Neue Art" && e.ChangeKind == "manuell");
        }
        finally
        {
            DeleteDatabase(databasePath);
            if (File.Exists(workbookPath)) File.Delete(workbookPath);
        }
    }

    private static void WriteSource(string path, string kind, string time)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Veranstaltungen");
        sheet.Cell("A1").Value = "Sa 12.12.2026";
        sheet.Cell("B1").Value = time;
        sheet.Cell("C1").Value = kind;
        workbook.SaveAs(path);
    }

    private static void DeleteDatabase(string path)
    {
        foreach (var file in new[] { path, path + "-wal", path + "-shm" })
            if (File.Exists(file)) File.Delete(file);
    }
}
