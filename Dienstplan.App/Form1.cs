using Dienstplan.Core;

namespace Dienstplan.App;

public partial class Form1 : Form
{
    private readonly ToolStrip _toolbar = new();
    private readonly DataGridView _grid = new();
    private readonly Label _monthLabel = new();
    private readonly Font _todayFont = new(SystemFonts.DefaultFont, FontStyle.Bold);
    private readonly ToolStripButton _previousButton = new("< Voriger Monat");
    private readonly ToolStripButton _nextButton = new("Nächster Monat >");
    private readonly ToolStripDropDownButton _settingsButton = new("Einstellungen");
    private readonly ToolStripButton _employeesButton = new("Mitarbeitende");
    private readonly ToolStripButton _dataFolderButton = new("Datenordner");
    private readonly ToolStripButton _excelImportButton = new("Excel-Erstübernahme");
    private readonly ToolStripButton _eventImportButton = new("Sonderveranstaltungen aktualisieren");
    private readonly ToolStripButton _manualEventButton = new("Sonderveranstaltung manuell hinzufügen");
    private readonly ToolStripButton _manualEventRemoveButton = new("Sonderveranstaltung manuell entfernen");
    private readonly ToolStripButton _excelExportButton = new("Excel-Export");
    private readonly ToolStripButton _viewButton = new();
    private readonly ToolStripButton _saveButton = new("Speichern");
    private readonly ToolStripButton _copyButton = new("Kopieren");
    private readonly ToolStripButton _pasteButton = new("Einfügen");
    private readonly ToolStripButton _undoButton = new("Rückgängig");
    private readonly ToolStripButton _finishButton = new("Beenden");
    private readonly Panel _warningsPanel = new();
    private readonly ListBox _warningList = new();
    private readonly Button _warningsToggleButton = new();
    private readonly Label _warningsTitle = new();
    private readonly HashSet<string> _warningSignatures = new(StringComparer.Ordinal);
    private bool _warningsExpanded = true;
    private readonly List<Employee> _employees = new();
    private readonly Dictionary<(DateOnly Date, string EmployeeId), EmployeeDayAssignment> _employeeAssignments = new();
    private readonly List<EmployeeDayAssignment> _anonymizedEmployeeAssignments = new();
    private readonly Dictionary<(DateOnly Date, ShiftType Shift), ShiftAssignment> _shiftAssignments = new();
    private readonly Dictionary<(DateOnly Date, ShiftType Shift), string?> _legacyDisplayedEmployees = new();
    private readonly Dictionary<DateOnly, SpecialEvent[]> _specialEventsByDate = new();
    private readonly List<(DateOnly Date, ShiftType? Shift, string Message)> _warnings = new();
    private AppDatabase? _database;
    private string _databasePath = "";
    private DateOnly _month;
    private bool _isMatrixView;
    private bool _loadingGrid;
    private bool _applyingWeekdayComplement;
    private readonly Stack<UndoSnapshot> _undoStack = new();
    private UndoSnapshot? _pendingUndoSnapshot;

    public Form1()
    {
        InitializeComponent();
        Text = "Dienstplan";
        AppTheme.ApplyForm(this);
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Maximized;
        _month = new DateOnly(DateTime.Today.Year, DateTime.Today.Month, 1);

        OpenDatabase();
        _isMatrixView = _database?.GetMetadata("schedule_view") == "matrix";
        LoadEmployees();
        SeedDefaultEmployees();
        BuildLayout();
        TryRefreshSpecialEventsOnStartup();
        LoadMonth();
    }

    private void BuildLayout()
    {
        _toolbar.GripStyle = ToolStripGripStyle.Hidden;
        AppTheme.StyleToolbar(_toolbar);
        _toolbar.RenderMode = ToolStripRenderMode.Professional;
        _toolbar.Items.Add(_saveButton);
        _toolbar.Items.Add(new ToolStripSeparator());
        _toolbar.Items.Add(_previousButton);
        _toolbar.Items.Add(_nextButton);
        _toolbar.Items.Add(new ToolStripSeparator());
        _toolbar.Items.Add(_viewButton);
        _toolbar.Items.Add(new ToolStripSeparator());
        _toolbar.Items.Add(_copyButton);
        _toolbar.Items.Add(_pasteButton);
        _toolbar.Items.Add(_undoButton);
        _toolbar.Items.Add(new ToolStripSeparator());
        _toolbar.Items.Add(_finishButton);
        _toolbar.Items.Add(new ToolStripSeparator());
        _toolbar.Items.Add(_excelExportButton);
        _toolbar.Items.Add(new ToolStripSeparator());
        _settingsButton.DropDownItems.AddRange(new ToolStripItem[]
        {
            _employeesButton,
            _dataFolderButton,
            _excelImportButton,
            _eventImportButton,
            _manualEventButton,
            _manualEventRemoveButton,
            new ToolStripMenuItem("Schichtzeiten und Warnungen", null, (_, _) => OpenSettings())
        });
        _toolbar.Items.Add(_settingsButton);

        _copyButton.ToolTipText = "Markierte Zellen kopieren (Strg+C)";
        _pasteButton.ToolTipText = "Ab der markierten Zelle einfügen (Strg+V)";
        _undoButton.ToolTipText = "Letzte Änderung rückgängig machen (Strg+Z)";
        _previousButton.Click += (_, _) => NavigateMonth(-1);
        _nextButton.Click += (_, _) => NavigateMonth(1);
        _employeesButton.Click += (_, _) => OpenEmployees();
        _dataFolderButton.Click += (_, _) => ChooseDatabaseFolder();
        _excelImportButton.Click += (_, _) => ImportFromExcel();
        _eventImportButton.Click += (_, _) => ImportSpecialEvents();
        _manualEventButton.Click += (_, _) => AddSpecialEvent();
        _manualEventRemoveButton.Click += (_, _) => RemoveSpecialEvent();
        _viewButton.Click += (_, _) => ToggleView();
        _saveButton.Click += (_, _) => SaveMonth();
        _copyButton.Click += (_, _) => CopySelectedCells();
        _pasteButton.Click += (_, _) => PasteCells();
        _undoButton.Click += (_, _) => Undo();
        _finishButton.Click += (_, _) => FinishPlan();
        _excelExportButton.Click += (_, _) => ExportExcel();

        _monthLabel.Font = new Font(Font.FontFamily, 14f, FontStyle.Bold);
        _monthLabel.Dock = DockStyle.Top;
        _monthLabel.Height = 52;
        _monthLabel.BackColor = AppTheme.Surface;
        _monthLabel.ForeColor = AppTheme.Ink;
        _monthLabel.TextAlign = ContentAlignment.MiddleCenter;

        _grid.Dock = DockStyle.Fill;
        _grid.AllowUserToAddRows = false;
        _grid.AllowUserToDeleteRows = false;
        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _grid.SelectionMode = DataGridViewSelectionMode.CellSelect;
        _grid.MultiSelect = true;
        _grid.RowHeadersVisible = false;
        _grid.RowTemplate.Height = 30;
        _grid.ColumnHeadersHeight = 42;
        _grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
        _grid.DataError += (_, _) => { };
        AppTheme.StyleGrid(_grid);
        _grid.CellBeginEdit += Grid_CellBeginEdit;
        _grid.CellEndEdit += Grid_CellEndEdit;
        _grid.CellValueChanged += Grid_CellValueChanged;
        _grid.CellFormatting += Grid_CellFormatting;
        _grid.CellDoubleClick += Grid_CellDoubleClick;

        _warningsPanel.Dock = DockStyle.Right;
        _warningsPanel.Width = 280;
        _warningsPanel.Padding = new Padding(10);
        _warningsPanel.BackColor = AppTheme.Surface;
        _warningList.Dock = DockStyle.Fill;
        _warningList.IntegralHeight = false;
        _warningList.BackColor = AppTheme.Surface;
        _warningList.BorderStyle = BorderStyle.None;
        _warningList.Font = AppTheme.BodyFont;
        _warningList.DoubleClick += WarningList_DoubleClick;
        _warningsPanel.Controls.Add(_warningList);
        _warningsTitle.Dock = DockStyle.Fill;
        _warningsTitle.Text = "Warnungen";
        _warningsTitle.Font = new Font(Font.FontFamily, 10f, FontStyle.Bold);
        _warningsTitle.ForeColor = AppTheme.Accent;
        _warningsTitle.TextAlign = ContentAlignment.MiddleLeft;
        _warningsToggleButton.Dock = DockStyle.Right;
        _warningsToggleButton.Width = 30;
        _warningsToggleButton.FlatStyle = FlatStyle.Flat;
        _warningsToggleButton.FlatAppearance.BorderSize = 0;
        _warningsToggleButton.BackColor = AppTheme.Surface;
        _warningsToggleButton.ForeColor = AppTheme.Accent;
        _warningsToggleButton.Click += (_, _) => SetWarningsExpanded(!_warningsExpanded);
        var warningHeader = new Panel
        {
            Dock = DockStyle.Top,
            Height = 28,
        };
        warningHeader.Controls.Add(_warningsTitle);
        warningHeader.Controls.Add(_warningsToggleButton);
        _warningsPanel.Controls.Add(warningHeader);
        SetWarningsExpanded(true);

        ConfigureGridColumns();
        Controls.Add(_grid);
        Controls.Add(_warningsPanel);
        Controls.Add(_monthLabel);
        Controls.Add(_toolbar);
        MainMenuStrip = null;
    }

