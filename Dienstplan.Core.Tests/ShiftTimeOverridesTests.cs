using ClosedXML.Excel;

namespace Dienstplan.Core.Tests;

public class ShiftTimeOverridesTests
{
    private static readonly DateOnly Monday = new(2027, 1, 4);
    private static readonly ShiftPlanEngine Engine = new(new DienstplanSettings());

    private static (Func<DateOnly, ShiftType, ShiftAssignment> Get, Dictionary<ShiftType, ShiftAssignment> Store) Shifts()
    {
        var store = new Dictionary<ShiftType, ShiftAssignment>();
        return ((d, s) => store.TryGetValue(s, out var found) ? found : new ShiftAssignment { Date = d, Shift = s }, store);
    }

    private static ShiftAssignment Create(Dictionary<ShiftType, ShiftAssignment> store, DateOnly date, ShiftType shift)
    {
        if (!store.TryGetValue(shift, out var found))
            store[shift] = found = new ShiftAssignment { Date = date, Shift = shift };
        return found;
    }

    [Fact]
    public void LabelShowsOnlyChangedBoundary()
    {
        var (get, store) = Shifts();
        Assert.Equal("", ShiftTimeOverrides.FormatLabel(ShiftTimeOverrides.Describe(Engine, Monday, ShiftType.Shift1, get)));

        var span = ShiftTimeOverrides.Describe(Engine, Monday, ShiftType.Shift1, get);
        ShiftTimeOverrides.Apply(ShiftType.Shift1, Monday, span, new TimeSpan(14, 0, 0), null, (d, s) => Create(store, d, s));
        Assert.Equal("ab 14:00", ShiftTimeOverrides.FormatLabel(ShiftTimeOverrides.Describe(Engine, Monday, ShiftType.Shift1, get)));

        ShiftTimeOverrides.Apply(ShiftType.Shift1, Monday, span, null, new TimeSpan(19, 0, 0), (d, s) => Create(store, d, s));
        Assert.Equal("bis 19:00", ShiftTimeOverrides.FormatLabel(ShiftTimeOverrides.Describe(Engine, Monday, ShiftType.Shift1, get)));

        ShiftTimeOverrides.Apply(ShiftType.Shift1, Monday, span, new TimeSpan(14, 0, 0), new TimeSpan(19, 0, 0), (d, s) => Create(store, d, s));
        Assert.Equal("14:00–19:00", ShiftTimeOverrides.FormatLabel(ShiftTimeOverrides.Describe(Engine, Monday, ShiftType.Shift1, get)));
    }

    [Fact]
    public void Shift2StartDerivedFromShift1EndIsLabelledAuto()
    {
        var (get, store) = Shifts();
        var span1 = ShiftTimeOverrides.Describe(Engine, Monday, ShiftType.Shift1, get);
        ShiftTimeOverrides.Apply(ShiftType.Shift1, Monday, span1, null, new TimeSpan(19, 30, 0), (d, s) => Create(store, d, s));

        var span2 = ShiftTimeOverrides.Describe(Engine, Monday, ShiftType.Shift2, get);

        Assert.Equal(new TimeSpan(19, 0, 0), span2.AutoStart);
        Assert.True(span2.StartIsDerived);
        Assert.False(span2.HasOverride);
        Assert.Equal("ab 19:00 (auto)", ShiftTimeOverrides.FormatLabel(span2));
    }

    [Fact]
    public void ManualShift2StartIsNotLabelledAuto()
    {
        var (get, store) = Shifts();
        var span1 = ShiftTimeOverrides.Describe(Engine, Monday, ShiftType.Shift1, get);
        ShiftTimeOverrides.Apply(ShiftType.Shift1, Monday, span1, null, new TimeSpan(19, 30, 0), (d, s) => Create(store, d, s));
        var span2 = ShiftTimeOverrides.Describe(Engine, Monday, ShiftType.Shift2, get);
        ShiftTimeOverrides.Apply(ShiftType.Shift2, Monday, span2, new TimeSpan(18, 0, 0), null, (d, s) => Create(store, d, s));

        var label = ShiftTimeOverrides.FormatLabel(ShiftTimeOverrides.Describe(Engine, Monday, ShiftType.Shift2, get));

        Assert.Equal("ab 18:00", label);
    }

