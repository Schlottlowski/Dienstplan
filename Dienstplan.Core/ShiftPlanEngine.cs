namespace Dienstplan.Core;

public sealed class ShiftPlanEngine
{
    private readonly DienstplanSettings _settings;
    private readonly IReadOnlyCollection<SchoolCinemaPeriod> _schoolCinemaPeriods;

    public ShiftPlanEngine(
        DienstplanSettings settings,
        IEnumerable<SchoolCinemaPeriod>? schoolCinemaPeriods = null)
    {
        _settings = settings;
        _schoolCinemaPeriods = schoolCinemaPeriods?.ToArray() ?? Array.Empty<SchoolCinemaPeriod>();
    }

    public ResolvedShift Resolve(DateOnly date, ShiftType shift, ShiftAssignment? assignment = null)
        => Resolve(date, shift, assignment, shift == ShiftType.Shift2 ? null : assignment);

    public ResolvedShift Resolve(
        DateOnly date,
        ShiftType shift,
        ShiftAssignment? assignment,
        ShiftAssignment? shift1Assignment)
    {
        var shift1End = GetShift1End(date, shift1Assignment);
        var shift1Start = GetShift1Start(date);
        var shift2Start = GetShift2Start(date, shift1End, assignment);
        var shift2End = GetShift2End(date);

        if (shift == ShiftType.Shift1)
        {
            var start = assignment?.StartIsManual == true
                ? assignment.ManualStart!.Value
                : shift1Start;
            var end = assignment?.EndIsManual == true
                ? assignment.ManualEnd!.Value
                : shift1End;
            return new ResolvedShift(date, shift, start, end, TimeInNextDay(start, end));
        }

        var shift2Assignment = assignment;
        var resolvedStart = shift2Assignment?.StartIsManual == true
            ? shift2Assignment.ManualStart!.Value
            : shift2Start;
        var resolvedEnd = shift2Assignment?.EndIsManual == true
            ? shift2Assignment.ManualEnd!.Value
            : shift2End;
        return new ResolvedShift(date, shift, resolvedStart, resolvedEnd, TimeInNextDay(resolvedStart, resolvedEnd));
    }

    public bool HasOverlappingShift(
        DateTimeOffset eventTime,
        ResolvedShift shift)
    {
        var eventStart = eventTime.ToLocalTime().TimeOfDay;
        var shiftStart = shift.Start;

        var shiftEndDateOffset = shift.EndsNextDay ? TimeSpan.FromDays(1) : TimeSpan.Zero;
        var eventEnd = eventTime.AddMinutes(1).ToLocalTime().TimeOfDay;
        var eventEndWithDay = eventEnd < eventStart ? eventEnd + TimeSpan.FromDays(1) : eventEnd;

        var startWithDay = shiftStart;
        var endWithDay = shift.End + shiftEndDateOffset;
        return startWithDay < eventEndWithDay && endWithDay > eventStart;
    }

    public decimal CalculateWorkedHours(ResolvedShift shift)
    {
        var start = (decimal)shift.Start.TotalHours;
        var end = (decimal)shift.End.TotalHours;
        if (shift.EndsNextDay)
            end += 24m;
        return end - start;
    }

    public TimeSpan GetShift1Start(DateOnly date)
    {
        var isSchoolCinemaWeek = _schoolCinemaPeriods.Any(p => date >= p.From && date <= p.To);
        return isSchoolCinemaWeek ? _settings.SchoolCinemaShift1Start : _settings.Shift1Start;
    }

    public TimeSpan GetShift1End(DateOnly date, ShiftAssignment? shift1Assignment)
    {
        return shift1Assignment?.EndIsManual == true
            ? shift1Assignment.ManualEnd!.Value
            : _settings.Shift1End;
    }

    public TimeSpan GetShift2Start(
        DateOnly date,
        TimeSpan resolvedShift1End,
        ShiftAssignment? shift2Assignment)
    {
        if (shift2Assignment?.StartIsManual == true)
            return shift2Assignment.ManualStart!.Value;
        
        if (shift2Assignment == null)
            return resolvedShift1End == _settings.Shift1End
                ? _settings.Shift2Start
                : resolvedShift1End - TimeSpan.FromMinutes(30);

        return resolvedShift1End == _settings.Shift1End
            ? _settings.Shift2Start
            : resolvedShift1End - TimeSpan.FromMinutes(30);
    }

    public TimeSpan GetShift2End(DateOnly date)
    {
        return date.DayOfWeek is DayOfWeek.Friday or DayOfWeek.Saturday
            ? _settings.FridaySaturdayShift2End
            : _settings.Shift2End;
    }

    private static bool TimeInNextDay(TimeSpan start, TimeSpan end)
        => end <= start;

    public bool TryAddWeekendPair(
        IReadOnlyCollection<ShiftAssignment> existing,
        ShiftAssignment source,
        string complementaryEmployeeId,
        ShiftAssignment complement,
        out IReadOnlyCollection<ShiftAssignment> result)
    {
        var all = existing.ToList();
        if (source.Date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
        {
            result = all;
            return false;
        }

        var complementExists = all.Any(a =>
            a.Date == source.Date &&
            a.Shift == complement.Shift &&
            a.EmployeeId != null);

        if (!complementExists)
        {
            complement.EmployeeId = complementaryEmployeeId;
            all.Add(complement);
        }

        result = all;
        return !complementExists;
    }
}