    private void ConfigureGridColumns()
    {
        _loadingGrid = true;
        _grid.Rows.Clear();
        _grid.Columns.Clear();
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Date",
            HeaderText = "Datum / Wochentag",
            ReadOnly = true,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
            Width = 170,
            Frozen = true
        });

        if (_isMatrixView)
        {
            foreach (var employee in _employees)
                _grid.Columns.Add(CreateMatrixColumn(employee));
            if (_anonymizedEmployeeAssignments.Count > 0)
                _grid.Columns.Add(CreateAnonymizedAssignmentsColumn());
            _viewButton.Text = "Zur Schichtansicht";
        }
        else
        {
            _grid.Columns.Add(CreateEmployeeColumn("Shift1Employee", "Schicht 1 - Mitarbeitende"));
            _grid.Columns.Add(CreateKindColumn("Shift1Kind", "Schicht 1 - Art"));
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Shift1Time",
                HeaderText = "Schicht 1 - Zeit",
                ReadOnly = true,
                FillWeight = 16
            });
            _grid.Columns.Add(CreateEmployeeColumn("Shift2Employee", "Schicht 2 - Mitarbeitende"));
            _grid.Columns.Add(CreateKindColumn("Shift2Kind", "Schicht 2 - Art"));
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Shift2Time",
                HeaderText = "Schicht 2 - Zeit",
                ReadOnly = true,
                FillWeight = 16
            });
            if (_anonymizedEmployeeAssignments.Count > 0)
                _grid.Columns.Add(CreateAnonymizedAssignmentsColumn());
            _viewButton.Text = "Zur Mitarbeitenden-Matrix";
        }

        var choices = new List<EmployeeChoice> { new("", "") };
        choices.AddRange(_employees.Select(e => new EmployeeChoice(e.Id, $"{e.Name} ({e.Id})")));
        foreach (DataGridViewColumn column in _grid.Columns)
        {
            if (column is DataGridViewComboBoxColumn combo && column.Name.EndsWith("Employee"))
                combo.DataSource = choices;
        }
        _loadingGrid = false;
    }

    private static DataGridViewComboBoxColumn CreateMatrixColumn(Employee employee)
    {
        var column = new DataGridViewComboBoxColumn
        {
            Name = $"Matrix_{employee.Id}",
            HeaderText = employee.Name,
            FlatStyle = FlatStyle.Flat,
            FillWeight = 20,
            Tag = employee.Id,
            DisplayMember = "Name",
            ValueMember = "Value",
            DataSource = new[]
            {
                new MatrixChoice("", ""),
                new MatrixChoice("Shift1", "Schicht 1"),
                new MatrixChoice("Shift2", "Schicht 2"),
                new MatrixChoice("Vacation", "Urlaub"),
                new MatrixChoice("Sick", "Krank")
            }
        };
        column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        return column;
    }

    private static DataGridViewComboBoxColumn CreateEmployeeColumn(string name, string header)
    {
        return new DataGridViewComboBoxColumn
        {
            Name = name,
            HeaderText = header,
            DisplayMember = "Display",
            ValueMember = "Id",
            DataSource = null,
            FlatStyle = FlatStyle.Flat,
            FillWeight = 24
        };
    }

    private static DataGridViewTextBoxColumn CreateAnonymizedAssignmentsColumn()
        => new()
        {
            Name = "AnonymizedAssignments",
            HeaderText = "Anonymisierte Schichten",
            ReadOnly = true,
            FillWeight = 28
        };

    private static DataGridViewComboBoxColumn CreateKindColumn(string name, string header)
    {
        var column = new DataGridViewComboBoxColumn
        {
            Name = name,
            HeaderText = header,
            ValueMember = "Value",
            DisplayMember = "Name",
            FlatStyle = FlatStyle.Flat,
            FillWeight = 18
        };
        column.Items.Add(new ComboItem(0, "Arbeitszeit"));
        column.Items.Add(new ComboItem(1, "Urlaub"));
        column.Items.Add(new ComboItem(2, "Krank"));
        return column;
    }

    private void OpenDatabase()
    {
        var appFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Dienstplan");
        Directory.CreateDirectory(appFolder);
        _databasePath = Path.Combine(appFolder, "dienstplan.sqlite");
        _database = new AppDatabase(_databasePath);
        _database.SeedSpecialEventExamples();
    }

    private void LoadEmployees()
    {
        _employees.Clear();
        if (_database != null)
            _employees.AddRange(_database.LoadEmployees().Where(e => e.Active));
        RefreshEmployeeColumns();
    }

    private void SeedDefaultEmployees()
    {
        if (_database == null)
            return;
        if (_database.LoadEmployees().Count != 0)
            return;

        _database.SaveEmployee(new Employee("MA001", "Nicolai", true, "Mitarbeiter", 1));
        _database.SaveEmployee(new Employee("MA002", "Lotterschmid", true, "Mitarbeiter", 2));
        LoadEmployees();
    }

    private void RefreshEmployeeColumns()
    {
        ConfigureGridColumns();
    }

    private void NavigateMonth(int offset)
    {
        var currentMonth = new DateOnly(DateTime.Today.Year, DateTime.Today.Month, 1);
        var movingTowardCurrentMonth =
            (_month < currentMonth && offset > 0) ||
            (_month > currentMonth && offset < 0);

        if (movingTowardCurrentMonth)
            _month = currentMonth;
        else
            _month = _month.AddMonths(offset);

        LoadMonth();
    }

    private void LoadMonth()
    {
        if (_database == null)
            return;

        _undoStack.Clear();
        _pendingUndoSnapshot = null;
        UpdateUndoButton();
        UpdateMonthNavigation();
        _monthLabel.Text = _month.ToString("MMMM yyyy");
        var from = _month;
        var to = new DateOnly(_month.Year, _month.Month, DateTime.DaysInMonth(_month.Year, _month.Month));
        _shiftAssignments.Clear();
        foreach (var assignment in _database.LoadShifts(from, to))
            _shiftAssignments[(assignment.Date, assignment.Shift)] = assignment;

        for (var day = 1; day <= to.Day; day++)
        {
            var date = new DateOnly(_month.Year, _month.Month, day);
            foreach (var shift in Enum.GetValues<ShiftType>())
                _shiftAssignments.TryAdd((date, shift), new ShiftAssignment { Date = date, Shift = shift });
        }

        _employeeAssignments.Clear();
        _anonymizedEmployeeAssignments.Clear();
        foreach (var assignment in _database.LoadEmployeeDayAssignments(from, to))
        {
            if (assignment.EmployeeId is null)
                _anonymizedEmployeeAssignments.Add(assignment);
            else
                _employeeAssignments[(assignment.Date, assignment.EmployeeId)] = assignment;
        }

        ConfigureGridColumns();
        RenderMonth();
    }

    private void UpdateMonthNavigation()
    {
        var currentMonth = new DateOnly(DateTime.Today.Year, DateTime.Today.Month, 1);
        _previousButton.Text = _month > currentMonth
            ? "Aktueller Monat"
            : "< Voriger Monat";
        _nextButton.Text = _month < currentMonth
            ? "Aktueller Monat"
            : "Nächster Monat >";
    }

    private void RenderMonth()
    {
        _loadingGrid = true;
        _grid.Rows.Clear();
        _specialEventsByDate.Clear();
        var to = new DateOnly(_month.Year, _month.Month, DateTime.DaysInMonth(_month.Year, _month.Month));
        foreach (var eventGroup in _database!.LoadSpecialEvents(_month, to).GroupBy(eventItem => eventItem.Date))
            _specialEventsByDate.Add(eventGroup.Key, eventGroup.ToArray());
        if (_isMatrixView)
            RenderMatrixView();
        else
            RenderLegacyView();
        RefreshWarnings();
        _loadingGrid = false;
    }

    private void RenderMatrixView()
    {
        var to = new DateOnly(_month.Year, _month.Month, DateTime.DaysInMonth(_month.Year, _month.Month));
        for (var day = 1; day <= to.Day; day++)
        {
            var date = new DateOnly(_month.Year, _month.Month, day);
            var values = new List<object> { FormatDateWithSpecialEventIndicator(date) };
            foreach (var employee in _employees)
            {
                if (!_employeeAssignments.TryGetValue((date, employee.Id), out var assignment))
                {
                    values.Add("");
                    continue;
                }

                values.Add(assignment.Kind switch
                {
                    AssignmentKind.Vacation => "Vacation",
                    AssignmentKind.Sick => "Sick",
                    _ => assignment.Shift == ShiftType.Shift2 ? "Shift2" : "Shift1"
                });
            }

            if (_anonymizedEmployeeAssignments.Count > 0)
                values.Add(FormatAnonymizedAssignments(date));
            var rowIndex = _grid.Rows.Add(values.ToArray());
            _grid.Rows[rowIndex].Tag = date;
            SetSpecialEventToolTip(_grid.Rows[rowIndex], date);
            StyleDateRow(_grid.Rows[rowIndex], date);
        }
    }

    private void RenderLegacyView()
    {
        var settings = _database!.LoadSettings();
        var engine = new ShiftPlanEngine(settings);
        var to = new DateOnly(_month.Year, _month.Month, DateTime.DaysInMonth(_month.Year, _month.Month));
        _legacyDisplayedEmployees.Clear();

        for (var day = 1; day <= to.Day; day++)
        {
            var date = new DateOnly(_month.Year, _month.Month, day);
            var shift1 = GetLegacyShift(date, ShiftType.Shift1);
            var shift2 = GetLegacyShift(date, ShiftType.Shift2);
            var resolved1 = engine.Resolve(date, ShiftType.Shift1, shift1);
            var resolved2 = engine.Resolve(date, ShiftType.Shift2, shift2, shift1);
            var shift1Hints = BuildShiftHints(date, ShiftType.Shift1, resolved1);
            var shift2Hints = BuildShiftHints(date, ShiftType.Shift2, resolved2);
            var shift1Text = FormatTime(resolved1) + FormatShiftHintIndicator(shift1Hints);
            var shift2Text = FormatTime(resolved2) + FormatShiftHintIndicator(shift2Hints);
            var values = new object[]
            {
                FormatDateWithSpecialEventIndicator(date),
                shift1.EmployeeId ?? "",
                (int)shift1.Kind,
                shift1Text,
                shift2.EmployeeId ?? "",
                (int)shift2.Kind,
                shift2Text
            };
            if (_anonymizedEmployeeAssignments.Count > 0)
                values = values.Append(FormatAnonymizedAssignments(date)).ToArray();
            var rowIndex = _grid.Rows.Add(values);
            _grid.Rows[rowIndex].Tag = date;
            _grid.Rows[rowIndex].Cells["Shift1Time"].ToolTipText = shift1Hints;
            _grid.Rows[rowIndex].Cells["Shift2Time"].ToolTipText = shift2Hints;
            SetSpecialEventToolTip(_grid.Rows[rowIndex], date);
            StyleDateRow(_grid.Rows[rowIndex], date);
        }
    }

    private string FormatDateWithSpecialEventIndicator(DateOnly date)
    {
        var formattedDate = date.ToString("dd.MM.yyyy (ddd)");
        return _specialEventsByDate.ContainsKey(date) ? $"{formattedDate} ⓘ" : formattedDate;
    }

    private void SetSpecialEventToolTip(DataGridViewRow row, DateOnly date)
    {
        if (!_specialEventsByDate.TryGetValue(date, out var events))
            return;

        row.Cells["Date"].ToolTipText = string.Join(
            Environment.NewLine + Environment.NewLine,
            events.Select(FormatSpecialEventToolTip));
    }

    private static string FormatSpecialEventToolTip(SpecialEvent eventItem)
    {
        var details = new List<string> { $"Sonderveranstaltung am {eventItem.Date:dd.MM.yyyy}" };
        if (eventItem.StartTime.HasValue)
            details.Add($"Beginn: {eventItem.StartTime.Value:hh\\:mm}");
        AddDetail(details, "Art", eventItem.Kind);
        AddDetail(details, "Kino", eventItem.Cinema);
        AddDetail(details, "Film 35 mm", eventItem.Film35);
        AddDetail(details, "Preis", eventItem.Price);
        AddDetail(details, "Besucher", eventItem.Visitors);
        AddDetail(details, "Kontakt", eventItem.Contact);
        AddDetail(details, "Bemerkungen", eventItem.Remarks);
        return string.Join(Environment.NewLine, details);
    }

    private static void AddDetail(List<string> details, string label, string value)
    {
        if (!string.IsNullOrWhiteSpace(value))
            details.Add($"{label}: {value}");
    }

    private string FormatAnonymizedAssignments(DateOnly date)
    {
        var entries = _anonymizedEmployeeAssignments
            .Where(assignment => assignment.Date == date)
            .Select(assignment => assignment.Kind switch
            {
                AssignmentKind.Vacation => "Urlaub",
                AssignmentKind.Sick => "Krank",
                _ => assignment.Shift switch
                {
                    ShiftType.Shift1 => "Schicht 1",
                    ShiftType.Shift2 => "Schicht 2",
                    _ => "Arbeitszeit"
                }
            });

        return string.Join(", ", entries
            .GroupBy(entry => entry)
            .Select(group => group.Count() == 1
                ? $"{group.Key} (anonymisiert)"
                : $"{group.Key} ({group.Count()}x anonymisiert)"));
    }

    private ShiftAssignment GetLegacyShift(DateOnly date, ShiftType shift)
    {
        var stored = _shiftAssignments[(date, shift)];
        var employeeAssignment = _employeeAssignments.Values
            .Where(assignment => assignment.Date == date && assignment.Shift == shift)
            .OrderBy(GetEmployeeOrder)
            .FirstOrDefault();
        var employeeId = employeeAssignment?.EmployeeId;
        _legacyDisplayedEmployees[(date, shift)] = employeeId;
        return new ShiftAssignment
        {
            Date = date,
            Shift = shift,
            EmployeeId = employeeId,
            Kind = employeeAssignment?.Kind ?? AssignmentKind.Work,
            ManualStart = stored.ManualStart,
            ManualEnd = stored.ManualEnd,
            StartIsManual = stored.StartIsManual,
            EndIsManual = stored.EndIsManual
        };
    }

    private void StyleDateRow(DataGridViewRow row, DateOnly date)
    {
        if (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            row.DefaultCellStyle.BackColor = Color.FromArgb(248, 249, 251);
        if (date == DateOnly.FromDateTime(DateTime.Today))
        {
            row.DefaultCellStyle.BackColor = AppTheme.Today;
            row.DefaultCellStyle.Font = _todayFont;
        }

        row.Height = 38;
    }

    private static string FormatTime(ResolvedShift shift)
        => $"{shift.Start:h\\:mm}-{(shift.EndsNextDay ? "+" : "")}{shift.End:h\\:mm}";

    private static string FormatShiftHintIndicator(string hints)
    {
        if (string.IsNullOrWhiteSpace(hints))
            return "";

        var indicators = new List<string>();
        if (hints.Contains("⚠", StringComparison.Ordinal))
            indicators.Add("⚠");
        if (hints.Contains("✎", StringComparison.Ordinal))
            indicators.Add("✎");
        if (hints.Contains("⌛", StringComparison.Ordinal))
            indicators.Add("⌛");
        if (indicators.Count == 0)
            indicators.Add("ⓘ");

        return " " + string.Join(" ", indicators);
    }

    private string BuildShiftHints(
        DateOnly date,
        ShiftType shift,
        ResolvedShift resolved)
    {
        if (_database == null)
            return "";

        var hints = new List<string>();
        var events = _database.LoadSpecialEvents(date, date);
        foreach (var eventItem in events)
        {
            if (eventItem.StartTime is null)
            {
                hints.Add("⚠ Uhrzeit fehlt");
                continue;
            }

            var eventTime = new DateTimeOffset(
                date.Year, date.Month, date.Day,
                eventItem.StartTime.Value.Hours,
                eventItem.StartTime.Value.Minutes,
                0,
                TimeSpan.Zero);
            var settings = _database.LoadSettings();
            var periods = _database.LoadSchoolCinemaPeriods(date, date);
            var engine = new ShiftPlanEngine(settings, periods);
            if (engine.HasOverlappingShift(eventTime, resolved))
            {
                hints.Add($"{eventItem.Kind} | {eventItem.Cinema} | {eventItem.StartTime.Value:h\\:mm}");
                if (eventItem.Kind.Contains("Übergabe", StringComparison.OrdinalIgnoreCase))
                    hints.Add("Übergabe");
            }

            if (eventItem.StartTime.Value < resolved.Start ||
                eventItem.StartTime.Value > resolved.End)
            {
                hints.Add("⚠ außerhalb regulaerer Zeit");
            }
        }

        var stored = _shiftAssignments[(date, shift)];
        if (stored.StartIsManual || stored.EndIsManual)
            hints.Add("✎ manuell geändert");

        var latest = _database.LoadChangeLog(500)
            .FirstOrDefault(entry =>
                entry.Target == $"{date:yyyy-MM-dd}/S{(shift == ShiftType.Shift1 ? 1 : 2)}");
        if (latest != null)
            hints.Add($"⌛ {latest.ChangeKind}: {latest.PreviousValue} -> {latest.NewValue}");

        return string.Join(" • ", hints);
    }

    private void RefreshWarnings()
    {
        _warnings.Clear();
        if (_database == null)
        {
            _warningList.Items.Clear();
            _warningSignatures.Clear();
            _warningsPanel.Visible = false;
            return;
        }

        var today = DateOnly.FromDateTime(DateTime.Today);
        var settings = _database.LoadSettings();
        var periods = _database.LoadSchoolCinemaPeriods(_month, _month.AddMonths(1).AddDays(-1));
        var engine = new ShiftPlanEngine(settings, periods);
        var to = new DateOnly(_month.Year, _month.Month, DateTime.DaysInMonth(_month.Year, _month.Month));
        var eventsByDate = _database.LoadSpecialEvents(_month, to)
            .GroupBy(eventItem => eventItem.Date)
            .ToDictionary(group => group.Key, group => group.AsEnumerable());

        for (var day = 1; day <= to.Day; day++)
        {
            var date = new DateOnly(_month.Year, _month.Month, day);
            var shift1 = GetLegacyShift(date, ShiftType.Shift1);
            var shift2 = GetLegacyShift(date, ShiftType.Shift2);
            var events = eventsByDate.TryGetValue(date, out var dateEvents)
                ? dateEvents
                : Enumerable.Empty<SpecialEvent>();
            foreach (var ruleWarning in engine.GetRuleWarnings(
                         date,
                         shift1,
                         shift2,
                         events))
            {
                if (ruleWarning.Date >= today)
                    _warnings.Add((ruleWarning.Date, ruleWarning.Shift, ruleWarning.Message));
            }
        }

        _warningList.BeginUpdate();
        _warningList.Items.Clear();
        foreach (var warning in _warnings)
            _warningList.Items.Add(warning.Message);
        _warningList.EndUpdate();

        var newSignatures = _warnings
            .Select(warning => $"{warning.Date:yyyy-MM-dd}|{warning.Shift}|{warning.Message}")
            .ToHashSet(StringComparer.Ordinal);
        var hasNewWarning = newSignatures.Any(signature => !_warningSignatures.Contains(signature));
        _warningSignatures.Clear();
        foreach (var signature in newSignatures)
            _warningSignatures.Add(signature);

        _warningsPanel.Visible = _warnings.Count > 0;
        if (hasNewWarning)
            SetWarningsExpanded(true);
    }

    private void SetWarningsExpanded(bool expanded)
    {
        _warningsExpanded = expanded;
        _warningList.Visible = expanded;
        _warningsTitle.Visible = expanded;
        _warningsPanel.Width = expanded ? 260 : 42;
        _warningsToggleButton.Text = expanded ? ">" : "<";
        _warningsToggleButton.AccessibleName = expanded
            ? "Warnungsleiste einklappen"
            : "Warnungsleiste ausklappen";
    }

    private void WarningList_DoubleClick(object? sender, EventArgs e)
    {
        if (_warningList.SelectedIndex < 0 || _warningList.SelectedIndex >= _warnings.Count)
            return;
        var warning = _warnings[_warningList.SelectedIndex];
        if (warning.Date.Month != _month.Month || warning.Date.Year != _month.Year)
        {
            _month = new DateOnly(warning.Date.Year, warning.Date.Month, 1);
            LoadMonth();
        }
        if (_isMatrixView)
            ToggleView();

        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.Tag is DateOnly date && date == warning.Date)
            {
                _grid.ClearSelection();
                _grid.Rows[row.Index].Selected = true;
                _grid.CurrentCell = _grid.Rows[row.Index].Cells[
                    warning.Shift == ShiftType.Shift2 ? "Shift2Time" : "Shift1Time"];
                _grid.FirstDisplayedScrollingRowIndex = row.Index;
                break;
            }
        }
    }

    private void Grid_CellBeginEdit(object? sender, DataGridViewCellCancelEventArgs e)
    {
        if (_loadingGrid || e.RowIndex < 0 || e.ColumnIndex < 0 ||
            _grid.Rows[e.RowIndex].Cells[e.ColumnIndex].ReadOnly)
            return;

        if (_pendingUndoSnapshot == null)
            _pendingUndoSnapshot = CaptureUndoSnapshot();
    }

    private void Grid_CellEndEdit(object? sender, DataGridViewCellEventArgs e)
    {
        if (_pendingUndoSnapshot == null)
            return;

        var snapshot = _pendingUndoSnapshot;
        _pendingUndoSnapshot = null;
        if (!SnapshotMatches(snapshot))
            PushUndoSnapshot(snapshot);
    }

    private void Grid_CellValueChanged(object? sender, DataGridViewCellEventArgs e)
    {
        if (_loadingGrid || e.RowIndex < 0)
            return;

        if (_grid.Rows[e.RowIndex].Tag is not DateOnly date)
            return;
        if (_isMatrixView)
        {
            var column = _grid.Columns[e.ColumnIndex];
            if (column.Tag is not string employeeId)
                return;

            var value = _grid.Rows[e.RowIndex].Cells[e.ColumnIndex].Value?.ToString() ?? "";
            UpdateMatrixAssignment(date, employeeId, value);
            if (_applyingWeekdayComplement)
                return;

            if (date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) &&
                value is "Shift1" or "Shift2")
            {
                var shift = value == "Shift1" ? ShiftType.Shift1 : ShiftType.Shift2;
                AssignWeekdayComplement(date, employeeId, shift, e.RowIndex, true);
            }

            if (value == "Shift1" &&
                date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            {
                var complementId = employeeId switch
                {
                    "MA001" => "MA002",
                    "MA002" => "MA001",
                    _ => null
                };
                if (complementId != null &&
                    !_employeeAssignments.ContainsKey((date, complementId)) &&
                    _grid.Columns[$"Matrix_{complementId}"] is { } complementColumn)
                {
                    _grid.Rows[e.RowIndex].Cells[complementColumn.Index].Value = "Shift2";
                }
            }
            return;
        }

        if (_applyingWeekdayComplement)
            return;

        var columnName = _grid.Columns[e.ColumnIndex].Name;
        if (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
        {
            var shift1EmployeeColumn = _grid.Columns["Shift1Employee"];
            if (shift1EmployeeColumn != null &&
                e.ColumnIndex == shift1EmployeeColumn.Index)
            {
                var selectedId = _grid.Rows[e.RowIndex].Cells[e.ColumnIndex].Value?.ToString();
                var complementId = selectedId switch
                {
                    "MA001" => "MA002",
                    "MA002" => "MA001",
                    _ => null
                };
                if (complementId != null)
                {
                    var complementCell = _grid.Rows[e.RowIndex].Cells["Shift2Employee"];
                    var complementValue = complementCell.Value as string;
                    if (string.IsNullOrWhiteSpace(complementValue))
                        complementCell.Value = complementId;
                }
            }
            return;
        }

        var sourceShift = columnName switch
        {
            "Shift1Employee" => ShiftType.Shift1,
            "Shift2Employee" => ShiftType.Shift2,
            _ => (ShiftType?)null
        };
        if (sourceShift is null)
            return;

        var kindColumnName = sourceShift == ShiftType.Shift1 ? "Shift1Kind" : "Shift2Kind";
        var kindValue = _grid.Rows[e.RowIndex].Cells[kindColumnName].Value?.ToString();
        if (!int.TryParse(kindValue, out var kind) || (AssignmentKind)kind != AssignmentKind.Work)
            return;

        var employeeIdValue = _grid.Rows[e.RowIndex].Cells[e.ColumnIndex].Value?.ToString();
        if (!string.IsNullOrWhiteSpace(employeeIdValue))
            AssignWeekdayComplement(date, employeeIdValue, sourceShift.Value, e.RowIndex, false);
    }

    private void AssignWeekdayComplement(
        DateOnly date,
        string employeeId,
        ShiftType sourceShift,
        int rowIndex,
        bool matrixView)
    {
        var sourceEmployee = _employees.FirstOrDefault(employee => employee.Id == employeeId);
        if (sourceEmployee is null || !EmployeeDayAssignmentEditor.IsFullTime(sourceEmployee))
            return;

        var candidates = EmployeeDayAssignmentEditor.GetWeekdayComplementCandidates(
            _employees,
            employeeId);
        if (candidates.Count == 0)
            return;

        var complement = candidates.Count == 1
            ? candidates[0]
            : SelectWeekdayComplement(candidates);
        if (complement is null)
            return;

        var complementShift = sourceShift == ShiftType.Shift1
            ? ShiftType.Shift2
            : ShiftType.Shift1;
        _applyingWeekdayComplement = true;
        try
        {
            if (matrixView)
            {
                var complementColumn = _grid.Columns
                    .Cast<DataGridViewColumn>()
                    .FirstOrDefault(column => column.Tag as string == complement.Id);
                if (complementColumn is not null)
                {
                    _grid.Rows[rowIndex].Cells[complementColumn.Index].Value =
                        complementShift == ShiftType.Shift1 ? "Shift1" : "Shift2";
                }
            }
            else
            {
                var columnName = complementShift == ShiftType.Shift1
                    ? "Shift1Employee"
                    : "Shift2Employee";
                _grid.Rows[rowIndex].Cells[columnName].Value = complement.Id;
            }
        }
        finally
        {
            _applyingWeekdayComplement = false;
        }
    }

    private Employee? SelectWeekdayComplement(IReadOnlyList<Employee> candidates)
    {
        using var dialog = new Form
        {
            Text = "Andere Vollzeitkraft auswählen",
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MinimizeBox = false,
            MaximizeBox = false,
            ClientSize = new Size(360, 125)
        };
        var label = new Label
        {
            Left = 12,
            Top = 12,
            Width = 336,
            Text = "Bitte die Vollzeitkraft für die andere Schicht auswählen."
        };
        var choices = candidates
            .Select(employee => new EmployeeChoice(employee.Id, $"{employee.Name} ({employee.Id})"))
            .ToList();
        var combo = new ComboBox
        {
            Left = 12,
            Top = 40,
            Width = 336,
            DropDownStyle = ComboBoxStyle.DropDownList,
            DisplayMember = nameof(EmployeeChoice.Display),
            ValueMember = nameof(EmployeeChoice.Id),
            DataSource = choices
        };
        var cancel = new Button
        {
            Text = "Abbrechen",
            DialogResult = DialogResult.Cancel,
            Left = 168,
            Top = 82,
            Width = 85
        };
        var select = new Button
        {
            Text = "Übernehmen",
            DialogResult = DialogResult.OK,
            Left = 263,
            Top = 82,
            Width = 85
        };
        dialog.Controls.AddRange(new Control[] { label, combo, cancel, select });
        dialog.CancelButton = cancel;
        dialog.AcceptButton = select;
        return dialog.ShowDialog(this) == DialogResult.OK
            ? candidates.FirstOrDefault(employee =>
                employee.Id == (combo.SelectedItem as EmployeeChoice)?.Id)
            : null;
    }

    private void Grid_CellDoubleClick(object? sender, DataGridViewCellEventArgs e)
    {
        if (_isMatrixView || e.RowIndex < 0 || e.ColumnIndex < 0)
            return;
        if (_grid.Rows[e.RowIndex].Tag is not DateOnly date)
            return;

        var columnName = _grid.Columns[e.ColumnIndex].Name;
        if (columnName is not ("Shift1Time" or "Shift2Time"))
            return;
        var shift = columnName == "Shift1Time" ? ShiftType.Shift1 : ShiftType.Shift2;
        EditShiftTime(date, shift);
    }

    private void EditShiftTime(DateOnly date, ShiftType shift)
    {
        var stored = _shiftAssignments[(date, shift)];
        var settings = _database!.LoadSettings();
        var periods = _database.LoadSchoolCinemaPeriods(date, date);
        var engine = new ShiftPlanEngine(settings, periods);
        var shift1 = _shiftAssignments[(date, ShiftType.Shift1)];
        var resolved = engine.Resolve(date, shift, stored,
            shift == ShiftType.Shift2 ? shift1 : stored);

        using var dialog = new Form
        {
            Text = $"Schichtzeit bearbeiten - {date:dd.MM.yyyy}",
            StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(430, 210),
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false
        };
        var startLabel = new Label { Left = 20, Top = 20, Width = 80, Text = "Beginn:" };
        var startBox = new TextBox { Left = 100, Top = 16, Width = 100, Text = resolved.Start.ToString(@"hh\:mm") };
        var endLabel = new Label { Left = 220, Top = 20, Width = 50, Text = "Ende:" };
        var endBox = new TextBox { Left = 270, Top = 16, Width = 100, Text = resolved.End.ToString(@"hh\:mm") };
        var info = new Label
        {
            Left = 20,
            Top = 55,
            Width = 390,
            Height = 70,
            Text = $"Alte Zeit: {resolved.Start:hh\\:mm}-{resolved.End:hh\\:mm}\n" +
                   "Die Entscheidung wird für die manuelle Änderung gespeichert."
        };
        var cancel = new Button { Text = "Abbrechen", DialogResult = DialogResult.Cancel, Left = 20, Top = 140, Width = 110 };
        var keep = new Button { Text = "Manuell behalten", DialogResult = DialogResult.Ignore, Left = 140, Top = 140, Width = 130 };
        var apply = new Button { Text = "Automatisch übernehmen", DialogResult = DialogResult.Yes, Left = 280, Top = 140, Width = 130 };
        dialog.Controls.AddRange(new Control[] { startLabel, startBox, endLabel, endBox, info, cancel, keep, apply });
        dialog.AcceptButton = apply;
        dialog.CancelButton = cancel;

        var result = dialog.ShowDialog(this);
        if (result == DialogResult.Cancel)
            return;
        if (!TimeSpan.TryParseExact(startBox.Text, @"hh\:mm", null, out var start) ||
            !TimeSpan.TryParseExact(endBox.Text, @"hh\:mm", null, out var end))
        {
            MessageBox.Show("Bitte Beginn und Ende im Format HH:mm eingeben.", "Schichtzeit",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var undoSnapshot = CaptureUndoSnapshot();
        CapturePendingLegacyView();
        var previous = FormatTime(resolved);
        stored.ManualStart = start;
        stored.ManualEnd = end;
        stored.StartIsManual = true;
        stored.EndIsManual = true;

        if (shift == ShiftType.Shift1)
        {
            var shift2 = _shiftAssignments[(date, ShiftType.Shift2)];
            if (!shift2.StartIsManual)
            {
                var suggested = end - TimeSpan.FromMinutes(30);
                var dependentChoice = ShowDependentTimeDialog(
                    $"Alte Schicht-1-Zeit: {previous}\nNeue Schicht-1-Zeit: {start:hh\\:mm}-{end:hh\\:mm}",
                    $"Abhängige Schicht-2-Zeit: Beginn {suggested:hh\\:mm}");
                if (dependentChoice == DialogResult.Cancel)
                    return;
                if (dependentChoice == DialogResult.Yes)
                {
                    shift2.ManualStart = suggested;
                    shift2.StartIsManual = false;
                    _database.SaveShift(shift2);
                    _database.SaveChangeLog($"{date:yyyy-MM-dd}/S2/Start",
                        shift2.ManualStart?.ToString(@"hh\:mm") ?? "",
                        suggested.ToString(@"hh\:mm"), "automatisch", "Regel/Einstellung");
                }
            }
        }

        _database.SaveShift(stored);
        _database.SaveChangeLog($"{date:yyyy-MM-dd}/S{(shift == ShiftType.Shift1 ? 1 : 2)}",
            previous, $"{start:hh\\:mm}-{end:hh\\:mm}", "manuell", "Nutzer");
        PushUndoSnapshot(undoSnapshot);
        RenderMonth();
    }

    private void CapturePendingLegacyView()
    {
        if (_isMatrixView)
            return;

        _grid.EndEdit();
        _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        CaptureLegacyView();
    }

    private DialogResult ShowDependentTimeDialog(string oldAndNew, string dependent)
    {
        using var dialog = new Form
        {
            Text = "Konflikt / Zeitabgleich",
            StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(520, 230),
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false
        };
        var info = new Label
        {
            Left = 20,
            Top = 20,
            Width = 480,
            Height = 100,
            Text = oldAndNew + "\n" + dependent
        };
        var auto = new Button { Text = "Automatisch übernehmen", DialogResult = DialogResult.Yes, Left = 20, Top = 150, Width = 150 };
        var manual = new Button { Text = "Manuell behalten", DialogResult = DialogResult.Ignore, Left = 180, Top = 150, Width = 150 };
        var cancel = new Button { Text = "Abbrechen", DialogResult = DialogResult.Cancel, Left = 340, Top = 150, Width = 150 };
        dialog.Controls.AddRange(new Control[] { info, auto, manual, cancel });
        dialog.CancelButton = cancel;
        return dialog.ShowDialog(this);
    }

    private void OpenSettings()
    {
        var settings = _database!.LoadSettings();
        using var dialog = new Form
        {
            Text = "Einstellungen",
            StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(430, 320),
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false
        };
        var labels = new[] { "Schicht 1 Beginn", "Schicht 1 Ende", "Schicht 2 Beginn",
            "Schicht 2 Ende", "Fr/SA Schicht 2 Ende", "Schulkino Schicht 1 Beginn", "Warngrenze (Minuten)" };
        var values = new[] {
            settings.Shift1Start, settings.Shift1End, settings.Shift2Start, settings.Shift2End,
            settings.FridaySaturdayShift2End, settings.SchoolCinemaShift1Start,
            TimeSpan.FromMinutes(settings.WarningThresholdMinutes)
        };
        var boxes = new TextBox[values.Length];
        for (var i = 0; i < labels.Length; i++)
        {
            dialog.Controls.Add(new Label { Left = 20, Top = 20 + i * 34, Width = 180, Text = labels[i] });
            boxes[i] = new TextBox
            {
                Left = 210,
                Top = 16 + i * 34,
                Width = 180,
                Text = i == 6 ? settings.WarningThresholdMinutes.ToString() : values[i].ToString(@"hh\:mm")
            };
            dialog.Controls.Add(boxes[i]);
        }
        var cancel = new Button { Text = "Abbrechen", DialogResult = DialogResult.Cancel, Left = 20, Top = 270, Width = 110 };
        var save = new Button { Text = "Übernehmen", DialogResult = DialogResult.OK, Left = 280, Top = 270, Width = 110 };
        dialog.Controls.AddRange(new Control[] { cancel, save });
        dialog.CancelButton = cancel;
        dialog.AcceptButton = save;
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        if (!TimeSpan.TryParseExact(boxes[0].Text, @"hh\:mm", null, out var s1s) ||
            !TimeSpan.TryParseExact(boxes[1].Text, @"hh\:mm", null, out var s1e) ||
            !TimeSpan.TryParseExact(boxes[2].Text, @"hh\:mm", null, out var s2s) ||
            !TimeSpan.TryParseExact(boxes[3].Text, @"hh\:mm", null, out var s2e) ||
            !TimeSpan.TryParseExact(boxes[4].Text, @"hh\:mm", null, out var fs2e) ||
            !TimeSpan.TryParseExact(boxes[5].Text, @"hh\:mm", null, out var school) ||
            !int.TryParse(boxes[6].Text, out var threshold) || threshold < 0)
        {
            MessageBox.Show("Bitte alle Zeiten im Format HH:mm und die Warngrenze als Minutenzahl eingeben.",
                "Einstellungen", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        settings.Shift1Start = s1s;
        settings.Shift1End = s1e;
        settings.Shift2Start = s2s;
        settings.Shift2End = s2e;
        settings.FridaySaturdayShift2End = fs2e;
        settings.SchoolCinemaShift1Start = school;
        settings.WarningThresholdMinutes = threshold;
        _database.SaveSettings(settings);
        _database.SaveChangeLog("Einstellungen", "", "Schichtzeiten/Warngrenze geändert", "manuell", "Nutzer");
        LoadMonth();
    }

    private void FinishPlan()
    {
        if (_warnings.Count > 0)
        {
            var missingTime = _warnings.Any(w => w.Message.Contains("Fehlende Uhrzeit"));
            var confirmText = missingTime
                ? "Es gibt fehlende Eventzeiten. Beenden trotzdem bestätigen?"
                : "Es gibt Warnungen. Trotzdem beenden?";
            var confirmation = MessageBox.Show(confirmText, "Dienstplan beenden",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (confirmation != DialogResult.Yes)
                return;
        }
        MessageBox.Show("Der Dienstplan wurde bestätigt/beendet.", "Dienstplan",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (!_isMatrixView || e.RowIndex < 0 || e.ColumnIndex == 0)
            return;

        e.CellStyle.BackColor = e.Value?.ToString() switch
        {
            "Shift1" or "Shift2" => AppTheme.Work,
            "Vacation" => AppTheme.Vacation,
            "Sick" => AppTheme.Sick,
            _ => e.CellStyle.BackColor
        };
    }

    private void UpdateMatrixAssignment(DateOnly date, string employeeId, string value)
    {
        var key = (date, employeeId);
        switch (value)
        {
            case "":
                _employeeAssignments.Remove(key);
                break;
            case "Shift1":
                _employeeAssignments[key] = new EmployeeDayAssignment(
                    date, employeeId, ShiftType.Shift1, AssignmentKind.Work);
                break;
            case "Shift2":
                _employeeAssignments[key] = new EmployeeDayAssignment(
                    date, employeeId, ShiftType.Shift2, AssignmentKind.Work);
                break;
            case "Vacation":
                _employeeAssignments[key] = new EmployeeDayAssignment(
                    date,
                    employeeId,
                    _employeeAssignments.TryGetValue(key, out var vacation) ? vacation.Shift : null,
                    AssignmentKind.Vacation);
                break;
            case "Sick":
                _employeeAssignments[key] = new EmployeeDayAssignment(
                    date,
                    employeeId,
                    _employeeAssignments.TryGetValue(key, out var sick) ? sick.Shift : null,
                    AssignmentKind.Sick);
                break;
        }
    }

    private void ToggleView()
    {
        _grid.EndEdit();
        _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        if (_isMatrixView)
            CaptureMatrixView();
        else
            CaptureLegacyView();

        _isMatrixView = !_isMatrixView;
        _database?.SetMetadata("schedule_view", _isMatrixView ? "matrix" : "legacy");
        _undoStack.Clear();
        _pendingUndoSnapshot = null;
        UpdateUndoButton();
        ConfigureGridColumns();
        RenderMonth();
    }

    private void CaptureMatrixView()
    {
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.Tag is not DateOnly date)
                continue;

            foreach (DataGridViewColumn column in _grid.Columns)
            {
                if (column.Tag is not string employeeId)
                    continue;

                var value = row.Cells[column.Index].Value?.ToString() ?? "";
                UpdateMatrixAssignment(date, employeeId, value);
            }
        }
    }

    private void CaptureLegacyView()
    {
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.Tag is not DateOnly date)
                continue;

            CaptureLegacySlot(row, date, ShiftType.Shift1, "Shift1Employee", "Shift1Kind");
            CaptureLegacySlot(row, date, ShiftType.Shift2, "Shift2Employee", "Shift2Kind");
        }
    }

    private void CaptureLegacySlot(
        DataGridViewRow row,
        DateOnly date,
        ShiftType shift,
        string employeeColumn,
        string kindColumn)
    {
        var key = (date, shift);
        _legacyDisplayedEmployees.TryGetValue(key, out var previousId);
        var employeeId = row.Cells[employeeColumn].Value?.ToString();
        var kind = int.TryParse(row.Cells[kindColumn].Value?.ToString(), out var value)
            ? (AssignmentKind)value
            : AssignmentKind.Work;

        var captured = EmployeeDayAssignmentEditor.CaptureLegacySlot(
            _employeeAssignments.Values,
            date,
            shift,
            previousId,
            employeeId,
            kind);
        _employeeAssignments.Clear();
        foreach (var assignment in captured)
        {
            if (assignment.EmployeeId is not null)
                _employeeAssignments[(assignment.Date, assignment.EmployeeId)] = assignment;
        }
        _legacyDisplayedEmployees[key] = string.IsNullOrWhiteSpace(employeeId) ? null : employeeId;
    }

    private UndoSnapshot CaptureUndoSnapshot()
    {
        var gridValues = new Dictionary<(int Row, int Column), string?>();
        foreach (DataGridViewRow row in _grid.Rows)
        {
            foreach (DataGridViewColumn column in _grid.Columns)
            {
                gridValues[(row.Index, column.Index)] =
                    row.Cells[column.Index].Value?.ToString();
            }
        }

        var employeeAssignments = _employeeAssignments.ToDictionary(
            pair => pair.Key,
            pair => pair.Value);
        var shiftAssignments = _shiftAssignments.ToDictionary(
            pair => pair.Key,
            pair => new ShiftAssignment
            {
                Date = pair.Value.Date,
                Shift = pair.Value.Shift,
                EmployeeId = pair.Value.EmployeeId,
                Kind = pair.Value.Kind,
                ManualStart = pair.Value.ManualStart,
                ManualEnd = pair.Value.ManualEnd,
                StartIsManual = pair.Value.StartIsManual,
                EndIsManual = pair.Value.EndIsManual
            });

        return new UndoSnapshot(
            _month,
            _isMatrixView,
            employeeAssignments,
            _anonymizedEmployeeAssignments.ToList(),
            shiftAssignments,
            _legacyDisplayedEmployees.ToDictionary(pair => pair.Key, pair => pair.Value),
            gridValues);
    }

    private bool SnapshotMatches(UndoSnapshot snapshot)
    {
        var current = CaptureUndoSnapshot();
        if (current.EmployeeAssignments.Count != snapshot.EmployeeAssignments.Count ||
            current.AnonymizedEmployeeAssignments.Count != snapshot.AnonymizedEmployeeAssignments.Count ||
            current.ShiftAssignments.Count != snapshot.ShiftAssignments.Count ||
            current.GridValues.Count != snapshot.GridValues.Count)
            return false;

        foreach (var pair in snapshot.EmployeeAssignments)
        {
            if (!current.EmployeeAssignments.TryGetValue(pair.Key, out var assignment) ||
                !Equals(assignment, pair.Value))
                return false;
        }
        foreach (var pair in snapshot.ShiftAssignments)
        {
            if (!current.ShiftAssignments.TryGetValue(pair.Key, out var assignment))
                return false;
            if (assignment.EmployeeId != pair.Value.EmployeeId ||
                assignment.Kind != pair.Value.Kind ||
                assignment.ManualStart != pair.Value.ManualStart ||
                assignment.ManualEnd != pair.Value.ManualEnd ||
                assignment.StartIsManual != pair.Value.StartIsManual ||
                assignment.EndIsManual != pair.Value.EndIsManual)
                return false;
        }
        foreach (var pair in snapshot.GridValues)
        {
            if (!current.GridValues.TryGetValue(pair.Key, out var value) || value != pair.Value)
                return false;
        }
        for (var index = 0; index < snapshot.AnonymizedEmployeeAssignments.Count; index++)
        {
            if (!Equals(snapshot.AnonymizedEmployeeAssignments[index],
                    current.AnonymizedEmployeeAssignments[index]))
                return false;
        }
        return true;
    }

    private void PushUndoSnapshot(UndoSnapshot snapshot)
    {
        _undoStack.Push(snapshot);
        UpdateUndoButton();
    }

    private void UpdateUndoButton()
    {
        _undoButton.Enabled = _undoStack.Count > 0;
    }

    private void Undo()
    {
        if (_undoStack.Count == 0)
            return;

        _grid.EndEdit();
        _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        _pendingUndoSnapshot = null;
        var snapshot = _undoStack.Pop();
        if (snapshot.Month != _month || snapshot.IsMatrixView != _isMatrixView)
        {
            UpdateUndoButton();
            return;
        }

        _employeeAssignments.Clear();
        foreach (var pair in snapshot.EmployeeAssignments)
            _employeeAssignments[pair.Key] = pair.Value;
        _anonymizedEmployeeAssignments.Clear();
        _anonymizedEmployeeAssignments.AddRange(snapshot.AnonymizedEmployeeAssignments);
        _shiftAssignments.Clear();
        foreach (var pair in snapshot.ShiftAssignments)
            _shiftAssignments[pair.Key] = pair.Value;
        _legacyDisplayedEmployees.Clear();
        foreach (var pair in snapshot.LegacyDisplayedEmployees)
            _legacyDisplayedEmployees[pair.Key] = pair.Value;

        if (_database != null)
        {
            var from = _month;
            var to = new DateOnly(_month.Year, _month.Month,
                DateTime.DaysInMonth(_month.Year, _month.Month));
            _database.ReplaceEmployeeDayAssignments(
                from,
                to,
                _employeeAssignments.Values.Concat(_anonymizedEmployeeAssignments));
            foreach (var assignment in _shiftAssignments.Values)
                _database.SaveShift(assignment);
        }

        _loadingGrid = true;
        RenderMonth();
        _loadingGrid = false;
        UpdateUndoButton();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.Z))
        {
            Undo();
            return true;
        }
        if (_grid.ContainsFocus && keyData == (Keys.Control | Keys.C))
        {
            _grid.EndEdit();
            CopySelectedCells();
            return true;
        }
        if (_grid.ContainsFocus && keyData == (Keys.Control | Keys.V))
        {
            _grid.EndEdit();
            PasteCells();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void CopySelectedCells()
    {
        var currentCell = _grid.CurrentCell;
        if (currentCell == null)
            return;

        var selected = _grid.SelectedCells;
        var rowIndexes = selected.Count == 0
            ? new[] { currentCell.RowIndex }
            : selected.Cast<DataGridViewCell>().Select(cell => cell.RowIndex).ToArray();
        var columnIndexes = selected.Count == 0
            ? new[] { currentCell.ColumnIndex }
            : selected.Cast<DataGridViewCell>().Select(cell => cell.ColumnIndex).ToArray();
        var firstRow = rowIndexes.Min();
        var lastRow = rowIndexes.Max();
        var firstColumn = columnIndexes.Min();
        var lastColumn = columnIndexes.Max();
        var lines = new List<string>();

        for (var rowIndex = firstRow; rowIndex <= lastRow; rowIndex++)
        {
            var values = new List<string>();
            for (var columnIndex = firstColumn; columnIndex <= lastColumn; columnIndex++)
            {
                var cell = _grid.Rows[rowIndex].Cells[columnIndex];
                values.Add(FormatClipboardCell(cell));
            }
            lines.Add(string.Join("\t", values));
        }

        Clipboard.SetText(string.Join(Environment.NewLine, lines));
    }

    private static string FormatClipboardCell(DataGridViewCell cell)
    {
        var columnName = cell.OwningColumn?.Name ?? "";
        if (columnName.StartsWith("Matrix_", StringComparison.Ordinal))
        {
            return cell.Value?.ToString() switch
            {
                "Shift1" => "Schicht 1",
                "Shift2" => "Schicht 2",
                "Vacation" => "Urlaub",
                "Sick" => "Krank",
                _ => ""
            };
        }

        if (columnName.EndsWith("Employee", StringComparison.Ordinal))
        {
            var id = cell.Value?.ToString();
            return string.IsNullOrEmpty(id) ? "" : id;
        }

        if (columnName.EndsWith("Kind", StringComparison.Ordinal))
        {
            return cell.Value?.ToString() switch
            {
                "0" => "Arbeitszeit",
                "1" => "Urlaub",
                "2" => "Krank",
                _ => ""
            };
        }

        return cell.FormattedValue?.ToString() ?? "";
    }

    private void PasteCells()
    {
        var currentCell = _grid.CurrentCell;
        if (currentCell == null || !Clipboard.ContainsText())
            return;

        var text = Clipboard.GetText();
        var rows = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').ToList();
        while (rows.Count > 0 && rows[^1].Length == 0)
            rows.RemoveAt(rows.Count - 1);
        if (rows.Count == 0)
            return;

        var values = rows.Select(row => row.Split('\t')).ToArray();
        var startRow = currentCell.RowIndex;
        var startColumn = currentCell.ColumnIndex;
        if (startRow + values.Length > _grid.Rows.Count ||
            startColumn + values.Max(row => row.Length) > _grid.Columns.Count)
        {
            MessageBox.Show(
                "Der eingefügte Zellbereich passt nicht vollständig in diesen Monat.",
                "Einfügen",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        var changes = new List<(DataGridViewCell Cell, object Value)>();
        for (var rowOffset = 0; rowOffset < values.Length; rowOffset++)
        {
            for (var columnOffset = 0; columnOffset < values[rowOffset].Length; columnOffset++)
            {
                var cell = _grid.Rows[startRow + rowOffset].Cells[startColumn + columnOffset];
                if (cell.ReadOnly)
                    continue;

                if (!TryParseClipboardValue(cell, values[rowOffset][columnOffset], out var parsed))
                {
                    MessageBox.Show(
                        $"„{values[rowOffset][columnOffset]}“ ist kein gültiger Wert für „{cell.OwningColumn?.HeaderText}“.",
                        "Einfügen",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }

                changes.Add((cell, parsed));
            }
        }

        if (changes.Count == 0)
            return;

        var snapshot = CaptureUndoSnapshot();
        foreach (var (cell, value) in changes)
            cell.Value = value;
        if (!SnapshotMatches(snapshot))
            PushUndoSnapshot(snapshot);
    }

    private bool TryParseClipboardValue(DataGridViewCell cell, string text, out object value)
    {
        var columnName = cell.OwningColumn?.Name ?? "";
        if (columnName.StartsWith("Matrix_", StringComparison.Ordinal))
        {
            value = text.Trim().ToLowerInvariant() switch
            {
                "" => "",
                "schicht 1" or "s1" or "shift1" => "Shift1",
                "schicht 2" or "s2" or "shift2" => "Shift2",
                "urlaub" or "vacation" => "Vacation",
                "krank" or "sick" => "Sick",
                _ => ""
            };
            return value.ToString() != "" || string.IsNullOrWhiteSpace(text);
        }

        if (columnName.EndsWith("Employee", StringComparison.Ordinal))
        {
            var employee = _employees.FirstOrDefault(e =>
                e.Id.Equals(text.Trim(), StringComparison.OrdinalIgnoreCase) ||
                e.Name.Equals(text.Trim(), StringComparison.OrdinalIgnoreCase) ||
                $"{e.Name} ({e.Id})".Equals(text.Trim(), StringComparison.OrdinalIgnoreCase));
            if (string.IsNullOrWhiteSpace(text))
            {
                value = "";
                return true;
            }
            if (employee != null)
            {
                value = employee.Id;
                return true;
            }
        }
        else if (columnName.EndsWith("Kind", StringComparison.Ordinal))
        {
            var normalized = text.Trim();
            if (int.TryParse(normalized, out var number) &&
                Enum.IsDefined(typeof(AssignmentKind), number))
            {
                value = number;
                return true;
            }

            var kind = normalized.ToLowerInvariant() switch
            {
                "arbeitszeit" or "arbeit" or "work" => AssignmentKind.Work,
                "urlaub" or "vacation" => AssignmentKind.Vacation,
                "krank" or "sick" => AssignmentKind.Sick,
                _ => (AssignmentKind?)null
            };
            if (kind.HasValue)
            {
                value = (int)kind.Value;
                return true;
            }
        }

        value = "";
        return false;
    }

    private void SaveMonth()
    {
        if (_database == null)
            return;

        _grid.EndEdit();
        _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        if (_isMatrixView)
            CaptureMatrixView();
        else
            CaptureLegacyView();

        if (_isMatrixView)
        {
            SaveMatrixShiftSlots();
        }
        else
        {
            foreach (DataGridViewRow row in _grid.Rows)
            {
                if (row.Tag is not DateOnly date)
                    continue;
                SaveGridRow(row, date, ShiftType.Shift1, "Shift1Employee", "Shift1Kind");
                SaveGridRow(row, date, ShiftType.Shift2, "Shift2Employee", "Shift2Kind");
            }
        }

        var from = _month;
        var to = new DateOnly(_month.Year, _month.Month, DateTime.DaysInMonth(_month.Year, _month.Month));
        _database.ReplaceEmployeeDayAssignments(
            from,
            to,
            _employeeAssignments.Values.Concat(_anonymizedEmployeeAssignments));
        LoadMonth();
        MessageBox.Show("Der Monat wurde gespeichert.", "Dienstplan",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void SaveMatrixShiftSlots()
    {
        foreach (var key in _shiftAssignments.Keys.ToArray())
        {
            var stored = _shiftAssignments[key];
            var employeeAssignment = _employeeAssignments.Values
                .Where(assignment => assignment.Date == key.Date && assignment.Shift == key.Shift)
                .OrderBy(GetEmployeeOrder)
                .FirstOrDefault();
            var updated = new ShiftAssignment
            {
                Date = stored.Date,
                Shift = stored.Shift,
                EmployeeId = employeeAssignment?.EmployeeId,
                Kind = employeeAssignment?.Kind ?? AssignmentKind.Work,
                ManualStart = stored.ManualStart,
                ManualEnd = stored.ManualEnd,
                StartIsManual = stored.StartIsManual,
                EndIsManual = stored.EndIsManual
            };
            _database!.SaveShift(updated);
            _shiftAssignments[key] = updated;
        }
    }

    private int GetEmployeeOrder(EmployeeDayAssignment assignment)
    {
        var index = _employees.FindIndex(employee => employee.Id == assignment.EmployeeId);
        return index < 0 ? int.MaxValue : index;
    }

    private void SaveGridRow(
        DataGridViewRow row,
        DateOnly date,
        ShiftType shift,
        string employeeColumn,
        string kindColumn)
    {
        var employeeId = row.Cells[employeeColumn].Value?.ToString();
        if (string.IsNullOrWhiteSpace(employeeId))
            employeeId = null;

        var kindValue = int.TryParse(row.Cells[kindColumn].Value?.ToString(), out var parsedKind)
            ? parsedKind
            : 0;
        var stored = _shiftAssignments[(date, shift)];
        var updated = new ShiftAssignment
        {
            Date = date,
            Shift = shift,
            EmployeeId = employeeId,
            Kind = (AssignmentKind)kindValue,
            ManualStart = stored.ManualStart,
            ManualEnd = stored.ManualEnd,
            StartIsManual = stored.StartIsManual,
            EndIsManual = stored.EndIsManual
        };
        _database!.SaveShift(updated);
        _shiftAssignments[(date, shift)] = updated;
    }

    private void OpenEmployees()
    {
        if (_database == null)
            return;

        using var dialog = new EmployeeDialog(_database);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            LoadEmployees();
            LoadMonth();
        }
    }

    private void ExportExcel()
    {
        if (_database is null)
            return;

        using var dialog = new ExcelExportDialog();
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            dialog.ApplySelection();
        }
        catch (InvalidOperationException exception)
        {
            MessageBox.Show(this, exception.Message, "Excel-Export",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var abbreviations = new[]
        {
            "Jan", "Feb", "Mar", "Apr", "Mai", "Jun",
            "Jul", "Aug", "Sep", "Okt", "Nov", "Dez"
        };
        var endYear = dialog.From.Year == dialog.To.Year
            ? dialog.To.Year.ToString()
            : $"{dialog.From.Year}_{dialog.To.Year}";
        var suggestedName =
            $"Dienstplan_{abbreviations[dialog.From.Month - 1]}_" +
            $"{abbreviations[dialog.To.Month - 1]}_{endYear}.xlsx";

        using var saveDialog = new SaveFileDialog
        {
            Title = "Dienstplan als Excel exportieren",
            Filter = "Excel-Arbeitsmappe (*.xlsx)|*.xlsx",
            FileName = suggestedName,
            AddExtension = true,
            DefaultExt = "xlsx",
            OverwritePrompt = true
        };

        if (saveDialog.ShowDialog(this) != DialogResult.OK)
            return;

        var templatePath = Path.Combine(
            AppContext.BaseDirectory,
            "Dienstplan_Template_Makros_Repariert.xlsm");
        if (!File.Exists(templatePath))
        {
            var parent = Directory.GetParent(AppContext.BaseDirectory)?.Parent?.Parent?.Parent;
            if (parent is not null)
            {
                var candidate = Path.Combine(
                    parent.FullName,
                    "Dienstplan_Template_Makros_Repariert.xlsm");
                if (File.Exists(candidate))
                    templatePath = candidate;
            }
        }

        try
        {
            var result = new ExcelExporter(_database).Export(
                dialog.From,
                dialog.To,
                saveDialog.FileName,
                templatePath);

            MessageBox.Show(this,
                $"Excel-Export erstellt:\n{result.OutputPath}",
                "Excel-Export",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        catch (Exception exception)
        {
            MessageBox.Show(this,
                $"Der Excel-Export konnte nicht erstellt werden:\n{exception.Message}",
                "Excel-Export",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    private void ImportFromExcel()
    {
        if (_database == null)
            return;

        var importer = new ExcelInitialImporter(_database);
        if (importer.HasAlreadyImported())
        {
            MessageBox.Show(
                "Die Excel-Erstübernahme wurde bereits durchgeführt.",
                "Dienstplan",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        using var dialog = new OpenFileDialog
        {
            Title = "Bestehende Dienstplan-Arbeitsmappe wählen",
            Filter = "Excel-Arbeitsmappen (*.xlsx;*.xlsm)|*.xlsx;*.xlsm",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        var confirmation = MessageBox.Show(
            "Mitarbeitende, Ferien, Schulkinowochen und Einstellungen werden aus der Arbeitsmappe übernommen.\n" +
            "Bereits eingetragene Schichten werden nicht importiert.\n\nFortfahren?",
            "Excel-Erstübernahme",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);
        if (confirmation != DialogResult.Yes)
            return;

        try
        {
            var result = importer.Import(dialog.FileName);
            LoadEmployees();
            LoadMonth();
            MessageBox.Show(
                $"{result.EmployeeCount} Mitarbeitende, {result.HolidayCount} Ferieneinträge " +
                $"und {result.SchoolCinemaCount} Schulkinowochen wurden übernommen.",
                "Excel-Erstübernahme",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                "Die Erstübernahme konnte nicht abgeschlossen werden:\n\n" + ex.Message,
                "Excel-Erstübernahme",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    private void AddSpecialEvent()
    {
        if (_database == null)
            return;

        using var dialog = new SpecialEventDialog(
            new DateOnly(_month.Year, _month.Month, 1));
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Result == null)
            return;

        _database.SaveSpecialEvent(dialog.Result);
        _database.SaveChangeLog(
            $"Event/{dialog.Result.SourceKey}",
            "",
            dialog.Result.Kind,
            "manuell",
            "Nutzer");
        LoadMonth();
        MessageBox.Show(
            "Die Sonderveranstaltung wurde hinzugefügt.",
            "Sonderveranstaltungen",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    private void RemoveSpecialEvent()
    {
        if (_database == null)
            return;

        var manualEvents = _database.LoadSpecialEvents()
            .Where(eventItem =>
                eventItem.SourceKey.StartsWith("manual-", StringComparison.OrdinalIgnoreCase))
            .OrderBy(eventItem => eventItem.Date)
            .ThenBy(eventItem => eventItem.StartTime)
            .ToList();

        if (manualEvents.Count == 0)
        {
            MessageBox.Show(
                "Es sind keine manuell hinzugefügten Sonderveranstaltungen vorhanden.",
                "Sonderveranstaltungen",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        using var dialog = new Form
        {
            Text = "Sonderveranstaltung entfernen",
            StartPosition = FormStartPosition.CenterParent,
            Size = new Size(620, 420),
            MinimumSize = new Size(620, 420),
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false
        };

        var list = new ListBox
        {
            Dock = DockStyle.Fill,
            IntegralHeight = false
        };
        foreach (var eventItem in manualEvents)
        {
            var time = eventItem.StartTime.HasValue
                ? eventItem.StartTime.Value.ToString(@"hh\:mm")
                : "ohne Uhrzeit";
            list.Items.Add($"{eventItem.Date:dd.MM.yyyy} {time} | {eventItem.Kind} | {eventItem.Cinema}");
        }
        if (list.Items.Count > 0)
            list.SelectedIndex = 0;

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 48,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(8)
        };
        var remove = new Button { Text = "Entfernen", DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Abbrechen", DialogResult = DialogResult.Cancel };
        buttons.Controls.Add(remove);
        buttons.Controls.Add(cancel);

        dialog.Controls.Add(list);
        dialog.Controls.Add(buttons);
        dialog.AcceptButton = remove;
        dialog.CancelButton = cancel;

        if (dialog.ShowDialog(this) != DialogResult.OK || list.SelectedIndex < 0)
            return;

        var selected = manualEvents[list.SelectedIndex];
        var confirmation = MessageBox.Show(
            $"Die Sonderveranstaltung „{selected.Kind}“ am {selected.Date:dd.MM.yyyy} entfernen?",
            "Sonderveranstaltung entfernen",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);
        if (confirmation != DialogResult.Yes)
            return;

        _database.DeleteSpecialEvent(selected.SourceKey, selected.PresentationIndex);
        _database.SaveChangeLog(
            $"Event/{selected.SourceKey}",
            selected.Kind,
            "",
            "manuell",
            "Nutzer");
        LoadMonth();
        MessageBox.Show(
            "Die Sonderveranstaltung wurde entfernt.",
            "Sonderveranstaltungen",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    private void TryRefreshSpecialEventsOnStartup()
    {
        if (_database == null)
            return;

        var importer = new SpecialEventImporter(_database);
        var sourcePath = importer.GetSourcePath();
        if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
            return;

        var choice = MessageBox.Show(
            "Bitte schließen Sie die Veranstaltungs-Excel-Datei.\n\n" +
            "Wollen Sie den Sonderveranstaltungsimport jetzt aktualisieren?",
            "Sonderveranstaltungen",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);
        if (choice == DialogResult.Yes)
            ImportSpecialEvents(sourcePath, false);
    }

    private void ImportSpecialEvents() => ImportSpecialEvents(null, true);

    private void ImportSpecialEvents(string? knownPath, bool showDialog)
    {
        if (_database == null)
            return;

        var importer = new SpecialEventImporter(_database);
        string? sourcePath = knownPath;

        if (showDialog)
        {
            var closeChoice = MessageBox.Show(
                "Bitte schließen Sie die Veranstaltungs-Excel-Datei.\n\n" +
                "Möchten Sie den Import trotzdem fortsetzen?",
                "Sonderveranstaltungen",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (closeChoice != DialogResult.Yes)
                return;
        }

        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            sourcePath = importer.GetSourcePath();
            if (!string.IsNullOrWhiteSpace(sourcePath) && File.Exists(sourcePath))
            {
                var useSaved = MessageBox.Show(
                    $"Gespeicherte Quelldatei verwenden?\n\n{sourcePath}",
                    "Sonderveranstaltungen",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (useSaved != DialogResult.Yes)
                    sourcePath = null;
            }
        }

        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            using var dialog = new OpenFileDialog
            {
                Title = "Veranstaltungs-Arbeitsmappe wählen",
                Filter = "Excel-Arbeitsmappen (*.xlsx;*.xlsm)|*.xlsx;*.xlsm",
                CheckFileExists = true
            };
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return;
            sourcePath = dialog.FileName;
        }

        try
        {
            var result = importer.Import(sourcePath);
            ResolveMissingEventTimes(result);
            ResolveImportFieldConflicts(result);
            LoadMonth();

            var message =
                $"{result.ImportedCount} Veranstaltungseinträge wurden importiert.";
            if (result.ConflictCount > 0)
                message += $"\n{result.ConflictCount} manuelle Uhrzeitkorrekturen wurden trotz geänderter Quelle beibehalten.";

            MessageBox.Show(message, "Sonderveranstaltungen",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                "Der Sonderveranstaltungsimport konnte nicht abgeschlossen werden:\n\n" + ex.Message,
                "Sonderveranstaltungen",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    private void ResolveImportFieldConflicts(SpecialEventImportResult result)
    {
        if (result.FieldConflicts.Count == 0)
            return;

        DialogResult bulkChoice = DialogResult.None;
        foreach (var conflict in result.FieldConflicts)
        {
            DialogResult choice = bulkChoice;
            if (choice == DialogResult.None)
            {
                using var dialog = new Form
                {
                    Text = "Importkonflikt",
                    StartPosition = FormStartPosition.CenterParent,
                    ClientSize = new Size(650, 260),
                    FormBorderStyle = FormBorderStyle.FixedDialog,
                    MaximizeBox = false,
                    MinimizeBox = false
                };
                var info = new Label
                {
                    Left = 20,
                    Top = 20,
                    Width = 610,
                    Height = 140,
                    Text =
                        $"Feld: {conflict.FieldName}\n" +
                        $"Ursprünglicher Importwert: {conflict.OriginalImportValue}\n" +
                        $"Aktueller manueller Wert: {conflict.ManualValue}\n" +
                        $"Neuer Quellwert: {conflict.NewSourceValue}"
                };
                var takeNew = new Button { Text = "Neuen Wert übernehmen", DialogResult = DialogResult.Yes, Left = 20, Top = 180, Width = 160 };
                var keepManual = new Button { Text = "Manuelle Korrektur behalten", DialogResult = DialogResult.No, Left = 190, Top = 180, Width = 180 };
                var takeAll = new Button { Text = "Alle neuen Werte übernehmen", DialogResult = DialogResult.Ignore, Left = 380, Top = 180, Width = 120 };
                var keepAll = new Button { Text = "Alle manuell behalten", DialogResult = DialogResult.Retry, Left = 510, Top = 180, Width = 120 };
                dialog.Controls.AddRange(new Control[] { info, takeNew, keepManual, takeAll, keepAll });
                choice = dialog.ShowDialog(this);
                if (choice == DialogResult.Cancel)
                    return;
                if (choice is DialogResult.Ignore or DialogResult.Retry)
                    bulkChoice = choice;
            }

            var eventItem = _database!.LoadSpecialEvents()
                .FirstOrDefault(e =>
                    e.SourceKey == conflict.SourceKey &&
                    e.PresentationIndex == conflict.PresentationIndex);
            if (eventItem == null)
                continue;

            var takeSource = choice is DialogResult.Yes or DialogResult.Ignore;
            if (takeSource)
            {
                SetSpecialEventField(eventItem, conflict.FieldName, conflict.NewSourceValue);
                RemoveManualField(eventItem, conflict.FieldName);
                if (conflict.FieldName == "StartTime")
                    eventItem.StartTimeIsManual = false;
                _database.SaveSpecialEvent(eventItem);
                _database.SaveChangeLog(
                    $"Event/{conflict.SourceKey}/{conflict.FieldName}",
                    conflict.ManualValue,
                    conflict.NewSourceValue,
                    "manuell",
                    "Excel-Import");
            }
            else
            {
                _database.SaveChangeLog(
                    $"Event/{conflict.SourceKey}/{conflict.FieldName}",
                    conflict.OriginalImportValue,
                    conflict.ManualValue,
                    "manuell",
                    "Nutzer");
            }
        }
    }

    private static void SetSpecialEventField(SpecialEvent eventItem, string field, string value)
    {
        switch (field)
        {
            case "StartTime":
                eventItem.StartTime = TimeSpan.TryParse(value, out var time) ? time : null;
                eventItem.ImportedStartTime = eventItem.StartTime;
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

    private static void RemoveManualField(SpecialEvent eventItem, string field)
    {
        try
        {
            var fields = System.Text.Json.JsonSerializer.Deserialize<HashSet<string>>(eventItem.ManualFieldsJson)
                ?? new HashSet<string>();
            fields.Remove(field);
            eventItem.ManualFieldsJson = System.Text.Json.JsonSerializer.Serialize(fields);
        }
        catch
        {
            eventItem.ManualFieldsJson = "[]";
        }
    }

    private void ResolveMissingEventTimes(SpecialEventImportResult result)
    {
        var missing = _database!
            .LoadSpecialEvents()
            .Where(e => e.StartTime == null)
            .ToList();
        foreach (var eventItem in missing)
        {
            var input = ShowInputDialog(
                $"Für {eventItem.Date:dd.MM.yyyy} fehlt eine Uhrzeit.\n\nUhrzeit eingeben (HH:mm):",
                "Uhrzeit korrigieren");
            if (TimeSpan.TryParseExact(input, @"hh\:mm", null, out var time))
            {
                eventItem.StartTime = time;
                eventItem.ImportedStartTime = time;
                eventItem.StartTimeIsManual = true;
                eventItem.ManualFieldsJson =
                    "[\"StartTime\"]";
                _database.SaveSpecialEvent(eventItem);
                _database.SaveChangeLog(
                    $"Event/{eventItem.SourceKey}/StartTime",
                    "",
                    time.ToString(@"hh\:mm"),
                    "manuell",
                    "Nutzer");
            }
        }
    }

    private static string? ShowInputDialog(string prompt, string title)
    {
        using var dialog = new Form
        {
            Text = title,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterScreen,
            Width = 420,
            Height = 180,
            MinimizeBox = false,
            MaximizeBox = false
        };
        var label = new Label { Left = 12, Top = 12, Width = 380, Height = 45, Text = prompt };
        var textBox = new TextBox { Left = 12, Top = 62, Width = 380 };
        var ok = new Button { Text = "OK", Left = 230, Top = 100, Width = 75, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Abbrechen", Left = 317, Top = 100, Width = 75, DialogResult = DialogResult.Cancel };
        dialog.Controls.AddRange(new Control[] { label, textBox, ok, cancel });
        dialog.AcceptButton = ok;
        dialog.CancelButton = cancel;
        return dialog.ShowDialog() == DialogResult.OK ? textBox.Text : null;
    }

    private void ChooseDatabaseFolder()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Ordner fuer die lokale Dienstplan-Datenbank waehlen",
            UseDescriptionForTitle = true,
            SelectedPath = Path.GetDirectoryName(_databasePath) ?? ""
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        var target = Path.Combine(dialog.SelectedPath, "dienstplan.sqlite");
        if (string.Equals(
                Path.GetFullPath(target),
                Path.GetFullPath(_databasePath),
                StringComparison.OrdinalIgnoreCase))
            return;

        if (!Directory.Exists(dialog.SelectedPath))
            return;

        var newDatabase = new AppDatabase(target);
        _database?.Dispose();
        _database = newDatabase;
        _databasePath = target;
        _isMatrixView = _database.GetMetadata("schedule_view") == "matrix";
        LoadEmployees();
        SeedDefaultEmployees();
        LoadMonth();
        MessageBox.Show("Der neue Datenordner wird ab jetzt verwendet.", "Dienstplan",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _database?.Dispose();
        _todayFont.Dispose();
        base.OnFormClosing(e);
    }

    private sealed record EmployeeChoice(string Id, string Display);
    private sealed record MatrixChoice(string Value, string Name);
    private sealed record ComboItem(int Value, string Name);
    private sealed record UndoSnapshot(
        DateOnly Month,
        bool IsMatrixView,
        Dictionary<(DateOnly Date, string EmployeeId), EmployeeDayAssignment> EmployeeAssignments,
        IReadOnlyList<EmployeeDayAssignment> AnonymizedEmployeeAssignments,
        Dictionary<(DateOnly Date, ShiftType Shift), ShiftAssignment> ShiftAssignments,
        Dictionary<(DateOnly Date, ShiftType Shift), string?> LegacyDisplayedEmployees,
        Dictionary<(int Row, int Column), string?> GridValues);
}
