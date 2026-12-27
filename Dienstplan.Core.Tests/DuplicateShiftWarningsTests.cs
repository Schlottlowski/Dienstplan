namespace Dienstplan.Core.Tests;

public class DuplicateShiftWarningsTests
{
    private static readonly DateOnly Monday = new(2027, 1, 4);
    private static readonly DateOnly Saturday = new(2027, 1, 9);

    private static IReadOnlyList<RuleWarning> Find(DateOnly date, params EmployeeDayAssignment[] assignments)
        => DuplicateShiftWarnings.Find(date, assignments, id => id);

    private static EmployeeDayAssignment Work(DateOnly date, string id, ShiftType shift)
        => new(date, id, shift, AssignmentKind.Work);

    [Fact]
    public void SameShiftForTwoEmployeesWarns()
    {
        var warning = Assert.Single(Find(Monday,
            Work(Monday, "B", ShiftType.Shift1), Work(Monday, "A", ShiftType.Shift1)));

        Assert.Equal(ShiftType.Shift1, warning.Shift);
        Assert.Equal("Schicht 1 doppelt vergeben: A, B", warning.Message);
    }

    [Fact]
    public void DistinctShiftsOrSingleBothDoNotWarn()
    {
        Assert.Empty(Find(Monday, Work(Monday, "A", ShiftType.Shift1), Work(Monday, "B", ShiftType.Shift2)));
        Assert.Empty(Find(Monday, Work(Monday, "A", ShiftType.Both)));
    }

    [Fact]
    public void BothOverlapsWithOtherEmployeeOnShift2()
    {
        var warning = Assert.Single(Find(Monday,
            Work(Monday, "A", ShiftType.Both), Work(Monday, "B", ShiftType.Shift2)));

        Assert.Equal(ShiftType.Shift2, warning.Shift);
    }

    [Fact]
    public void TwoBothEmployeesWarnForBothShifts()
    {
        var warnings = Find(Saturday, Work(Saturday, "A", ShiftType.Both), Work(Saturday, "B", ShiftType.Both));

        Assert.Equal(new ShiftType?[] { ShiftType.Shift1, ShiftType.Shift2 }, warnings.Select(item => item.Shift));
    }

    [Theory]
    [InlineData(AssignmentKind.Vacation)]
    [InlineData(AssignmentKind.Sick)]
    [InlineData(AssignmentKind.Blocked)]
    public void NonWorkEntriesAreIgnored(AssignmentKind kind)
    {
        Assert.Empty(Find(Monday,
            Work(Monday, "A", ShiftType.Shift1), new EmployeeDayAssignment(Monday, "B", ShiftType.Shift1, kind)));
    }

    [Fact]
    public void OtherDatesAndEmptyEmployeesAreIgnored()
    {
        Assert.Empty(Find(Monday,
            Work(Monday, "A", ShiftType.Shift1),
            Work(Monday.AddDays(1), "B", ShiftType.Shift1),
            new EmployeeDayAssignment(Monday, null, ShiftType.Shift1, AssignmentKind.Work)));
    }
}