    [Fact]
    public void ResettingOrEnteringAutomaticTimesRemovesOverride()
    {
        var (get, store) = Shifts();
        var span = ShiftTimeOverrides.Describe(Engine, Monday, ShiftType.Shift1, get);
        ShiftTimeOverrides.Apply(ShiftType.Shift1, Monday, span, new TimeSpan(14, 0, 0), new TimeSpan(19, 0, 0), (d, s) => Create(store, d, s));

        ShiftTimeOverrides.Apply(ShiftType.Shift1, Monday, span, span.AutoStart, null, (d, s) => Create(store, d, s));

        Assert.False(store[ShiftType.Shift1].StartIsManual);
        Assert.Null(store[ShiftType.Shift1].ManualStart);
        Assert.False(store[ShiftType.Shift1].EndIsManual);
        Assert.False(ShiftTimeOverrides.Describe(Engine, Monday, ShiftType.Shift1, get).HasOverride);
    }

    [Fact]
    public void BothUsesStartOfShift1AndEndOfShift2()
    {
        var (get, store) = Shifts();
        var span = ShiftTimeOverrides.Describe(Engine, Monday, ShiftType.Both, get);
        Assert.Equal(new TimeSpan(13, 0, 0), span.AutoStart);
        Assert.Equal(TimeSpan.Zero, span.AutoEnd);

        ShiftTimeOverrides.Apply(ShiftType.Both, Monday, span, new TimeSpan(12, 0, 0), new TimeSpan(23, 0, 0), (d, s) => Create(store, d, s));

        Assert.True(store[ShiftType.Shift1].StartIsManual);
        Assert.False(store[ShiftType.Shift1].EndIsManual);
        Assert.False(store[ShiftType.Shift2].StartIsManual);
        Assert.True(store[ShiftType.Shift2].EndIsManual);
        Assert.Equal("12:00–23:00", ShiftTimeOverrides.FormatLabel(ShiftTimeOverrides.Describe(Engine, Monday, ShiftType.Both, get)));
    }

    [Theory]
    [InlineData("", null, null, true)]
    [InlineData("14:00-19:00", "14:00", "19:00", true)]
    [InlineData("13:00-+19:00", null, "19:00", true)]
    [InlineData("-19:00", null, "19:00", true)]
    [InlineData("14:00–", "14:00", null, true)]
    [InlineData("abc", null, null, false)]
    [InlineData("25:00-19:00", null, null, false)]
    public void ParsesRangeAgainstAutomaticTimes(string text, string? start, string? end, bool ok)
    {
        var span = new ShiftTimeSpan(new TimeSpan(13, 0, 0), new TimeSpan(18, 30, 0), null, null);

        Assert.Equal(ok, ShiftTimeOverrides.TryParseRange(text, span, out var parsedStart, out var parsedEnd));
        if (!ok)
            return;
        Assert.Equal(start is null ? null : TimeSpan.Parse(start), parsedStart);
        Assert.Equal(end is null ? null : TimeSpan.Parse(end), parsedEnd);
    }

    [Fact]
    public void HoursAndBothRespectOverrides()
    {
        var settings = new DienstplanSettings();
        var shift1 = new ShiftAssignment { Date = Monday, Shift = ShiftType.Shift1, ManualStart = new TimeSpan(14, 0, 0), StartIsManual = true };
        var shift2 = new ShiftAssignment { Date = Monday, Shift = ShiftType.Shift2, ManualEnd = new TimeSpan(23, 0, 0), EndIsManual = true };
        var resolved = new[]
        {
            Engine.Resolve(Monday, ShiftType.Shift1, shift1),
            Engine.Resolve(Monday, ShiftType.Shift2, shift2, shift1)
        };
        var calculator = new HoursCalculator(settings);

        decimal Worked(ShiftType type) => calculator.CalculateDay(Monday,
            new[] { new ShiftAssignment { Date = Monday, Shift = type, EmployeeId = "MA001" } }, resolved).WorkedHours;

        Assert.Equal(4.5m, Worked(ShiftType.Shift1));
        Assert.Equal(5m, Worked(ShiftType.Shift2));
        Assert.Equal(9m, Worked(ShiftType.Both));
    }

