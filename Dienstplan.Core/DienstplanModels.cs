namespace Dienstplan.Core;

public enum ShiftType
{
    Shift1,
    Shift2,
    // Mitarbeiter übernimmt Schicht 1 und 2; nur in Mitarbeiter-Tageszuordnungen verwendet (neuer Wert, daher rückwärtskompatibel).
    Both
}

public static class ShiftTypeExtensions
{
    public static bool Covers(this ShiftType? assigned, ShiftType slot)
        => assigned == slot || (assigned == ShiftType.Both && slot is ShiftType.Shift1 or ShiftType.Shift2);

    public static bool Overlaps(this ShiftType? first, ShiftType? second)
        => first is not null && second is not null &&
           (first == second || first == ShiftType.Both || second == ShiftType.Both);
}

public enum AssignmentKind
{
    Work,
    Vacation,
    Sick,
    Blocked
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
    public int WarningThresholdMinutes { get; set; } = 30;
    public string OutlookCcRecipients { get; set; } = "";
}

public sealed record SchoolCinemaPeriod(DateOnly From, DateOnly To);

public sealed record Holiday(string Name, DateOnly From, DateOnly To, bool Manual);

public sealed class SpecialEvent
{
    public string SourceKey { get; init; } = "";
    public int SourceRow { get; init; }
    public int PresentationIndex { get; init; }
    public DateOnly Date { get; set; }
    public TimeSpan? StartTime { get; set; }
    public TimeSpan? ImportedStartTime { get; set; }
    public bool StartTimeIsManual { get; set; }
    public string ManualFieldsJson { get; set; } = "[]";
    public string ImportedSnapshotJson { get; set; } = "{}";
    public string Kind { get; set; } = "";
    public string Cinema { get; set; } = "";
    public string Film35 { get; set; } = "";
    public string Price { get; set; } = "";
    public string Visitors { get; set; } = "";
    public string Contact { get; set; } = "";
    public string Remarks { get; set; } = "";
}

public sealed record SpecialEventImportResult(
    int ImportedCount,
    int ConflictCount,
    IReadOnlyList<SpecialEvent> ConflictEvents,
    IReadOnlyList<SpecialEventFieldConflict> FieldConflicts)
{
    public SpecialEventImportResult(
        int importedCount,
        int conflictCount,
        IReadOnlyList<SpecialEvent> conflictEvents)
        : this(importedCount, conflictCount, conflictEvents, Array.Empty<SpecialEventFieldConflict>())
    {
    }

    public IReadOnlyList<UnclearEventRow> UnclearRows { get; init; } = Array.Empty<UnclearEventRow>();

    /// <summary>Neue Events sowie Events mit geändertem Datum oder geänderter Uhrzeit.</summary>
    public IReadOnlyList<SpecialEvent> ChangedEvents { get; init; } = Array.Empty<SpecialEvent>();
}

public sealed record UnclearEventRow(
    int SourceRow,
    string Fingerprint,
    string DateText,
    string TimeText,
    string Kind,
    string Cinema);

public sealed record SpecialEventFieldConflict(
    string SourceKey,
    int PresentationIndex,
    string FieldName,
    string OriginalImportValue,
    string ManualValue,
    string NewSourceValue);

public sealed record ChangeLogEntry(
    long Id,
    DateTimeOffset ChangedAt,
    string Target,
    string PreviousValue,
    string NewValue,
    string ChangeKind,
    string Source);

public sealed record HolidayUpdateResult(
    IReadOnlyList<Holiday> Imported,
    IReadOnlyList<Holiday> ManualConflicts,
    int AppliedCount);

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

public sealed record EmployeeDayAssignment(
    DateOnly Date,
    string? EmployeeId,
    ShiftType? Shift,
    AssignmentKind Kind);

public sealed record ResolvedShift(
    DateOnly Date,
    ShiftType Shift,
    TimeSpan Start,
    TimeSpan End,
    bool EndsNextDay);

/// <summary>Info = Änderung zur Kenntnis (z. B. Schichtzeit-Anpassung); Warning = echtes Planungsproblem.</summary>
public enum RuleSeverity
{
    Info,
    Warning
}

public sealed record RuleWarning(
    DateOnly Date,
    ShiftType? Shift,
    string Message,
    RuleSeverity Severity = RuleSeverity.Warning);
