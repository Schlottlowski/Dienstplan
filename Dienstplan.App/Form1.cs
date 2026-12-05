using Dienstplan.Core;

namespace Dienstplan.App;

public partial class Form1 : Form
{
    private readonly ToolStrip _toolbar = new();
    private readonly DataGridView _grid = new();
    private readonly Label _monthLabel = new();
    private readonly ToolStripButton _previousButton = new("< Voriger Monat");
    private readonly ToolStripButton _nextButton = new("Nächster Monat >");
    private readonly ToolStripButton _employeesButton = new("Mitarbeitende");
    private readonly ToolStripButton _dataFolderButton = new("Datenordner");
    private readonly ToolStripButton _excelImportButton = new("Excel-Erstübernahme");
    private readonly ToolStripButton _saveButton = new("Speichern");
    private readonly List<Employee> _employees = new();
    private AppDatabase? _database;
    private string _databasePath = "";
    private DateOnly _month;

    public Form1()
    {
        InitializeComponent();
        Text = "Dienstplan";
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Maximized;
        _month = new DateOnly(DateTime.Today.Year, DateTime.Today.Month, 1);

        BuildLayout();
        OpenDatabase();
        LoadEmployees();
        SeedDefaultEmployees();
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
        _toolbar.Items.Add(new ToolStripSeparator());
        _toolbar.Items.Add(_saveButton);

        _previousButton.Click += (_, _) => MoveMonth(-1);
        _nextButton.Click += (_, _) => MoveMonth(1);
        _employeesButton.Click += (_, _) => OpenEmployees();
        _dataFolderButton.Click += (_, _) => ChooseDatabaseFolder();
        _excelImportButton.Click += (_, _) => ImportFromExcel();
        _saveButton.Click += (_, _) => SaveMonth();

        _monthLabel.Font = new Font(Font.FontFamily, 14f, FontStyle.Bold);
        _monthLabel.Dock = DockStyle.Top;
        _monthLabel.Height = 36;
        _monthLabel.TextAlign = ContentAlignment.MiddleCenter;

        _grid.Dock = DockStyle.Fill;
        _grid.AllowUserToAddRows = false;
        _grid.AllowUserToDeleteRows = false;
        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.MultiSelect = false;
        _grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
        _grid.DataError += (_, _) => { };
        _grid.CellValueChanged += Grid_CellValueChanged;

        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Date",
            HeaderText = "Datum",
            ReadOnly = true,
            FillWeight = 18
        });
        _grid.Columns.Add(CreateEmployeeColumn("Shift1Employee", "Schicht 1 - Person"));
        _grid.Columns.Add(CreateKindColumn("Shift1Kind", "Schicht 1 - Kennzeichen"));
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Shift1Time",
            HeaderText = "Schicht 1 - Zeit",
            ReadOnly = true,
            FillWeight = 18
        });
        _grid.Columns.Add(CreateEmployeeColumn("Shift2Employee", "Schicht 2 - Person"));
        _grid.Columns.Add(CreateKindColumn("Shift2Kind", "Schicht 2 - Kennzeichen"));
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Shift2Time",
            HeaderText = "Schicht 2 - Zeit",
            ReadOnly = true,
            FillWeight = 18
        });

        Controls.Add(_grid);
        Controls.Add(_monthLabel);
        Controls.Add(_toolbar);
        MainMenuStrip = null;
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
        var choices = new List<EmployeeChoice> { new("", "") };
        choices.AddRange(_employees.Select(e => new EmployeeChoice(e.Id, $"{e.Name} ({e.Id})")));

        foreach (DataGridViewColumn column in _grid.Columns)
        {
            if (column is DataGridViewComboBoxColumn combo && column.Name.EndsWith("Employee"))
                combo.DataSource = choices;
        }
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
        _grid.Rows.Clear();

        var settings = _database.LoadSettings();
        var engine = new ShiftPlanEngine(settings);
        var from = _month;
        var to = new DateOnly(_month.Year, _month.Month, DateTime.DaysInMonth(_month.Year, _month.Month));
        var assignments = _database.LoadShifts(from, to).ToDictionary(a => (a.Date, a.Shift));

        for (var day = 1; day <= to.Day; day++)
        {
            var date = new DateOnly(_month.Year, _month.Month, day);
            assignments.TryGetValue((date, ShiftType.Shift1), out var shift1);
            assignments.TryGetValue((date, ShiftType.Shift2), out var shift2);
            shift1 ??= new ShiftAssignment { Date = date, Shift = ShiftType.Shift1 };
            shift2 ??= new ShiftAssignment { Date = date, Shift = ShiftType.Shift2 };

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
        }
    }

    private static string FormatTime(ResolvedShift shift)
        => $"{shift.Start:h\\:mm}-{(shift.EndsNextDay ? "+" : "")}{shift.End:h\\:mm}";

    private void Grid_CellValueChanged(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex < 0)
            return;

        if (_grid.Rows[e.RowIndex].Tag is not DateOnly date)
            return;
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

    private void SaveMonth()
    {
        if (_database == null)
            return;

        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.Tag is not DateOnly date)
                continue;
            SaveGridRow(row, date, ShiftType.Shift1, "Shift1Employee", "Shift1Kind");
            SaveGridRow(row, date, ShiftType.Shift2, "Shift2Employee", "Shift2Kind");
        }

        LoadMonth();
        MessageBox.Show("Der Monat wurde gespeichert.", "Dienstplan",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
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
        _database!.SaveShift(new ShiftAssignment
        {
            Date = date,
            Shift = shift,
            EmployeeId = employeeId,
            Kind = (AssignmentKind)kindValue
        });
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
        LoadEmployees();
        SeedDefaultEmployees();
        LoadMonth();
        MessageBox.Show("Der neue Datenordner wird ab jetzt verwendet.", "Dienstplan",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _database?.Dispose();
        base.OnFormClosing(e);
    }

    private sealed record EmployeeChoice(string Id, string Display);
    private sealed record ComboItem(int Value, string Name);
}
