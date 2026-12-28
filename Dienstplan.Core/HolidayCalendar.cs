namespace Dienstplan.Core;

public sealed class HolidayCalendar
{
    private readonly IReadOnlyList<Holiday> _holidays;
    private readonly IReadOnlyList<SchoolCinemaPeriod> _cinemaPeriods;

    public HolidayCalendar(IEnumerable<Holiday> holidays, IEnumerable<SchoolCinemaPeriod>? cinemaPeriods = null)
    {
        _holidays = holidays.ToArray();
        _cinemaPeriods = (cinemaPeriods ?? []).ToArray();
    }

    public IReadOnlyList<string> NamesOn(DateOnly date)
        => _holidays
            .Where(holiday => holiday.From <= date && date <= holiday.To)
            .Select(holiday => holiday.Name)
            .Distinct()
            .ToArray();

    public bool IsHoliday(DateOnly date) => NamesOn(date).Count > 0;

    public bool IsSchoolCinemaWeek(DateOnly date)
        => _cinemaPeriods.Any(period => period.From <= date && date <= period.To);

    // Tooltip-Text: Ferienname(n) und ggf. Hinweis auf Schulkinowoche; null ohne Besonderheit.
    public string? Describe(DateOnly date)
    {
        var lines = NamesOn(date).ToList();
        if (IsSchoolCinemaWeek(date))
            lines.Add("Schulkinowoche");
        return lines.Count == 0 ? null : string.Join("\n", lines);
    }
}
