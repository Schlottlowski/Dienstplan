using ClosedXML.Excel;

namespace Dienstplan.Core;

public sealed record ExcelExportResult(
    string OutputPath,
    DateOnly From,
    DateOnly To,
    int MonthCount);

public sealed class ExcelExporter
{
    private readonly AppDatabase _database;

    private static readonly string[] MonthNames =
    {
        "Januar", "Februar", "März", "April", "Mai", "Juni",
        "Juli", "August", "September", "Oktober", "November", "Dezember"
    };

    private static readonly int[] NameColumns =
    {
        2, 5, 8, 11, 14, 17, 20, 23, 26, 29, 32, 35, 38
    };

    public ExcelExporter(AppDatabase database)
    {
        _database = database;
    }

    public ExcelExportResult Export(
        DateOnly from,
        DateOnly to,
        string outputPath,
        string? templatePath = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        if (to < from)
            throw new ArgumentException("Das Enddatum darf nicht vor dem Startdatum liegen.");

        var fromMonth = new DateOnly(from.Year, from.Month, 1);
        var toMonth = new DateOnly(to.Year, to.Month, 1);
        var monthSpan = ((toMonth.Year - fromMonth.Year) * 12) + toMonth.Month - fromMonth.Month + 1;
        if (monthSpan > ExportPeriod.MaxMonths)
            throw new ArgumentException($"Der Exportzeitraum darf höchstens {ExportPeriod.MaxMonths} Monate umfassen.");
        var workbook = CreateWorkbook(templatePath);

        try
        {
            RemoveSheetsOutsideRange(workbook, fromMonth, toMonth);

            var employees = _database.LoadEmployees()
                .Where(employee => employee.Active)
                .OrderBy(employee => employee.Order)
                .ToArray();
            if (employees.Length > NameColumns.Length)
                throw new InvalidOperationException(
                    $"Die Excel-Vorlage unterstützt höchstens {NameColumns.Length} aktive Mitarbeitende.");

            var employeeIds = employees
                .Select(employee => employee.Id)
                .ToHashSet(StringComparer.Ordinal);
            var employeeAssignments = _database.LoadEmployeeDayAssignments(fromMonth, toMonth.AddMonths(1).AddDays(-1))
                .Where(assignment => assignment.EmployeeId is not null &&
                                     employeeIds.Contains(assignment.EmployeeId))
                .ToArray();
            var rangeEnd = toMonth.AddMonths(1).AddDays(-1);
            var allShifts = _database.LoadShifts(fromMonth, rangeEnd.AddDays(1));
            var shiftAssignments = allShifts
                .Where(assignment => assignment.EmployeeId is not null &&
                                     employeeIds.Contains(assignment.EmployeeId))
                .ToArray();
            var shiftLookup = allShifts
                .GroupBy(shift => (shift.Date, shift.Shift))
                .ToDictionary(group => group.Key, group => group.First());
            var events = _database.LoadSpecialEvents(fromMonth, rangeEnd.AddDays(1));
            var publicHolidays = HolidayBonusPolicy.Enabled
                ? _database.LoadPublicHolidays(fromMonth, rangeEnd)
                : [];
            var settings = _database.LoadSettings();
            var schoolCinemaPeriods = _database.LoadSchoolCinemaPeriods();
            var engine = new ShiftPlanEngine(settings, schoolCinemaPeriods);

            for (var month = fromMonth; month <= toMonth; month = month.AddMonths(1))
            {
                var sheet = workbook.Worksheet(MonthNames[month.Month - 1]);
                ExportMonth(
                    sheet,
                    month,
                    employees,
                    employeeAssignments,
                    shiftAssignments,
                    shiftLookup,
                    events,
                    publicHolidays,
                    engine,
                    settings);
            }

            workbook.SaveAs(outputPath);
        }
        finally
        {
            workbook.Dispose();
        }

        var monthCount = ((toMonth.Year - fromMonth.Year) * 12)
                         + toMonth.Month - fromMonth.Month + 1;
        return new ExcelExportResult(outputPath, fromMonth, toMonth, monthCount);
    }

    private static XLWorkbook CreateWorkbook(string? templatePath)
    {
        if (!string.IsNullOrWhiteSpace(templatePath) && File.Exists(templatePath))
            return new XLWorkbook(templatePath);

        var workbook = new XLWorkbook();
        foreach (var monthName in MonthNames)
        {
            var sheet = workbook.Worksheets.Add(monthName);
            sheet.Cell("A1").Value = $"Dienstplan {monthName}";
            sheet.Cell("A2").Value = "Datum";
            sheet.Cell("AO2").Value = "Tag ges.";
        }
        return workbook;
    }

