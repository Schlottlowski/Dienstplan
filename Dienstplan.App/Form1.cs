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
    private readonly ToolStripButton _employeesButton = new("Mitarbeitende");
    private readonly ToolStripButton _dataFolderButton = new("Datenordner");
    private readonly ToolStripButton _excelImportButton = new("Excel-Erstübernahme");
    private readonly ToolStripButton _eventImportButton = new("Sonderveranstaltungen aktualisieren");
    private readonly ToolStripButton _viewButton = new();
    private readonly ToolStripButton _saveButton = new("Speichern");
    private readonly ToolStripButton _copyButton = new("Kopieren");
    private readonly ToolStripButton _pasteButton = new("Einfügen");
    private readonly List<Employee> _employees = new();
    private readonly Dictionary<(DateOnly Date, string EmployeeId), EmployeeDayAssignment> _employeeAssignments = new();
    private readonly Dictionary<(DateOnly Date, ShiftType Shift), ShiftAssignment> _shiftAssignments = new();
    private readonly Dictionary<(DateOnly Date, ShiftType Shift), string?> _legacyDisplayedEmployees = new();
    private AppDatabase? _database;
    private string _databasePath = "";
    private DateOnly _month;
    private bool _isMatrixView = true;
    private bool _loadingGrid;

    public Form1()
    {
        InitializeComponent();
        Text = "Dienstplan";
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Maximized;
        _month = new DateOnly(DateTime.Today.Year, DateTime.Today.Month, 1);

        OpenDatabase();
        _isMatrixView = _database?.GetMetadata("schedule_view") != "legacy";
        LoadEmployees();
        SeedDefaultEmployees();
        BuildLayout();
        TryRefreshSpecialEventsOnStartup();
        LoadMonth();
    }

    private void BuildLayout()
    {
        _toolbar.GripStyle = ToolStripGripStyle.Hidden;
        _toolbar.Items.Add(_previousButton);
        _toolbar.Items.Add(_nextButton);
        _toolbar.Items.Add(new ToolStripSeparator());
        _toolbar.Items.Add(_employeesButton);
        _toolbar.Items.Add(_dataFolderButton);
        _toolbar.Items.Add(_excelImportButton);
        _toolbar.Items.Add(_eventImportButton);
        _toolbar.Items.Add(new ToolStripSeparator());
        _toolbar.Items.Add(_viewButton);
        _toolbar.Items.Add(new ToolStripSeparator());
        _toolbar.Items.Add(_copyButton);
        _toolbar.Items.Add(_pasteButton);
        _toolbar.Items.Add(new ToolStripSeparator());
        _toolbar.Items.Add(_saveButton);

        _copyButton.ToolTipText = "Markierte Zellen kopieren (Strg+C)";
        _pasteButton.ToolTipText = "Ab der markierten Zelle einfügen (Strg+V)";
        _previousButton.Click += (_, _) => MoveMonth(-1);
        _nextButton.Click += (_, _) => MoveMonth(1);
        _employeesButton.Click += (_, _) => OpenEmployees();
        _dataFolderButton.Click += (_, _) => ChooseDatabaseFolder();
        _excelImportButton.Click += (_, _) => ImportFromExcel();
        _eventImportButton.Click += (_, _) => ImportSpecialEvents();
        _viewButton.Click += (_, _) => ToggleView();
        _saveButton.Click += (_, _) => SaveMonth();
        _copyButton.Click += (_, _) => CopySelectedCells();
        _pasteButton.Click += (_, _) => PasteCells();

        _monthLabel.Font = new Font(Font.FontFamily, 14f, FontStyle.Bold);
        _monthLabel.Dock = DockStyle.Top;
        _monthLabel.Height = 36;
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
        _grid.CellValueChanged += Grid_CellValueChanged;
        _grid.CellFormatting += Grid_CellFormatting;

        ConfigureGridColumns();
        Controls.Add(_grid);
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

    private void MoveMonth(int offset)
    {
        _month = _month.AddMonths(offset);
        LoadMonth();
    }

    private void LoadMonth()
    {
        if (_database == null)
            return;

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
        foreach (var assignment in _database.LoadEmployeeDayAssignments(from, to))
            _employeeAssignments[(assignment.Date, assignment.EmployeeId)] = assignment;

        RenderMonth();
    }

    private void RenderMonth()
    {
        _loadingGrid = true;
        _grid.Rows.Clear();
        if (_isMatrixView)
            RenderMatrixView();
        else
            RenderLegacyView();
        _loadingGrid = false;
    }

    private void RenderMatrixView()
    {
        var to = new DateOnly(_month.Year, _month.Month, DateTime.DaysInMonth(_month.Year, _month.Month));
        for (var day = 1; day <= to.Day; day++)
        {
            var date = new DateOnly(_month.Year, _month.Month, day);
            var values = new List<object> { date.ToString("dd.MM.yyyy (ddd)") };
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

            var rowIndex = _grid.Rows.Add(values.ToArray());
            _grid.Rows[rowIndex].Tag = date;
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
            var rowIndex = _grid.Rows.Add(
                date.ToString("dd.MM.yyyy (ddd)"),
                shift1.EmployeeId ?? "",
                (int)shift1.Kind,
                FormatTime(resolved1),
                shift2.EmployeeId ?? "",
                (int)shift2.Kind,
                FormatTime(resolved2));
            _grid.Rows[rowIndex].Tag = date;
            StyleDateRow(_grid.Rows[rowIndex], date);
        }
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
            row.DefaultCellStyle.BackColor = Color.FromArgb(245, 245, 245);
        if (date == DateOnly.FromDateTime(DateTime.Today))
        {
            row.DefaultCellStyle.BackColor = Color.FromArgb(225, 240, 255);
            row.DefaultCellStyle.Font = _todayFont;
        }
    }

    private static string FormatTime(ResolvedShift shift)
        => $"{shift.Start:h\\:mm}-{(shift.EndsNextDay ? "+" : "")}{shift.End:h\\:mm}";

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

        if (date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            return;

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
    }

    private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (!_isMatrixView || e.RowIndex < 0 || e.ColumnIndex == 0)
            return;

        e.CellStyle.BackColor = e.Value?.ToString() switch
        {
            "Shift1" or "Shift2" => Color.FromArgb(226, 242, 226),
            "Vacation" => Color.FromArgb(222, 235, 247),
            "Sick" => Color.FromArgb(252, 228, 214),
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
        if (_legacyDisplayedEmployees.TryGetValue(key, out var previousId) && previousId != null)
            _employeeAssignments.Remove((date, previousId));

        var employeeId = row.Cells[employeeColumn].Value?.ToString();
        if (!string.IsNullOrWhiteSpace(employeeId))
        {
            var kind = int.TryParse(row.Cells[kindColumn].Value?.ToString(), out var value)
                ? (AssignmentKind)value
                : AssignmentKind.Work;
            _employeeAssignments[(date, employeeId)] = new EmployeeDayAssignment(
                date,
                employeeId,
                shift,
                kind);
            _legacyDisplayedEmployees[key] = employeeId;
        }
        else
        {
            _legacyDisplayedEmployees[key] = null;
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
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

        foreach (var (cell, value) in changes)
            cell.Value = value;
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
        _database.ReplaceEmployeeDayAssignments(from, to, _employeeAssignments.Values);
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
                "Fortfahren oder trotzdem fortfahren?",
                "Sonderveranstaltungen",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (closeChoice == DialogResult.Yes)
            {
                // Continue after the user was reminded to close Excel.
            }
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
                _database.SaveSpecialEvent(eventItem);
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
        _isMatrixView = _database.GetMetadata("schedule_view") != "legacy";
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
}
