namespace Dienstplan.Core.Tests;

public class ShiftPlanEngineTests
{
    [Fact]
    public void StandardWeekdayTimesAreResolved()
    {
        var engine = new ShiftPlanEngine(new DienstplanSettings());
        var monday = new DateOnly(2026, 12, 7);

        var shift1 = engine.Resolve(monday, ShiftType.Shift1);
        var shift2 = engine.Resolve(monday, ShiftType.Shift2);

        Assert.Equal(new TimeSpan(13, 0, 0), shift1.Start);
        Assert.Equal(new TimeSpan(18, 30, 0), shift1.End);
        Assert.Equal(new TimeSpan(18, 0, 0), shift2.Start);
        Assert.Equal(TimeSpan.Zero, shift2.End);
        Assert.True(shift2.EndsNextDay);
    }

    [Fact]
    public void FridayAndSaturdayShift2EndsAtOneAm()
    {
        var engine = new ShiftPlanEngine(new DienstplanSettings());

        Assert.Equal(new TimeSpan(1, 0, 0),
            engine.Resolve(new DateOnly(2026, 12, 11), ShiftType.Shift2).End);
        Assert.Equal(new TimeSpan(1, 0, 0),
            engine.Resolve(new DateOnly(2026, 12, 12), ShiftType.Shift2).End);
    }

    [Fact]
    public void SchoolCinemaWeekStartsShift1AtEight()
    {
        var engine = new ShiftPlanEngine(
            new DienstplanSettings(),
            new[] { new SchoolCinemaPeriod(new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 13)) });

