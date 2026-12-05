namespace Dienstplan.Core;

public enum ShiftType
{
    Shift1,
    Shift2
}

public enum AssignmentKind
{
    Work,
    Vacation,
    Sick
}

public sealed record Employee(
    string Id,
    string Name,
    bool Active,
    string Role,
    int Order,
    string Email = "");

public sealed class DienstplanSettings
{
    public TimeSpan Shift1Start { get; set; } = new(13, 0, 0);
    public TimeSpan Shift1End { get; set; } = new(18, 30, 0);
    public TimeSpan Shift2Start { get; set; } = new(18, 0, 0);
    public TimeSpan Shift2End { get; set; } = TimeSpan.Zero;
    public TimeSpan FridaySaturdayShift2End { get; set; } = new(1, 0, 0);
    public TimeSpan SchoolCinemaShift1Start { get; set; } = new(8, 0, 0);
    public decimal VacationHours { get; set; } = 8m;
    public decimal SickHours { get; set; } = 8m;
}

public sealed record SchoolCinemaPeriod(DateOnly From, DateOnly To);

public sealed record Holiday(string Name, DateOnly From, DateOnly To, bool Manual);

public sealed class ShiftAssignment
{
    public DateOnly Date { get; init; }
    public ShiftType Shift { get; init; }
    public string? EmployeeId { get; set; }
    public AssignmentKind Kind { get; set; } = AssignmentKind.Work;
    public TimeSpan? ManualStart { get; set; }
    public TimeSpan? ManualEnd { get; set; }
    public bool StartIsManual { get; set; }
    public bool EndIsManual { get; set; }

    public TimeSpan Start => ManualStart ?? throw new InvalidOperationException("The resolved start must be provided by the planning engine.");
    public TimeSpan End => ManualEnd ?? throw new InvalidOperationException("The resolved end must be provided by the planning engine.");
}

public sealed record ResolvedShift(
    DateOnly Date,
    ShiftType Shift,
    TimeSpan Start,
    TimeSpan End,
    bool EndsNextDay);
