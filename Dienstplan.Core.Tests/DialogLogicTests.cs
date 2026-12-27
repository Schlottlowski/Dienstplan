namespace Dienstplan.Core.Tests;

public class DialogLogicTests
{
    private static readonly DateOnly Monday = new(2026, 12, 7);

    private static Func<DateOnly, ShiftType, ShiftAssignment> Getter(
        Dictionary<(DateOnly, ShiftType), ShiftAssignment> store)
        => (date, shift) => store.TryGetValue((date, shift), out var item)
            ? item
            : store[(date, shift)] = new ShiftAssignment { Date = date, Shift = shift };

    [Fact]
    public void ManualShift1EndListsDependentShift2Start()
    {
        var engine = new ShiftPlanEngine(new DienstplanSettings());
        var candidate = new Dictionary<(DateOnly, ShiftType), ShiftAssignment>
        {
            [(Monday, ShiftType.Shift1)] = new()
            {
                Date = Monday, Shift = ShiftType.Shift1,
                ManualEnd = new TimeSpan(19, 30, 0), EndIsManual = true
            }
        };

        var changes = ShiftTimeReconciliation.FindChanges(
            engine, Getter(new()), engine, Getter(candidate), Monday, Monday);

        Assert.Contains(changes, c => c.Shift == ShiftType.Shift1 && c.Boundary == ShiftBoundary.End &&
                                      c.OldTime == new TimeSpan(18, 30, 0) && c.NewTime == new TimeSpan(19, 30, 0));
        Assert.Contains(changes, c => c.Shift == ShiftType.Shift2 && c.Boundary == ShiftBoundary.Start &&
                                      c.NewTime == new TimeSpan(19, 0, 0));
    }

    [Fact]
    public void KeepOldTimesFreezesOnlyAutomaticBoundaries()
    {
        var engine = new ShiftPlanEngine(new DienstplanSettings());
        var candidate = new Dictionary<(DateOnly, ShiftType), ShiftAssignment>
        {
            [(Monday, ShiftType.Shift1)] = new()
            {
                Date = Monday, Shift = ShiftType.Shift1,
                ManualEnd = new TimeSpan(19, 30, 0), EndIsManual = true
            }
        };
        var getNew = Getter(candidate);
        var changes = ShiftTimeReconciliation.FindChanges(
            engine, Getter(new()), engine, getNew, Monday, Monday);

        var kept = ShiftTimeReconciliation.KeepOldTimes(changes, getNew);

        var shift1 = kept.Single(a => a.Shift == ShiftType.Shift1);
        var shift2 = kept.Single(a => a.Shift == ShiftType.Shift2);
        Assert.Equal(new TimeSpan(19, 30, 0), shift1.ManualEnd);
        Assert.True(shift2.StartIsManual);
        Assert.Equal(new TimeSpan(18, 0, 0), shift2.ManualStart);
        Assert.Equal(new TimeSpan(18, 0, 0), engine.Resolve(Monday, ShiftType.Shift2, shift2, shift1).Start);
    }

    [Fact]
    public void SettingsChangeKeepsManualTimesAndReportsAutomaticOnes()
    {
        var oldEngine = new ShiftPlanEngine(new DienstplanSettings());
        var newEngine = new ShiftPlanEngine(new DienstplanSettings { Shift1Start = new TimeSpan(12, 0, 0) });
        var store = new Dictionary<(DateOnly, ShiftType), ShiftAssignment>
        {
            [(Monday, ShiftType.Shift1)] = new()
            {
                Date = Monday, Shift = ShiftType.Shift1,
                ManualStart = new TimeSpan(14, 0, 0), StartIsManual = true
            }
        };

        var changes = ShiftTimeReconciliation.FindChanges(
            oldEngine, Getter(store), newEngine, Getter(store), Monday, Monday.AddDays(1));

        Assert.All(changes, c => Assert.Equal(Monday.AddDays(1), c.Date));
        Assert.Single(changes);
    }

    [Fact]
    public void StaffingWarningsCoverMissingAndIncompleteStaffing()
    {
        var today = Monday;

        var none = StaffingWarnings.Find(Monday, today, "", AssignmentKind.Work, "", AssignmentKind.Work);
        var past = StaffingWarnings.Find(Monday.AddDays(-1), today, "", AssignmentKind.Work, "", AssignmentKind.Work);
        var half = StaffingWarnings.Find(Monday, today, "a", AssignmentKind.Work, "", AssignmentKind.Work);
        var absent = StaffingWarnings.Find(Monday, today, "a", AssignmentKind.Work, "b", AssignmentKind.Vacation);
        var full = StaffingWarnings.Find(Monday, today, "a", AssignmentKind.Work, "b", AssignmentKind.Work);

        Assert.Equal("Keine Mitarbeiterzuordnung", Assert.Single(none).Message);
        Assert.Empty(past);
        Assert.Equal(ShiftType.Shift2, Assert.Single(half).Shift);
        Assert.Equal(ShiftType.Shift2, Assert.Single(absent).Shift);
        Assert.Empty(full);
    }

    [Fact]
    public void HolidaySummaryListsAddedRemovedAndKeepsManual()
    {
        var kept = new Holiday("Pfingsten", new DateOnly(2027, 5, 18), new DateOnly(2027, 5, 28), false);
        var removed = new Holiday("Alt", new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 2), false);
        var added = new Holiday("Sommer", new DateOnly(2027, 8, 1), new DateOnly(2027, 9, 13), false);
        var manual = new Holiday("Herbst", new DateOnly(2027, 11, 1), new DateOnly(2027, 11, 5), true);

        var summary = HolidayChangeSummary.Build(
            new[] { kept, removed, manual }, new[] { kept, added }, new[] { manual });

        Assert.Equal(added, Assert.Single(summary.Added));
        Assert.Equal(removed, Assert.Single(summary.Removed));
        Assert.Equal(1, summary.Unchanged);
        Assert.Equal(manual, Assert.Single(summary.ManualKept));
    }

    [Fact]
    public void SettingsDiffReportsOnlyChangedFields()
    {
        var after = new DienstplanSettings { SickHours = 7.5m };

        var diff = SettingsChangeLog.Diff(new DienstplanSettings(), after);

        var entry = Assert.Single(diff);
        Assert.Equal("Gutschrift Krank (Stunden)", entry.Field);
    }

    [Fact]
    public void DatabaseDeletesManualHolidayAndSchoolCinemaPeriod()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".sqlite");
        using (var db = new AppDatabase(path))
        {
            db.AddHoliday("Test", Monday, Monday.AddDays(3), true);
            db.AddSchoolCinemaPeriod("Schulkinowoche", Monday, Monday.AddDays(6));

            db.DeleteHoliday("Test", Monday, Monday.AddDays(3));
            db.DeleteSchoolCinemaPeriod(Monday, Monday.AddDays(6));

            Assert.Empty(db.LoadHolidays());
            Assert.Empty(db.LoadSchoolCinemaPeriods());
        }
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        File.Delete(path);
    }
}