        Assert.Equal(new TimeSpan(8, 0, 0),
            engine.Resolve(new DateOnly(2026, 12, 9), ShiftType.Shift1).Start);
    }

    [Fact]
    public void ManualShift1EndUpdatesAutomaticShift2Start()
    {
        var engine = new ShiftPlanEngine(new DienstplanSettings());
        var date = new DateOnly(2026, 12, 7);
        var shift1 = new ShiftAssignment
        {
            Date = date,
            Shift = ShiftType.Shift1,
            ManualEnd = new TimeSpan(19, 0, 0),
            EndIsManual = true
        };
        var shift2 = new ShiftAssignment
        {
            Date = date,
            Shift = ShiftType.Shift2
        };

        Assert.Equal(new TimeSpan(18, 30, 0),
            engine.Resolve(date, ShiftType.Shift2, shift2, shift1).Start);
    }

    [Fact]
    public void ManualShift2StartIsNotOverwritten()
    {
        var engine = new ShiftPlanEngine(new DienstplanSettings());
        var shift2 = new ShiftAssignment
        {
            Date = new DateOnly(2026, 12, 7),
            Shift = ShiftType.Shift2,
            ManualStart = new TimeSpan(17, 45, 0),
            StartIsManual = true
        };

        Assert.Equal(new TimeSpan(17, 45, 0),
            engine.Resolve(shift2.Date, ShiftType.Shift2, shift2).Start);
    }

    [Fact]
    public void WeekendPairIsOnlyAddedToEmptyComplementarySlot()
    {
        var engine = new ShiftPlanEngine(new DienstplanSettings());
        var date = new DateOnly(2026, 12, 12);
        var source = new ShiftAssignment
        {
            Date = date,
            Shift = ShiftType.Shift1,
            EmployeeId = "MA001"
        };
        var complement = new ShiftAssignment
        {
            Date = date,
            Shift = ShiftType.Shift2
        };
        var existing = new[]
        {
            source,
            new ShiftAssignment
            {
                Date = date,
                Shift = ShiftType.Shift2,
                EmployeeId = "MA002"
            }
        };

        Assert.False(engine.TryAddWeekendPair(existing, source, "MA002", complement, out var result));
        Assert.Equal(2, result.Count);
    }

    [Fact]
    public void VacationSickAndWorkAreSeparatedInDayAndPeriodTotals()
    {
        var settings = new DienstplanSettings();
        var engine = new ShiftPlanEngine(settings);
        var date = new DateOnly(2026, 12, 7);
        var assignments = new[]
        {
            new ShiftAssignment
            {
                Date = date,
                Shift = ShiftType.Shift1,
                EmployeeId = "MA001",
                Kind = AssignmentKind.Work
            },
            new ShiftAssignment
            {
                Date = date,
                Shift = ShiftType.Shift2,
                EmployeeId = "MA002",
                Kind = AssignmentKind.Vacation
            },
            new ShiftAssignment
            {
                Date = date,
                Shift = ShiftType.Shift2,
                EmployeeId = "MA003",
                Kind = AssignmentKind.Sick
            }
        };
        var resolved = new[]
        {
            engine.Resolve(date, ShiftType.Shift1),
            engine.Resolve(date, ShiftType.Shift2)
        };
        var calculator = new HoursCalculator(settings);

        var day = calculator.CalculateDay(date, assignments, resolved);
        var period = calculator.CalculatePeriod(new[] { day });

        Assert.Equal(5.5m, day.WorkedHours);
        Assert.Equal(8m, day.VacationHours);
        Assert.Equal(8m, day.SickHours);
        Assert.Equal(21.5m, day.TotalHours);
        Assert.Equal(5.5m, period.WorkedHours);
        Assert.Equal(8m, period.VacationHours);
        Assert.Equal(8m, period.SickHours);
        Assert.Equal(21.5m, period.TotalHours);
    }

    [Fact]
    public void MissingEventTimeCreatesWarning()
    {
        var engine = new ShiftPlanEngine(new DienstplanSettings());
        var date = new DateOnly(2026, 12, 7);
        var shift1 = new ShiftAssignment { Date = date, Shift = ShiftType.Shift1 };
        var shift2 = new ShiftAssignment { Date = date, Shift = ShiftType.Shift2 };

        var warnings = engine.GetRuleWarnings(
            date,
            shift1,
            shift2,
            new[] { new SpecialEvent { Date = date, StartTime = null } });

        Assert.Contains(warnings, warning =>
            warning.Shift is null &&
            warning.Message.Contains("Fehlende Uhrzeit"));
    }

    [Fact]
    public void EventInOverlapMarksBothShifts()
    {
        var engine = new ShiftPlanEngine(new DienstplanSettings());
        var date = new DateOnly(2026, 12, 7);
        var shift1 = new ShiftAssignment
        {
            Date = date,
            Shift = ShiftType.Shift1,
            EmployeeId = "MA001"
        };
        var shift2 = new ShiftAssignment
        {
            Date = date,
            Shift = ShiftType.Shift2,
            EmployeeId = "MA002"
        };

        var warnings = engine.GetRuleWarnings(
            date,
            shift1,
            shift2,
            new[] { new SpecialEvent { Date = date, StartTime = new TimeSpan(18, 15, 0) } });

        Assert.DoesNotContain(warnings, warning =>
            warning.Message.Contains("außerhalb"));
    }

    [Fact]
    public void ManualTimeDeviationAboveThresholdCreatesWarning()
    {
        var settings = new DienstplanSettings { WarningThresholdMinutes = 30 };
        var engine = new ShiftPlanEngine(settings);
        var date = new DateOnly(2027, 1, 7);
        var shift1 = new ShiftAssignment
        {
            Date = date,
            Shift = ShiftType.Shift1,
            ManualStart = new TimeSpan(13, 31, 0),
            StartIsManual = true
        };
        var shift2 = new ShiftAssignment { Date = date, Shift = ShiftType.Shift2 };

        var warnings = engine.GetRuleWarnings(date, shift1, shift2, Array.Empty<SpecialEvent>());

        Assert.Contains(warnings, warning =>
            warning.Shift == ShiftType.Shift1 &&
            warning.Message.Contains("Zeitabweichung"));
    }

    [Fact]
    public void ShiftTimeDeviationIsInfoWhileStructuralProblemsAreWarnings()
    {
        var engine = new ShiftPlanEngine(new DienstplanSettings { WarningThresholdMinutes = 30 });
        var date = new DateOnly(2027, 1, 7);
        var shift1 = new ShiftAssignment
        {
            Date = date,
            Shift = ShiftType.Shift1,
            ManualStart = new TimeSpan(13, 31, 0),
            StartIsManual = true
        };
        var shift2 = new ShiftAssignment { Date = date, Shift = ShiftType.Shift2 };

        var warnings = engine.GetRuleWarnings(
            date, shift1, shift2, new[] { new SpecialEvent { Date = date, StartTime = null } });

        Assert.Equal(RuleSeverity.Info, Assert.Single(warnings, w => w.Message.Contains("Zeitabweichung")).Severity);
        Assert.Equal(RuleSeverity.Warning, Assert.Single(warnings, w => w.Message.Contains("Fehlende Uhrzeit")).Severity);
        Assert.Equal(RuleSeverity.Warning, new RuleWarning(date, null, "neu").Severity);
    }
}
