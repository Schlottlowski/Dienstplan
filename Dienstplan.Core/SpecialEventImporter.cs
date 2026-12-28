using ClosedXML.Excel;
using System.Text.Json;

namespace Dienstplan.Core;

public sealed class SpecialEventImporter
{
    private readonly AppDatabase _database;

    public SpecialEventImporter(AppDatabase database)
    {
        _database = database;
    }

    public string? GetSourcePath() => _database.GetMetadata("special_event_source");

    public void SetSourcePath(string path)
        => _database.SetMetadata("special_event_source", Path.GetFullPath(path));

    public SpecialEventImportResult Import(string workbookPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workbookPath);
        if (!File.Exists(workbookPath))
            throw new FileNotFoundException("Die Veranstaltungsarbeitsmappe wurde nicht gefunden.", workbookPath);

        using var workbook = new XLWorkbook(workbookPath);
        var sheet = workbook.Worksheets
            .OrderByDescending(s => s.LastRowUsed()?.RowNumber() ?? 0)
            .First();
        var unclearRows = new List<UnclearEventRow>();
        var events = ParseEvents(sheet, LoadDateOverrides(), unclearRows);

        var conflicts = new List<SpecialEvent>();
        var fieldConflicts = new List<SpecialEventFieldConflict>();
        var changedEvents = new List<SpecialEvent>();
        var incomingKeys = new HashSet<(string SourceKey, int PresentationIndex)>();
        foreach (var incoming in events)
        {
            incomingKeys.Add((incoming.SourceKey, incoming.PresentationIndex));
            incoming.ImportedSnapshotJson = CreateImportedSnapshot(incoming);
            if (incoming.ManualFieldsJson == "[]")
                incoming.ManualFieldsJson = "[]";
            var existing = _database.LoadSpecialEvents()
                .FirstOrDefault(e =>
                    e.SourceKey == incoming.SourceKey &&
                    e.PresentationIndex == incoming.PresentationIndex);

            if (existing == null)
            {
                _database.SaveSpecialEvent(incoming);
                LogImport(incoming, "", "neu importiert, Uhrzeit " + FormatTime(incoming.StartTime), "Veranstaltung");
                changedEvents.Add(incoming);
                continue;
            }

            if (existing.StartTimeIsManual &&
                existing.StartTime != incoming.StartTime)
                conflicts.Add(existing);

            var manualFields = ParseManualFields(existing);
            if (existing.StartTimeIsManual)
                manualFields.Add("StartTime");

            var originalSnapshot = ParseSnapshot(existing.ImportedSnapshotJson);
            foreach (var field in manualFields)
            {
                var manualValue = GetFieldValue(existing, field);
                var originalValue = originalSnapshot.TryGetValue(field, out var original)
                    ? original
                    : GetFieldValue(existing, field);
                var newValue = GetFieldValue(incoming, field);
                if (!string.Equals(originalValue, newValue, StringComparison.Ordinal))
                    fieldConflicts.Add(new SpecialEventFieldConflict(
                        incoming.SourceKey,
                        incoming.PresentationIndex,
                        field,
                        originalValue,
                        manualValue,
                        newValue));
            }

            var before = Snapshot(existing);
            if (!existing.StartTimeIsManual)
            {
                existing.StartTime = incoming.StartTime;
                existing.ImportedStartTime = incoming.StartTime;
            }
            existing.Date = incoming.Date;
            if (!manualFields.Contains("Kind")) existing.Kind = incoming.Kind;
            if (!manualFields.Contains("Cinema")) existing.Cinema = incoming.Cinema;
            if (!manualFields.Contains("Film35")) existing.Film35 = incoming.Film35;
            if (!manualFields.Contains("Price")) existing.Price = incoming.Price;
            if (!manualFields.Contains("Visitors")) existing.Visitors = incoming.Visitors;
            if (!manualFields.Contains("Contact")) existing.Contact = incoming.Contact;
            if (!manualFields.Contains("Remarks")) existing.Remarks = incoming.Remarks;
            existing.ImportedSnapshotJson = incoming.ImportedSnapshotJson;
            _database.SaveSpecialEvent(existing);

            var after = Snapshot(existing);
            foreach (var (field, oldValue) in before.Where(pair => after[pair.Key] != pair.Value))
                LogImport(existing, oldValue, after[field], field);
            if (before["Date"] != after["Date"] || before["StartTime"] != after["StartTime"])
                changedEvents.Add(existing);
        }

