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
            var shiftAssignments = _database.LoadShifts(fromMonth, toMonth.AddMonths(1).AddDays(-1))
                .Where(assignment => assignment.EmployeeId is not null &&
                                     employeeIds.Contains(assignment.EmployeeId))
                .ToArray();
            var settings = _database.LoadSettings();
            var schoolCinemaPeriods = _database.LoadSchoolCinemaPeriods();
            var engine = new ShiftPlanEngine(settings, schoolCinemaPeriods);
            var calculator = new HoursCalculator(settings);

            for (var month = fromMonth; month <= toMonth; month = month.AddMonths(1))
            {
                var sheet = workbook.Worksheet(MonthNames[month.Month - 1]);
                ExportMonth(
                    sheet,
                    month,
                    employees,
                    employeeAssignments,
                    shiftAssignments,
                    engine,
                    calculator,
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
        ShiftPlanEngine engine,
        HoursCalculator calculator,
        DienstplanSettings settings)
    {
        sheet.Cell("A1").Value = $"Dienstplan {MonthNames[month.Month - 1]} {month.Year}";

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

        decimal monthWorkedTotal = 0m;
        decimal monthVacationTotal = 0m;
        decimal monthSickTotal = 0m;
        var perEmployee = new List<(Employee Employee, decimal Worked, decimal Vacation, decimal Sick, decimal Total)>();

        for (var day = month; day <= monthEnd; day = day.AddDays(1))
        {
            var dayRow = day.Day + 2;
            sheet.Cell(dayRow, 1).Value = day.ToDateTime(TimeOnly.MinValue);
            sheet.Cell(dayRow, 1).Style.DateFormat.Format = "dd.MM.yyyy";

            var assignmentsForDay = employeeAssignments.Where(a => a.Date == day).ToArray();
            var shiftsForDay = shiftAssignments.Where(s => s.Date == day).ToArray();
            decimal dayWorked = 0m;
            decimal dayVacation = 0m;
            decimal daySick = 0m;

            var resolvedShifts = shiftsForDay
                .Select(shift => engine.Resolve(
                    day,
                    shift.Shift,
                    shift,
                    shift.Shift == ShiftType.Shift2
                        ? shiftsForDay.FirstOrDefault(s => s.Shift == ShiftType.Shift1)
                        : shift))
                .ToArray();

            var daily = calculator.CalculateDay(day, shiftsForDay, resolvedShifts);
            dayWorked = daily.WorkedHours;
            dayVacation = daily.VacationHours;
            daySick = daily.SickHours;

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
                    var employeeShiftAssignments = shiftsForDay
                        .Where(s => s.EmployeeId == employee.Id && s.Kind == AssignmentKind.Work)
                        .ToArray();

                    foreach (var shift in employeeShiftAssignments)
                    {
                        var resolved = engine.Resolve(
                            day,
                            shift.Shift,
                            shift,
                            shift.Shift == ShiftType.Shift2
                                ? shiftsForDay.FirstOrDefault(s => s.Shift == ShiftType.Shift1)
                                : shift);
                        employeeHours += engine.CalculateWorkedHours(resolved);
                    }

                    if (employeeShiftAssignments.Length > 0)
                    {
                        var assignedShift = employeeShiftAssignments[0];
                        var resolved = engine.Resolve(
                            day,
                            assignedShift.Shift,
                            assignedShift,
                            assignedShift.Shift == ShiftType.Shift2
                                ? shiftsForDay.FirstOrDefault(s => s.Shift == ShiftType.Shift1)
                                : assignedShift);
                        sheet.Cell(dayRow, nameColumn).Value = resolved.Start;
                        sheet.Cell(dayRow, nameColumn + 1).Value = resolved.End;
                        sheet.Cell(dayRow, nameColumn).Style.DateFormat.Format = "hh:mm";
                        sheet.Cell(dayRow, nameColumn + 1).Style.DateFormat.Format = "hh:mm";
                    }
                }
                else if (vacationAssignment != null)
                {
                    sheet.Cell(dayRow, nameColumn).Value = "Urlaub";
                    employeeHours = settings.VacationHours;
                }
                else if (sickAssignment != null)
                {
                    sheet.Cell(dayRow, nameColumn).Value = "Krank";
                    employeeHours = settings.SickHours;
                }

                sheet.Cell(dayRow, hoursColumn).Value = employeeHours;
            }

            sheet.Cell(dayRow, 41).Value = dayWorked + dayVacation + daySick;
            monthWorkedTotal += dayWorked;
            monthVacationTotal += dayVacation;
            monthSickTotal += daySick;
        }

        foreach (var employee in employees)
        {
            decimal worked = 0m;
            decimal vacation = 0m;
            decimal sick = 0m;

            for (var day = month; day <= monthEnd; day = day.AddDays(1))
            {
                var assignmentsForDay = employeeAssignments
                    .Where(a => a.Date == day && a.EmployeeId == employee.Id)
                    .ToArray();
                if (assignmentsForDay.Any(a => a.Kind == AssignmentKind.Vacation))
                    vacation += settings.VacationHours;
                if (assignmentsForDay.Any(a => a.Kind == AssignmentKind.Sick))
                    sick += settings.SickHours;

                foreach (var shift in shiftAssignments.Where(s =>
                             s.Date == day &&
                             s.EmployeeId == employee.Id &&
                             s.Kind == AssignmentKind.Work))
                {
                    var resolved = engine.Resolve(
                        day,
                        shift.Shift,
                        shift,
                        shift.Shift == ShiftType.Shift2
                            ? shiftAssignments.FirstOrDefault(s => s.Date == day && s.Shift == ShiftType.Shift1)
                            : shift);
                    worked += engine.CalculateWorkedHours(resolved);
                }
            }

            perEmployee.Add((employee, worked, vacation, sick, worked + vacation + sick));
        }

        for (var employeeIndex = 0; employeeIndex < NameColumns.Length; employeeIndex++)
        {
            var nameColumn = NameColumns[employeeIndex];
            var hoursColumn = nameColumn + 2;
            sheet.Cell(34, hoursColumn).Value = employeeIndex < perEmployee.Count
                ? perEmployee[employeeIndex].Total
                : 0m;
        }

        sheet.Cell(34, 41).Value = monthWorkedTotal + monthVacationTotal + monthSickTotal;

        sheet.Cell(35, 43).Value = "Gesamt tatsächlich gearbeitet";
        sheet.Cell(35, 44).Value = monthWorkedTotal;
        sheet.Cell(36, 43).Value = "Gesamt mit Urlaub/Krankheit";
        sheet.Cell(36, 44).Value = monthWorkedTotal + monthVacationTotal + monthSickTotal;

        var summaryStartRow = 38;
        sheet.Cell(summaryStartRow, 1).Value = "Mitarbeiter";
        sheet.Cell(summaryStartRow, 2).Value = "Gesamt";
        sheet.Cell(summaryStartRow, 3).Value = "Gearbeitet";
        sheet.Cell(summaryStartRow, 4).Value = "Urlaub";
        sheet.Cell(summaryStartRow, 5).Value = "Krank";

        var row = summaryStartRow + 1;
        foreach (var item in perEmployee)
        {
            sheet.Cell(row, 1).Value = item.Employee.Name;
            sheet.Cell(row, 2).Value = item.Total;
            sheet.Cell(row, 3).Value = item.Worked;
            sheet.Cell(row, 4).Value = item.Vacation;
            sheet.Cell(row, 5).Value = item.Sick;
            row++;
        }

        sheet.Cell(row, 1).Value = "Gesamt alle Mitarbeitenden";
        sheet.Cell(row, 2).Value = monthWorkedTotal + monthVacationTotal + monthSickTotal;
        sheet.Cell(row, 3).Value = monthWorkedTotal;
        sheet.Cell(row, 4).Value = monthVacationTotal;
        sheet.Cell(row, 5).Value = monthSickTotal;
    }
}