    [Fact]
    public void DatabaseKeepsOverridesAndLegacyRowsWithoutThem()
    {
        var path = Path.Combine(Path.GetTempPath(), $"dienstplan-times-{Guid.NewGuid():N}.db");
        try
        {
            using var database = new AppDatabase(path);
            database.SaveShift(new ShiftAssignment { Date = Monday, Shift = ShiftType.Shift1 });
            database.SaveShift(new ShiftAssignment
            {
                Date = Monday,
                Shift = ShiftType.Shift2,
                ManualEnd = new TimeSpan(23, 0, 0),
                EndIsManual = true
            });

            var loaded = database.LoadShifts(Monday, Monday);
            Assert.False(loaded.Single(s => s.Shift == ShiftType.Shift1).StartIsManual);
            Assert.Equal(new TimeSpan(23, 0, 0), loaded.Single(s => s.Shift == ShiftType.Shift2).ManualEnd);

            var reset = loaded.Single(s => s.Shift == ShiftType.Shift2);
            ShiftTimeOverrides.SetTimes(reset, null, null);
            database.SaveShift(reset);
            Assert.False(database.LoadShifts(Monday, Monday).Single(s => s.Shift == ShiftType.Shift2).EndIsManual);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public void ExportUsesOverridesForSingleShiftAndBoth()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"dienstplan-times-{Guid.NewGuid():N}.db");
        var outputPath = Path.Combine(Path.GetTempPath(), $"dienstplan-times-{Guid.NewGuid():N}.xlsx");
        try
        {
            using (var database = new AppDatabase(databasePath))
            {
                database.SaveEmployee(new Employee("MA001", "Eins", true, "Vollzeit", 1));
                database.SaveEmployee(new Employee("MA002", "Zwei", true, "Vollzeit", 2));
                // Slot-Zeilen ohne Mitarbeiter, wie sie die Oberfläche speichert
                database.SaveShift(new ShiftAssignment
                {
                    Date = Monday, Shift = ShiftType.Shift1, ManualStart = new TimeSpan(14, 0, 0), StartIsManual = true
                });
                database.SaveShift(new ShiftAssignment
                {
                    Date = Monday, Shift = ShiftType.Shift2, ManualEnd = new TimeSpan(23, 0, 0), EndIsManual = true
                });
                database.ReplaceEmployeeDayAssignments(Monday, Monday, new[]
                {
                    new EmployeeDayAssignment(Monday, "MA001", ShiftType.Shift1, AssignmentKind.Work),
                    new EmployeeDayAssignment(Monday, "MA002", ShiftType.Both, AssignmentKind.Work)
                });

                new ExcelExporter(database).Export(new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31), outputPath, null);
            }

            using var workbook = new XLWorkbook(outputPath);
            var january = workbook.Worksheet("Januar");
            Assert.Equal(new TimeSpan(14, 0, 0), january.Cell(6, 2).GetTimeSpan());
            Assert.Equal(new TimeSpan(18, 30, 0), january.Cell(6, 3).GetTimeSpan());
            Assert.Equal(4.5d, january.Cell(6, 4).GetDouble());
            Assert.Equal(new TimeSpan(14, 0, 0), january.Cell(6, 5).GetTimeSpan());
            Assert.Equal(new TimeSpan(23, 0, 0), january.Cell(6, 6).GetTimeSpan());
            Assert.Equal(9d, january.Cell(6, 7).GetDouble());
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