        foreach (var existing in _database.LoadSpecialEvents())
        {
            if (existing.SourceKey.StartsWith("manual-", StringComparison.OrdinalIgnoreCase))
                continue;
            if (incomingKeys.Contains((existing.SourceKey, existing.PresentationIndex)))
                continue;
            _database.DeleteSpecialEvent(existing.SourceKey, existing.PresentationIndex);
            LogImport(existing, "vorhanden", "entfernt (nicht mehr in Quelle)", "Veranstaltung");
        }

        SetSourcePath(workbookPath);
        return new SpecialEventImportResult(events.Count, conflicts.Count, conflicts, fieldConflicts)
        {
            UnclearRows = unclearRows,
            ChangedEvents = changedEvents
        };
    }

    private static string FormatTime(TimeSpan? time) => time?.ToString(@"hh\:mm") ?? "fehlt";

    private static Dictionary<string, string> Snapshot(SpecialEvent item)
    {
        var values = new Dictionary<string, string> { ["Date"] = item.Date.ToString("dd.MM.yyyy") };
        foreach (var field in FieldNames)
            values[field] = GetFieldValue(item, field);
        return values;
    }

    private void LogImport(SpecialEvent item, string previous, string current, string field)
        => _database.SaveChangeLog(
            $"{item.Date:dd.MM.yyyy} {item.Kind} {item.Cinema} · {field}".TrimEnd(),
            previous, current, "automatisch", "Excel-Import");

    private const string DateOverridesKey = "special_event_date_overrides";

    public IReadOnlyDictionary<string, string> LoadDateOverrides()
    {
        try
        {
            var json = _database.GetMetadata(DateOverridesKey);
            return string.IsNullOrWhiteSpace(json)
                ? new Dictionary<string, string>()
                : JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? new Dictionary<string, string>();
        }
        catch (JsonException)
        {
            return new Dictionary<string, string>();
        }
    }

    /// <summary>Speichert Datumskorrekturen je Fingerprint; leerer Wert = Zeile ignorieren.</summary>
    public void SaveDateOverrides(IReadOnlyDictionary<string, string> overrides)
    {
        var merged = new Dictionary<string, string>(LoadDateOverrides());
        foreach (var (fingerprint, value) in overrides)
            merged[fingerprint] = value.Trim();
        _database.SetMetadata(DateOverridesKey, JsonSerializer.Serialize(merged));
    }

    private static string CreateFingerprint(string dateText, string kind, string cinema)
        => string.Join("|", new[] { dateText, kind, cinema }.Select(NormalizeWhitespace));

    private static string NormalizeWhitespace(string text)
        => System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ").Trim();

    // "Manuelle Korrektur behalten" erfordert keine Aktion: Import überschreibt manuelle Felder nie.
    public void ApplyNewSourceValues(IEnumerable<SpecialEventFieldConflict> conflicts)
    {
        foreach (var group in conflicts.GroupBy(c => (c.SourceKey, c.PresentationIndex)))
        {
            var eventItem = _database.LoadSpecialEvents().FirstOrDefault(e =>
                e.SourceKey == group.Key.SourceKey && e.PresentationIndex == group.Key.PresentationIndex);
            if (eventItem == null)
                continue;

            var manualFields = ParseManualFields(eventItem);
            foreach (var conflict in group)
            {
                _database.SaveChangeLog(
                    $"{eventItem.Date:dd.MM.yyyy} {eventItem.Kind} {eventItem.Cinema} · {conflict.FieldName}",
                    conflict.ManualValue, conflict.NewSourceValue, "manuell", "Excel-Import");
                SetFieldValue(eventItem, conflict.FieldName, conflict.NewSourceValue);
                manualFields.Remove(conflict.FieldName);
                if (conflict.FieldName == "StartTime")
                    eventItem.StartTimeIsManual = false;
            }
            eventItem.ManualFieldsJson = JsonSerializer.Serialize(manualFields);
            _database.SaveSpecialEvent(eventItem);
        }
    }

    private static void SetFieldValue(SpecialEvent eventItem, string field, string value)
    {
        switch (field)
        {
            case "StartTime":
                var parsed = TimeSpan.TryParseExact(value, @"hh\:mm", null, out var time)
                    ? time
                    : (TimeSpan?)null;
                eventItem.StartTime = parsed;
                eventItem.ImportedStartTime = parsed;
                break;
            case "Kind": eventItem.Kind = value; break;
            case "Cinema": eventItem.Cinema = value; break;
            case "Film35": eventItem.Film35 = value; break;
            case "Price": eventItem.Price = value; break;
            case "Visitors": eventItem.Visitors = value; break;
            case "Contact": eventItem.Contact = value; break;
            case "Remarks": eventItem.Remarks = value; break;
        }
    }

    private static string CreateImportedSnapshot(SpecialEvent eventItem)
    {
        var snapshot = new Dictionary<string, string>
        {
            ["StartTime"] = eventItem.StartTime?.ToString(@"hh\:mm") ?? "",
            ["Kind"] = eventItem.Kind,
            ["Cinema"] = eventItem.Cinema,
            ["Film35"] = eventItem.Film35,
            ["Price"] = eventItem.Price,
            ["Visitors"] = eventItem.Visitors,
            ["Contact"] = eventItem.Contact,
            ["Remarks"] = eventItem.Remarks
        };
        return JsonSerializer.Serialize(snapshot);
    }

    private static Dictionary<string, string> ParseSnapshot(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(json)
                ?? new Dictionary<string, string>();
        }
        catch
        {
            return new Dictionary<string, string>();
        }
    }

    private static readonly string[] FieldNames =
        { "StartTime", "Kind", "Cinema", "Film35", "Price", "Visitors", "Contact", "Remarks" };

    internal static HashSet<string> ParseManualFields(SpecialEvent eventItem)
    {
        try
        {
            return JsonSerializer.Deserialize<HashSet<string>>(eventItem.ManualFieldsJson)
                ?? new HashSet<string>(StringComparer.Ordinal);
        }
        catch
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }
    }

    private static string GetFieldValue(SpecialEvent eventItem, string field)
        => field switch
        {
            "StartTime" => eventItem.StartTime?.ToString(@"hh\:mm") ?? "",
            "Kind" => eventItem.Kind,
            "Cinema" => eventItem.Cinema,
            "Film35" => eventItem.Film35,
            "Price" => eventItem.Price,
            "Visitors" => eventItem.Visitors,
            "Contact" => eventItem.Contact,
            "Remarks" => eventItem.Remarks,
            _ => ""
        };

    public static IReadOnlyList<SpecialEvent> ParseEvents(IXLWorksheet sheet)
        => ParseEvents(sheet, null, null);

    public static IReadOnlyList<SpecialEvent> ParseEvents(
        IXLWorksheet sheet,
        IReadOnlyDictionary<string, string>? dateOverrides,
        ICollection<UnclearEventRow>? unclearRows)
    {
        var result = new List<SpecialEvent>();
        var lastRow = sheet.LastRowUsed()?.RowNumber() ?? 1;

        for (var row = 1; row <= lastRow; row++)
        {
            var dateText = sheet.Cell(row, 1).GetString().Trim();
            if (string.IsNullOrWhiteSpace(dateText))
                continue;

            var kind = sheet.Cell(row, 3).GetString().Trim();
            var cinema = sheet.Cell(row, 4).GetString().Trim();
            var timeText = sheet.Cell(row, 2).GetString();
            var fingerprint = CreateFingerprint(dateText, kind, cinema);
            var effectiveDateText = dateText;
            if (dateOverrides is not null && dateOverrides.TryGetValue(fingerprint, out var overrideText))
            {
                if (string.IsNullOrWhiteSpace(overrideText))
                    continue;
                effectiveDateText = overrideText;
            }

            var dates = ParseDates(effectiveDateText, InferReferenceYear(sheet, row));
            if (dates.Count == 0)
            {
                var isHeader = dateText.Equals("Datum", StringComparison.OrdinalIgnoreCase);
                if (!isHeader && (kind.Length > 0 || cinema.Length > 0 || timeText.Trim().Length > 0))
                    unclearRows?.Add(new UnclearEventRow(
                        row, fingerprint, dateText.Replace("\r", " ").Replace("\n", " "),
                        timeText.Trim(), kind, cinema));
                continue;
            }

            var times = ParseTimes(timeText);
            var film35 = sheet.Cell(row, 5).GetString().Trim();
            var price = sheet.Cell(row, 6).GetString().Trim();
            var visitors = sheet.Cell(row, 7).GetString().Trim();
            var contact = sheet.Cell(row, 8).GetString().Trim();
            var remarks = sheet.Cell(row, 9).GetString().Trim();

            var presentationIndex = 0;
            foreach (var date in dates)
            {
                foreach (var time in times.Count == 0 ? new TimeSpan?[] { null } : times.Select(t => (TimeSpan?)t))
                {
                    presentationIndex++;
                    var key = $"{row}:{date:yyyy-MM-dd}:{presentationIndex}";
                    result.Add(new SpecialEvent
                    {
                        SourceKey = key,
                        SourceRow = row,
                        PresentationIndex = presentationIndex,
                        Date = date,
                        StartTime = time,
                        ImportedStartTime = time,
                        Kind = kind,
                        Cinema = cinema,
                        Film35 = film35,
                        Price = price,
                        Visitors = visitors,
                        Contact = contact,
                        Remarks = remarks
                    });
                }
            }
        }

        return result.OrderBy(e => e.Date).ThenBy(e => e.StartTime ?? TimeSpan.FromDays(1)).ToList();
    }

    public static IReadOnlyList<DateOnly> ParseDates(string text, int referenceYear)
    {
        text = text.Replace("\r", " ").Replace("\n", " ").Trim();
        var rangeMatch = System.Text.RegularExpressions.Regex.Match(
            text,
            @"(\d{1,2}[.]\d{1,2}[.](?:\d{2,4})?)\s+(?:bis|-)\s+(\d{1,2}[.]\d{1,2}[.](?:\d{2,4})?)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (rangeMatch.Success)
        {
            var start = ParseDateToken(rangeMatch.Groups[1].Value, referenceYear);
            var end = ParseDateToken(rangeMatch.Groups[2].Value, referenceYear);
            if (start.HasValue && end.HasValue)
            {
                var range = new List<DateOnly>();
                for (var date = start.Value; date <= end.Value; date = date.AddDays(1))
                    range.Add(date);
                return range;
            }
        }

        var dateToken = System.Text.RegularExpressions.Regex.Match(text, @"\d{1,2}[.]\d{1,2}[.](?:\d{2,4})?");
        if (dateToken.Success)
        {
            var date = ParseDateToken(dateToken.Value, referenceYear);
            return date.HasValue ? new[] { date.Value } : Array.Empty<DateOnly>();
        }

        return Array.Empty<DateOnly>();
    }

    private static DateOnly? ParseDateToken(string token, int year)
    {
        token = token.Trim();
        if (DateOnly.TryParseExact(token, "dd.MM.yyyy", null, System.Globalization.DateTimeStyles.None, out var full))
            return full;
        if (DateOnly.TryParseExact(token, "d.M.yyyy", null, System.Globalization.DateTimeStyles.None, out full))
            return full;

        var match = System.Text.RegularExpressions.Regex.Match(token, @"^(\d{1,2})[.](\d{1,2})[.]");
        if (match.Success &&
            int.TryParse(match.Groups[1].Value, out var day) &&
            int.TryParse(match.Groups[2].Value, out var month))
        {
            try { return new DateOnly(year, month, day); } catch { return null; }
        }
        return null;
    }

    public static IReadOnlyList<TimeSpan> ParseTimes(string text)
    {
        var result = new List<TimeSpan>();
        foreach (System.Text.RegularExpressions.Match match in
                 System.Text.RegularExpressions.Regex.Matches(text, @"(?<!\d)([01]?\d|2[0-3])[.:]([0-5]\d)(?!\d)"))
        {
            if (int.TryParse(match.Groups[1].Value, out var hour) &&
                int.TryParse(match.Groups[2].Value, out var minute))
            {
                var time = new TimeSpan(hour, minute, 0);
                if (!result.Contains(time))
                    result.Add(time);
            }
        }
        return result;
    }

    private static int InferReferenceYear(IXLWorksheet sheet, int row)
    {
        for (var r = row - 1; r >= 1; r--)
        {
            var full = System.Text.RegularExpressions.Regex.Match(
                sheet.Cell(r, 1).GetString(), @"\d{1,2}[.]\d{1,2}[.](\d{4})");
            if (full.Success && int.TryParse(full.Groups[1].Value, out var year))
                return year;
        }
        for (var r = row + 1; r <= (sheet.LastRowUsed()?.RowNumber() ?? row); r++)
        {
            var full = System.Text.RegularExpressions.Regex.Match(
                sheet.Cell(r, 1).GetString(), @"\d{1,2}[.]\d{1,2}[.](\d{4})");
            if (full.Success && int.TryParse(full.Groups[1].Value, out var year))
                return year;
        }
        return DateTime.Today.Year;
    }
}
