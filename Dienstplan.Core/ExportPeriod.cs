namespace Dienstplan.Core;

public sealed record ExportPeriod(DateOnly From, DateOnly To)
{
    /// <summary>Maximale Monatsanzahl, da die Arbeitsmappe ein Blatt je Monatsname enthält.</summary>
    public const int MaxMonths = 12;

    public static ExportPeriod Default(DateOnly today)
    {
        var first = new DateOnly(today.Year, today.Month, 1);
        return new ExportPeriod(first, LastDayOfMonth(first.AddMonths(1)));
    }

    public static ExportPeriod FullYear(int year)
        => new(new DateOnly(year, 1, 1), new DateOnly(year, 12, 31));

    /// <summary>Normalisiert auf ganze Monate und validiert den Zeitraum.</summary>
    public static ExportPeriod Custom(DateOnly from, DateOnly to)
    {
        if (to < from)
            throw new ArgumentException("Das Enddatum darf nicht vor dem Startdatum liegen.");
        var first = new DateOnly(from.Year, from.Month, 1);
        var period = new ExportPeriod(first, LastDayOfMonth(to));
        if (period.MonthCount > MaxMonths)
            throw new ArgumentException($"Der Exportzeitraum darf höchstens {MaxMonths} Monate umfassen.");
        return period;
    }

    public int MonthCount => ((To.Year - From.Year) * 12) + To.Month - From.Month + 1;

    private static DateOnly LastDayOfMonth(DateOnly date)
        => new(date.Year, date.Month, DateTime.DaysInMonth(date.Year, date.Month));
}
