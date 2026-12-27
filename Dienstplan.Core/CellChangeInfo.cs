using System.Globalization;

namespace Dienstplan.Core;

/// <summary>Ordnet Einträge des Änderungsprotokolls Tageszellen zu (Anforderung 8.7).</summary>
public static class CellChangeInfo
{
    public const string Symbol = "✎";

    /// <summary>Liefert je Tag die letzte Änderung; Einträge ohne Datumspräfix (dd.MM.yyyy) werden ignoriert.</summary>
    public static IReadOnlyDictionary<DateOnly, ChangeLogEntry> LatestByDate(IEnumerable<ChangeLogEntry> entries)
    {
        var result = new Dictionary<DateOnly, ChangeLogEntry>();
        foreach (var entry in entries)
        {
            if (!TryGetDate(entry.Target, out var date))
                continue;
            if (!result.TryGetValue(date, out var current) || IsNewer(entry, current))
                result[date] = entry;
        }
        return result;
    }

    public static bool TryGetDate(string target, out DateOnly date)
    {
        date = default;
        return target.Length >= 10 &&
               DateOnly.TryParseExact(target[..10], "dd.MM.yyyy", CultureInfo.InvariantCulture,
                   DateTimeStyles.None, out date);
    }

    public static string FormatTooltip(ChangeLogEntry entry)
    {
        var previous = string.IsNullOrWhiteSpace(entry.PreviousValue) ? "–" : entry.PreviousValue;
        var current = string.IsNullOrWhiteSpace(entry.NewValue) ? "–" : entry.NewValue;
        return $"Letzte Änderung: {entry.ChangedAt.ToLocalTime():dd.MM.yyyy HH:mm}\n" +
               $"{entry.Target}\n{previous} → {current}\n{entry.ChangeKind} ({entry.Source})";
    }

    private static bool IsNewer(ChangeLogEntry candidate, ChangeLogEntry current)
        => candidate.ChangedAt > current.ChangedAt ||
           (candidate.ChangedAt == current.ChangedAt && candidate.Id > current.Id);
}