    private static void RemoveSheetsOutsideRange(
        XLWorkbook workbook,
        DateOnly fromMonth,
        DateOnly toMonth)
    {
        var keptNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var month = fromMonth; month <= toMonth; month = month.AddMonths(1))
            keptNames.Add(MonthNames[month.Month - 1]);

        foreach (var sheet in workbook.Worksheets.ToArray())
        {
            if (!keptNames.Contains(sheet.Name))
                sheet.Delete();
        }
    }

    private static void SetEmployeeColumnsHidden(
        IXLWorksheet sheet,
        int nameColumn,
        bool hidden)
    {
        for (var column = nameColumn; column <= nameColumn + 2; column++)
        {
            if (hidden)
                sheet.Column(column).Hide();
            else
                sheet.Column(column).Unhide();
        }
    }

    private static void ExportMonth(
        IXLWorksheet sheet,
        DateOnly month,
        IReadOnlyList<Employee> employees,
        IReadOnlyList<EmployeeDayAssignment> employeeAssignments,
        IReadOnlyList<ShiftAssignment> shiftAssignments,
        IReadOnlyDictionary<(DateOnly Date, ShiftType Shift), ShiftAssignment> shiftLookup,
        IReadOnlyList<SpecialEvent> events,
        IReadOnlyList<PublicHoliday> publicHolidays,
        ShiftPlanEngine engine,
        DienstplanSettings settings)
    {
        sheet.Cell("A1").Value = $"Dienstplan {MonthNames[month.Month - 1]} {month.Year}";
        sheet.Cell(2, 41).Value = "Tag ges.";
        sheet.Cell(2, 42).Value = "Tag gearbeitet";
        sheet.Cell(2, 43).Value = "Hinweise";

        ShiftAssignment GetShift(DateOnly date, ShiftType shift)
            => shiftLookup.TryGetValue((date, shift), out var found)
                ? found
                : new ShiftAssignment { Date = date, Shift = shift };

        ResolvedShift ResolveShift(DateOnly date, ShiftAssignment shift)
            => engine.Resolve(
                date,
                shift.Shift,
                shift,
                shift.Shift == ShiftType.Shift2 ? GetShift(date, ShiftType.Shift1) : shift);

        for (var employeeIndex = 0; employeeIndex < NameColumns.Length; employeeIndex++)
        {
            var nameColumn = NameColumns[employeeIndex];
            var hasEmployee = employeeIndex < employees.Count;
            SetEmployeeColumnsHidden(sheet, nameColumn, !hasEmployee);
            sheet.Cell(2, nameColumn).Value = employeeIndex < employees.Count
                ? employees[employeeIndex].Name
                : "";
            sheet.Cell(34, nameColumn).Value = employeeIndex < employees.Count
                ? employees[employeeIndex].Name
                : "";
        }

        var monthEnd = new DateOnly(month.Year, month.Month,
            DateTime.DaysInMonth(month.Year, month.Month));

        var totals = employees.ToDictionary(e => e.Id, _ => new decimal[4], StringComparer.Ordinal);
        var publicHolidayDates = publicHolidays.Select(h => h.Date).ToHashSet();

        for (var day = month; day <= monthEnd; day = day.AddDays(1))
        {
            var dayRow = day.Day + 2;
            sheet.Cell(dayRow, 1).Value = day.ToDateTime(TimeOnly.MinValue);
            sheet.Cell(dayRow, 1).Style.DateFormat.Format = "dd.MM.yyyy";

            var isBonusDay = HolidayBonusPolicy.IsBonusDay(day, publicHolidayDates);
            var assignmentsForDay = employeeAssignments.Where(a => a.Date == day).ToArray();
            decimal dayWorked = 0m;
            decimal dayVacation = 0m;
            decimal daySick = 0m;
            decimal dayBonus = 0m;

            for (var employeeIndex = 0; employeeIndex < NameColumns.Length; employeeIndex++)
            {
                var nameColumn = NameColumns[employeeIndex];
                var hoursColumn = nameColumn + 2;
                sheet.Cell(dayRow, nameColumn).Value = "";
                sheet.Cell(dayRow, nameColumn + 1).Value = "";
                sheet.Cell(dayRow, hoursColumn).Value = 0m;

                if (employeeIndex >= employees.Count)
                    continue;

                var employee = employees[employeeIndex];
                var employeeAssignmentsForDay = assignmentsForDay
                    .Where(a => a.EmployeeId == employee.Id)
                    .ToArray();

                var workAssignment = employeeAssignmentsForDay
                    .FirstOrDefault(a => a.Kind == AssignmentKind.Work);
                var vacationAssignment = employeeAssignmentsForDay
                    .FirstOrDefault(a => a.Kind == AssignmentKind.Vacation);
                var sickAssignment = employeeAssignmentsForDay
                    .FirstOrDefault(a => a.Kind == AssignmentKind.Sick);

                decimal employeeHours = 0m;
                if (workAssignment != null)
                {
                    if (workAssignment.Shift == ShiftType.Both)
                    {
                        var shift1 = GetShift(day, ShiftType.Shift1);
                        var combined = ShiftPlanEngine.CombineBoth(
                            ResolveShift(day, shift1),
                            ResolveShift(day, GetShift(day, ShiftType.Shift2)));
                        employeeHours += engine.CalculateWorkedHours(combined);
                        sheet.Cell(dayRow, nameColumn).Value = combined.Start;
                        sheet.Cell(dayRow, nameColumn + 1).Value = combined.End;
                        sheet.Cell(dayRow, nameColumn).Style.DateFormat.Format = "hh:mm";
                        sheet.Cell(dayRow, nameColumn + 1).Style.DateFormat.Format = "hh:mm";
                    }
                    else
                    {
                        // Zeiten kommen aus dem Slot (inkl. manueller Anpassung), nicht aus einer Mitarbeiter-Zeile der shifts-Tabelle.
                        var resolved = ResolveShift(day, GetShift(day, workAssignment.Shift ?? ShiftType.Shift1));
                        employeeHours += engine.CalculateWorkedHours(resolved);
                        sheet.Cell(dayRow, nameColumn).Value = resolved.Start;
                        sheet.Cell(dayRow, nameColumn + 1).Value = resolved.End;
                        sheet.Cell(dayRow, nameColumn).Style.DateFormat.Format = "hh:mm";
                        sheet.Cell(dayRow, nameColumn + 1).Style.DateFormat.Format = "hh:mm";
                    }
                    totals[employee.Id][0] += employeeHours;
                    dayWorked += employeeHours;
                    var bonus = HolidayBonusPolicy.BonusFor(employee, isBonusDay);
                    employeeHours += bonus;
                    totals[employee.Id][3] += bonus;
                    dayBonus += bonus;
                }
                else if (vacationAssignment != null)
                {
                    sheet.Cell(dayRow, nameColumn).Value = "Urlaub";
                    employeeHours = settings.VacationHours;
                    totals[employee.Id][1] += employeeHours;
                    dayVacation += employeeHours;
                }
                else if (sickAssignment != null)
                {
                    sheet.Cell(dayRow, nameColumn).Value = "Krank";
                    employeeHours = settings.SickHours;
                    totals[employee.Id][2] += employeeHours;
                    daySick += employeeHours;
                }
                else if (employeeAssignmentsForDay.Any(a => a.Kind == AssignmentKind.Blocked))
                {
                    sheet.Cell(dayRow, nameColumn).Value = "X";
                }

                sheet.Cell(dayRow, hoursColumn).Value = employeeHours;
            }

            sheet.Cell(dayRow, 41).Value = dayWorked + dayVacation + daySick + dayBonus;
            sheet.Cell(dayRow, 42).Value = dayWorked;
            sheet.Cell(dayRow, 43).Value = BuildDayHints(day, events, GetShift, engine);
        }

        var monthWorkedTotal = totals.Values.Sum(t => t[0]);
        var monthVacationTotal = totals.Values.Sum(t => t[1]);
        var monthSickTotal = totals.Values.Sum(t => t[2]);
        var monthBonusTotal = totals.Values.Sum(t => t[3]);
        var monthTotal = monthWorkedTotal + monthVacationTotal + monthSickTotal + monthBonusTotal;
        var perEmployee = employees
            .Select(e => (Employee: e,
                Worked: totals[e.Id][0],
                Vacation: totals[e.Id][1],
                Sick: totals[e.Id][2],
                Bonus: totals[e.Id][3],
                Total: totals[e.Id].Sum()))
            .ToList();

        for (var employeeIndex = 0; employeeIndex < NameColumns.Length; employeeIndex++)
        {
            var nameColumn = NameColumns[employeeIndex];
            var hoursColumn = nameColumn + 2;
            sheet.Cell(34, hoursColumn).Value = employeeIndex < perEmployee.Count
                ? perEmployee[employeeIndex].Total
                : 0m;
        }

        sheet.Cell(34, 41).Value = monthTotal;
        sheet.Cell(34, 42).Value = monthWorkedTotal;

        sheet.Cell(35, 43).Value = "Gesamt tatsächlich gearbeitet";
        sheet.Cell(35, 44).Value = monthWorkedTotal;
        sheet.Cell(36, 43).Value = "Gesamt mit Urlaub/Krankheit/Zuschlag";
        sheet.Cell(36, 44).Value = monthTotal;

        var summaryStartRow = 38;
        sheet.Cell(summaryStartRow, 1).Value = "Mitarbeiter";
        sheet.Cell(summaryStartRow, 2).Value = "Gesamt";
        sheet.Cell(summaryStartRow, 3).Value = "Gearbeitet";
        sheet.Cell(summaryStartRow, 4).Value = "Urlaub";
        sheet.Cell(summaryStartRow, 5).Value = "Krank";
        sheet.Cell(summaryStartRow, 6).Value = "Zuschlag";

        var row = summaryStartRow + 1;
        foreach (var item in perEmployee)
        {
            sheet.Cell(row, 1).Value = item.Employee.Name;
            sheet.Cell(row, 2).Value = item.Total;
            sheet.Cell(row, 3).Value = item.Worked;
            sheet.Cell(row, 4).Value = item.Vacation;
            sheet.Cell(row, 5).Value = item.Sick;
            sheet.Cell(row, 6).Value = item.Bonus;
            row++;
        }

        sheet.Cell(row, 1).Value = "Gesamt alle Mitarbeitenden";
        sheet.Cell(row, 2).Value = monthTotal;
        sheet.Cell(row, 3).Value = monthWorkedTotal;
        sheet.Cell(row, 4).Value = monthVacationTotal;
        sheet.Cell(row, 5).Value = monthSickTotal;
        sheet.Cell(row, 6).Value = monthBonusTotal;

        row += 2;
        sheet.Cell(row, 1).Value = "Sonderveranstaltungen";
        row++;
        foreach (var item in events
                     .Where(e => e.Date >= month && e.Date <= monthEnd)
                     .OrderBy(e => e.Date)
                     .ThenBy(e => e.StartTime))
        {
            sheet.Cell(row, 1).Value = item.Date.ToDateTime(TimeOnly.MinValue);
            sheet.Cell(row, 1).Style.DateFormat.Format = "dd.MM.yyyy";
            sheet.Cell(row, 2).Value = item.StartTime is { } time ? time.ToString(@"hh\:mm") : "Uhrzeit fehlt";
            sheet.Cell(row, 3).Value = item.Kind;
            sheet.Cell(row, 4).Value = item.Cinema;
            sheet.Cell(row, 5).Value = item.Remarks;
            row++;
        }
    }

    private static string BuildDayHints(
        DateOnly day,
        IReadOnlyList<SpecialEvent> events,
        Func<DateOnly, ShiftType, ShiftAssignment> getShift,
        ShiftPlanEngine engine)
    {
        var parts = new List<string>();
        foreach (var source in new[] { day, day.AddDays(1) })
        {
            foreach (var item in events.Where(e => e.Date == source))
            {
                var shift1 = getShift(source, ShiftType.Shift1);
                var shift2 = getShift(source, ShiftType.Shift2);
                if (source == day)
                {
                    parts.Add(item.StartTime is { } start
                        ? $"{item.Kind} · {item.Cinema} · {start:h\\:mm}"
                        : $"{item.Kind} · {item.Cinema} · Uhrzeit fehlt");
                    if (!string.IsNullOrWhiteSpace(item.Remarks))
                        parts.Add(item.Remarks);
                }

                parts.AddRange(EventShiftHints.Build(engine, item, shift1, shift2)
                    .Where(h => h.Date == day && h.Kind != ShiftHintKind.Event)
                    .Select(h => $"S{(h.Shift == ShiftType.Shift1 ? 1 : 2)}: {h.Text}"));
            }
        }

        if (getShift(day, ShiftType.Shift1) is { StartIsManual: true } or { EndIsManual: true })
            parts.Add("Schicht 1 manuell");
        if (getShift(day, ShiftType.Shift2) is { StartIsManual: true } or { EndIsManual: true })
            parts.Add("Schicht 2 manuell");

        return string.Join(" | ", parts.Distinct());
    }
}
