using ClosedXML.Excel;

namespace Dienstplan.Core;

public sealed record ExcelImportResult(
    int EmployeeCount,
    int HolidayCount,
    int SchoolCinemaCount);

public sealed class ExcelInitialImporter
{
    private readonly AppDatabase _database;

    public ExcelInitialImporter(AppDatabase database)
    {
        _database = database;
    }

    public bool HasAlreadyImported()
        => _database.HasInitialExcelImport();

    public ExcelImportResult Import(string workbookPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workbookPath);
        if (!File.Exists(workbookPath))
            throw new FileNotFoundException("Die Arbeitsmappe wurde nicht gefunden.", workbookPath);
        if (_database.HasInitialExcelImport())
            throw new InvalidOperationException("Die Erstübernahme wurde bereits durchgeführt.");

        using var workbook = new XLWorkbook(workbookPath);
        var settingsSheet = workbook.Worksheets
            .FirstOrDefault(s => s.Name.Equals("Einstellungen", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException("Die Arbeitsmappe enthält kein Blatt „Einstellungen“.");

        var employeeCount = ImportEmployees(settingsSheet);
        var holidayCount = ImportHolidays(settingsSheet);
        var schoolCinemaCount = ImportSchoolCinema(settingsSheet);
        ImportSettings(settingsSheet);

        LogImport("Mitarbeiter", employeeCount);
        LogImport("Ferien", holidayCount);
        LogImport("Schulkinowochen", schoolCinemaCount);

        _database.MarkInitialExcelImportCompleted(Path.GetFullPath(workbookPath));
        return new ExcelImportResult(employeeCount, holidayCount, schoolCinemaCount);
    }

    private int ImportEmployees(IXLWorksheet settingsSheet)
    {
        if (!settingsSheet.Tables.TryGetTable("tblMitarbeiter", out var table))
            throw new InvalidDataException("Die Tabelle „tblMitarbeiter“ wurde nicht gefunden.");

        var headerRow = table.HeadersRow();
        var headerColumns = headerRow.Cells()
            .ToDictionary(c => c.GetString().Trim(), c => c.Address.ColumnNumber,
                StringComparer.OrdinalIgnoreCase);

        var idColumn = FindColumn(headerColumns,
            "ID", "Mitarbeiter-ID", "MitarbeiterId");
        var nameColumn = FindColumn(headerColumns, "Name");
        var activeColumn = FindColumn(headerColumns, "Aktiv", "Aktiv-Status", "Active");
        var roleColumn = FindColumn(headerColumns, "Rolle", "Role");
        if (idColumn == null || nameColumn == null || activeColumn == null || roleColumn == null)
            throw new InvalidDataException(
                "Die Mitarbeitertabelle enthält keine Spalten „Mitarbeiter-ID, Name, Aktiv und Rolle“.");

        var count = 0;
        foreach (var row in table.DataRange.Rows())
        {
            var id = row.Worksheet.Cell(row.RowNumber(), idColumn.Value).GetString().Trim();
            var name = row.Worksheet.Cell(row.RowNumber(), nameColumn.Value).GetString().Trim();
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name))
                continue;

            var activeText = row.Worksheet.Cell(row.RowNumber(), activeColumn.Value).GetString().Trim();
            var role = row.Worksheet.Cell(row.RowNumber(), roleColumn.Value).GetString().Trim();
            var email = headerColumns.TryGetValue("E-Mail", out var emailColumn)
                ? row.Worksheet.Cell(row.RowNumber(), emailColumn).GetString().Trim()
                : "";

            _database.SaveEmployee(new Employee(
                id,
                name,
                activeText.Equals("Ja", StringComparison.OrdinalIgnoreCase),
                role,
                ++count,
                email));
        }
        return count;
    }

    private int ImportHolidays(IXLWorksheet settingsSheet)
    {
        if (!settingsSheet.Tables.TryGetTable("tblFerien", out var table))
            return 0;

        var headers = GetHeaders(table);
        var count = 0;
        var nameColumn = FindColumn(headers, "Bezeichnung", "Ferienart", "Name");
        var fromColumn = FindColumn(headers, "Von", "Von-Datum");
        var toColumn = FindColumn(headers, "Bis", "Bis-Datum");
        if (nameColumn == null || fromColumn == null || toColumn == null)
            return 0;

        foreach (var row in table.DataRange.Rows())
        {
            var name = row.Worksheet.Cell(row.RowNumber(), nameColumn.Value).GetString().Trim();
            var from = ReadDate(row.Worksheet.Cell(row.RowNumber(), fromColumn.Value));
            var to = ReadDate(row.Worksheet.Cell(row.RowNumber(), toColumn.Value));
            if (string.IsNullOrWhiteSpace(name) || from == null || to == null)
                continue;

            _database.AddHoliday(name, from.Value, to.Value, true);
            count++;
        }
        return count;
    }

    private int ImportSchoolCinema(IXLWorksheet settingsSheet)
    {
        if (!settingsSheet.Tables.TryGetTable("tblKino", out var table))
            return 0;

        var headers = GetHeaders(table);
        var count = 0;
        foreach (var row in table.DataRange.Rows())
        {
            var name = headers.ContainsKey("Bezeichnung")
                ? row.Worksheet.Cell(row.RowNumber(), headers["Bezeichnung"]).GetString().Trim()
                : "Schulkinowoche";
            var fromColumn = headers.TryGetValue("Von", out var fromHeader)
                ? fromHeader
                : headers.TryGetValue("Von", out var alternateFrom) ? alternateFrom : 0;
            var toColumn = headers.TryGetValue("Bis", out var toHeader)
                ? toHeader
                : 0;
            if (fromColumn == 0 || toColumn == 0)
                continue;

            var from = ReadDate(row.Worksheet.Cell(row.RowNumber(), fromColumn));
            var to = ReadDate(row.Worksheet.Cell(row.RowNumber(), toColumn));
            if (from == null || to == null)
                continue;

            _database.AddSchoolCinemaPeriod(
                string.IsNullOrWhiteSpace(name) ? "Schulkinowoche" : name,
                from.Value,
                to.Value);
            count++;
        }
        return count;
    }

    private void LogImport(string target, int count)
        => _database.SaveChangeLog($"Excel-Erstübernahme {target}", "", $"{count} Einträge", "automatisch", "Excel-Import");

    private void LogSetting(string name, TimeSpan oldValue, TimeSpan newValue)
    {
        if (oldValue != newValue)
            _database.SaveChangeLog($"Einstellung {name}", oldValue.ToString(@"hh\:mm"),
                newValue.ToString(@"hh\:mm"), "automatisch", "Excel-Import");
    }

    private void ImportSettings(IXLWorksheet settingsSheet)
    {
        var settings = _database.LoadSettings();
        var oldShift1 = settings.Shift1Start;
        var oldShift2 = settings.Shift2Start;

        if (TryReadTime(settingsSheet, "Schicht1", "G4", out var shift1Start))
            settings.Shift1Start = shift1Start;
        if (TryReadTime(settingsSheet, "Schicht2", "G5", out var shift2Start))
            settings.Shift2Start = shift2Start;

        _database.SaveSettings(settings);
        LogSetting("Schicht 1 Beginn", oldShift1, settings.Shift1Start);
        LogSetting("Schicht 2 Beginn", oldShift2, settings.Shift2Start);
    }

    private static bool TryReadTime(
        IXLWorksheet sheet,
        string namedRange,
        string fallbackAddress,
        out TimeSpan time)
    {
        var cell = sheet.Cell(fallbackAddress);
        if (sheet.Workbook.DefinedNames.Any(n =>
                n.Name.Equals(namedRange, StringComparison.OrdinalIgnoreCase)))
        {
            var name = sheet.Workbook.DefinedNames.First(n =>
                n.Name.Equals(namedRange, StringComparison.OrdinalIgnoreCase));
            try
            {
                var ranges = name.Ranges;
                if (ranges.Any())
                    cell = ranges.First().FirstCell();
            }
            catch
            {
            }
        }

        if (cell.DataType == XLDataType.Number)
        {
            try
            {
                time = TimeSpan.FromDays(cell.GetDouble());
                return true;
            }
            catch
            {
            }
        }

        return TimeSpan.TryParse(cell.GetString(), out time);
    }

    private static int? FindColumn(
        IReadOnlyDictionary<string, int> headers,
        params string[] names)
    {
        foreach (var name in names)
        {
            if (headers.TryGetValue(name, out var column))
                return column;
        }
        return null;
    }

    private static Dictionary<string, int> GetHeaders(IXLTable table)
    {
        var headerRow = table.HeadersRow();
        return headerRow.Cells()
            .ToDictionary(
                c => c.GetString().Trim(),
                c => c.Address.ColumnNumber,
                StringComparer.OrdinalIgnoreCase);
    }

    private static DateOnly? ReadDate(IXLCell cell)
    {
        try
        {
            if (cell.IsEmpty())
                return null;
            if (cell.DataType != XLDataType.Text)
                return DateOnly.FromDateTime(cell.GetDateTime());
        }
        catch
        {
        }

        if (cell.DataType == XLDataType.DateTime)
            return DateOnly.FromDateTime(cell.GetDateTime());

        if (cell.DataType == XLDataType.Number)
        {
            try
            {
                return DateOnly.FromDateTime(DateTime.FromOADate(cell.GetDouble()));
            }
            catch
            {
            }
        }

        var text = cell.GetString().Trim();
        if (DateOnly.TryParseExact(text,
                new[] { "dd.MM.yyyy", "dd.MM.", "yyyy-MM-dd", "dd.MM.yy" },
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None,
                out var exactDate))
            return exactDate;

        if (DateTime.TryParse(text,
                System.Globalization.CultureInfo.GetCultureInfo("de-DE"),
                System.Globalization.DateTimeStyles.AllowWhiteSpaces,
                out var date))
            return DateOnly.FromDateTime(date);

        return null;
    }
}
