using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Data;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Dienstplan.Core;
using Microsoft.Win32;

namespace Dienstplan.App;

public partial class MainWindow : Window
{
    private readonly AppDatabase _database;
    private readonly ObservableCollection<ScheduleRow> _scheduleRows = new();
    private readonly ObservableCollection<WarningRow> _warningRows = new();
    private readonly Dictionary<(DateOnly Date, string EmployeeId), EmployeeDayAssignment> _employeeAssignments = new();
    private readonly Dictionary<(DateOnly Date, ShiftType Shift), ShiftAssignment> _shiftAssignments = new();
    private readonly Dictionary<DateOnly, SpecialEvent[]> _eventsByDate = new();
    private readonly List<Employee> _employees = new();
    private DateOnly _month;
    private bool _isMatrixView;

    public MainWindow()
    {
        InitializeComponent();

        var appFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Dienstplan");
        Directory.CreateDirectory(appFolder);
        var databasePath = Path.Combine(appFolder, "dienstplan.sqlite");
        _database = new AppDatabase(databasePath);
        _database.SeedSpecialEventExamples();
        _month = new DateOnly(DateTime.Today.Year, DateTime.Today.Month, 1);
        _isMatrixView = _database.GetMetadata("schedule_view") == "matrix";

        Closed += (_, _) => _database.Dispose();
        LoadEmployees();
        SeedDefaultEmployees();
        LoadMonth();
    }

    private void OpenWarnings_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            // Create a simple popup to show warnings
            var warningWindow = new Window
            {
                Title = "Warnungen",
                Width = 500,
                Height = 400,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ResizeMode = ResizeMode.CanResizeWithGrip
            };

            var listBox = new ListBox
            {
                ItemsSource = _warningRows,
                BorderThickness = new Thickness(0),
                Background = (Brush)FindResource("SurfaceBrush"),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };

            // Create a simple text-based template for warnings
            var dataTemplate = new DataTemplate(typeof(object));
            var factory = new FrameworkElementFactory(typeof(Border));
            factory.SetValue(Border.StyleProperty, FindResource("Card"));
            factory.SetValue(MarginProperty, new Thickness(0, 4, 0, 4));
            factory.SetValue(PaddingProperty, new Thickness(12));

            var stackPanelFactory = new FrameworkElementFactory(typeof(StackPanel));

            var dateTextBlock = new FrameworkElementFactory(typeof(TextBlock));
            dateTextBlock.SetBinding(TextBlock.TextProperty, new Binding("DateText"));
            dateTextBlock.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);

            var messageTextBlock = new FrameworkElementFactory(typeof(TextBlock));
            messageTextBlock.SetBinding(TextBlock.TextProperty, new Binding("Message"));
            messageTextBlock.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
            messageTextBlock.SetValue(MarginProperty, new Thickness(0, 5, 0, 0));

            stackPanelFactory.AppendChild(dateTextBlock);
            stackPanelFactory.AppendChild(messageTextBlock);

            factory.AppendChild(stackPanelFactory);
            dataTemplate.VisualTree = factory;

            listBox.ItemTemplate = dataTemplate;

            var scrollViewer = new ScrollViewer
            {
                Content = listBox,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };

            warningWindow.Content = scrollViewer;
            warningWindow.Show();
        }
        catch (Exception ex)
        {
            // Log or handle the exception appropriately in a real application
            MessageBox.Show($"Fehler beim Anzeigen der Warnungen: {ex.Message}", "Warnungsfehler", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void LoadEmployees()
    {
        _employees.Clear();
        _employees.AddRange(_database.LoadEmployees().Where(employee => employee.Active));
    }

    private void SeedDefaultEmployees()
    {
        if (_database.LoadEmployees().Count != 0)
            return;

        _database.SaveEmployee(new Employee("MA001", "Nicolai", true, "Vollzeit", 1));
        _database.SaveEmployee(new Employee("MA002", "Lotterschmid", true, "Vollzeit", 2));
        LoadEmployees();
    }

    private void LoadMonth()
    {
        MonthTitle.Text = _month.ToString("MMMM yyyy");
        ViewButton.Content = _isMatrixView ? "Zur Schichtansicht" : "Zur Mitarbeitenden-Matrix";

        var from = _month;
        var to = new DateOnly(_month.Year, _month.Month, DateTime.DaysInMonth(_month.Year, _month.Month));
        _employeeAssignments.Clear();
        foreach (var assignment in _database.LoadEmployeeDayAssignments(from, to))
        {
            if (assignment.EmployeeId is not null)
                _employeeAssignments[(assignment.Date, assignment.EmployeeId)] = assignment;
        }

        _shiftAssignments.Clear();
        foreach (var assignment in _database.LoadShifts(from, to))
            _shiftAssignments[(assignment.Date, assignment.Shift)] = assignment;

        _eventsByDate.Clear();
        foreach (var group in _database.LoadSpecialEvents(from, to).GroupBy(item => item.Date))
            _eventsByDate[group.Key] = group.ToArray();

        if (_isMatrixView)
            BuildMatrixView();
        else
            BuildShiftView();

        RefreshWarnings();
        StatusText.Text = $"Stand: {_month:MMMM yyyy}  |  {_employees.Count} aktive Mitarbeitende";
    }

    private void BuildShiftView()
    {
        _scheduleRows.Clear();
        ScheduleGrid.ItemsSource = _scheduleRows;
        ScheduleGrid.Columns.Clear();

        ScheduleGrid.Columns.Add(new DataGridTextColumn
        {
            Header = "Datum",
            Binding = new System.Windows.Data.Binding(nameof(ScheduleRow.DateText))
            {
                Mode = System.Windows.Data.BindingMode.OneWay
            },
            IsReadOnly = true,
            Width = new DataGridLength(170)
        });

        var employees = new ObservableCollection<EmployeeChoice>
        {
            new("", "")
        };
        foreach (var employee in _employees)
            employees.Add(new EmployeeChoice(employee.Id, employee.Name));
        var kinds = new ObservableCollection<KindChoice>
        {
            new(AssignmentKind.Work, "Arbeitszeit"),
            new(AssignmentKind.Vacation, "Urlaub"),
            new(AssignmentKind.Sick, "Krank")
        };

        ScheduleGrid.Columns.Add(CreateEmployeeColumn("Shift1Employee", "Schicht 1 - Mitarbeitende", employees));
        ScheduleGrid.Columns.Add(CreateKindColumn("Shift1Kind", "Schicht 1 - Art", kinds));
        ScheduleGrid.Columns.Add(CreateTextColumn("Shift1Time", "Schicht 1 - Zeit"));
        ScheduleGrid.Columns.Add(CreateEmployeeColumn("Shift2Employee", "Schicht 2 - Mitarbeitende", employees));
        ScheduleGrid.Columns.Add(CreateKindColumn("Shift2Kind", "Schicht 2 - Art", kinds));
        ScheduleGrid.Columns.Add(CreateTextColumn("Shift2Time", "Schicht 2 - Zeit"));

        var settings = _database.LoadSettings();
        var periods = _database.LoadSchoolCinemaPeriods();
        var engine = new ShiftPlanEngine(settings, periods);
        var to = new DateOnly(_month.Year, _month.Month, DateTime.DaysInMonth(_month.Year, _month.Month));

        for (var date = _month; date <= to; date = date.AddDays(1))
        {
            var shift1 = GetShift(date, ShiftType.Shift1);
            var shift2 = GetShift(date, ShiftType.Shift2);
            var resolved1 = engine.Resolve(date, ShiftType.Shift1, shift1);
            var resolved2 = engine.Resolve(date, ShiftType.Shift2, shift2, shift1);
            var shift1Employee = GetEmployeeId(date, ShiftType.Shift1);
            var shift2Employee = GetEmployeeId(date, ShiftType.Shift2);
            var shift1Kind = GetKind(date, shift1Employee);
            var shift2Kind = GetKind(date, shift2Employee);

            _scheduleRows.Add(new ScheduleRow
            {
                Date = date,
                DateText = FormatDate(date),
                Shift1Employee = shift1Employee,
                Shift1Kind = shift1Kind,
                Shift1Time = FormatResolvedShift(resolved1),
                Shift1Hints = BuildHintText(date, ShiftType.Shift1),
                Shift2Employee = shift2Employee,
                Shift2Kind = shift2Kind,
                Shift2Time = FormatResolvedShift(resolved2),
                Shift2Hints = BuildHintText(date, ShiftType.Shift2)
            });
        }
    }

    private void BuildMatrixView()
    {
        var table = new DataTable();
        table.Columns.Add("__Date", typeof(string));
        table.Columns.Add("Datum");
        foreach (var employee in _employees)
            table.Columns.Add(employee.Id, typeof(string));

        var to = new DateOnly(_month.Year, _month.Month, DateTime.DaysInMonth(_month.Year, _month.Month));
        for (var date = _month; date <= to; date = date.AddDays(1))
        {
            var row = table.NewRow();
            row["__Date"] = date.ToString("yyyy-MM-dd");
            row["Datum"] = FormatDate(date);
            foreach (var employee in _employees)
            {
                if (_employeeAssignments.TryGetValue((date, employee.Id), out var assignment))
                    row[employee.Id] = assignment.Kind switch
                    {
                        AssignmentKind.Vacation => "Vacation",
                        AssignmentKind.Sick => "Sick",
                        _ => assignment.Shift == ShiftType.Shift2 ? "Shift2" : "Shift1"
                    };
                else
                    row[employee.Id] = "";
            }
            table.Rows.Add(row);
        }

        ScheduleGrid.Columns.Clear();
        ScheduleGrid.Columns.Add(new DataGridTextColumn
        {
            Header = "Datum",
            Binding = new System.Windows.Data.Binding("Datum"),
            IsReadOnly = true,
            Width = new DataGridLength(170)
        });
        foreach (var employee in _employees)
        {
            ScheduleGrid.Columns.Add(new DataGridComboBoxColumn
            {
                Header = employee.Name,
                ItemsSource = MatrixChoices,
                SelectedValuePath = nameof(MatrixChoice.Value),
                DisplayMemberPath = nameof(MatrixChoice.Name),
                SelectedValueBinding = new System.Windows.Data.Binding(employee.Id)
                {
                    UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged
                },
                Width = new DataGridLength(1, DataGridLengthUnitType.Star)
            });
        }
        ScheduleGrid.ItemsSource = table.DefaultView;
    }

    private static readonly MatrixChoice[] MatrixChoices =
    {
        new("", ""),
        new("Shift1", "Schicht 1"),
        new("Shift2", "Schicht 2"),
        new("Vacation", "Urlaub"),
        new("Sick", "Krank")
    };

    private static DataGridComboBoxColumn CreateEmployeeColumn(
        string propertyName,
        string header,
        ObservableCollection<EmployeeChoice> employees)
    {
        return new DataGridComboBoxColumn
        {
            Header = header,
            ItemsSource = employees,
            SelectedValuePath = nameof(EmployeeChoice.Id),
            DisplayMemberPath = nameof(EmployeeChoice.Name),
            SelectedValueBinding = new System.Windows.Data.Binding(propertyName)
            {
                UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged
            },
            Width = new DataGridLength(1, DataGridLengthUnitType.Star)
        };
    }

    private static DataGridComboBoxColumn CreateKindColumn(
        string propertyName,
        string header,
        ObservableCollection<KindChoice> kinds)
    {
        return new DataGridComboBoxColumn
        {
            Header = header,
            ItemsSource = kinds,
            SelectedValuePath = nameof(KindChoice.Kind),
            DisplayMemberPath = nameof(KindChoice.Name),
            SelectedValueBinding = new System.Windows.Data.Binding(propertyName)
            {
                UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged
            },
            Width = new DataGridLength(1, DataGridLengthUnitType.Star)
        };
    }

    private static DataGridTextColumn CreateTextColumn(string propertyName, string header)
    {
        return new DataGridTextColumn
        {
            Header = header,
            Binding = new System.Windows.Data.Binding(propertyName) { Mode = System.Windows.Data.BindingMode.OneWay },
            IsReadOnly = true,
            Width = new DataGridLength(120)
        };
    }

    private ShiftAssignment GetShift(DateOnly date, ShiftType shift)
    {
        if (_shiftAssignments.TryGetValue((date, shift), out var assignment))
            return assignment;
        return new ShiftAssignment { Date = date, Shift = shift };
    }

    private string GetEmployeeId(DateOnly date, ShiftType shift)
    {
        return _employeeAssignments.Values
            .Where(item => item.Date == date && item.Shift == shift)
            .OrderBy(item => GetEmployeeOrder(item.EmployeeId))
            .Select(item => item.EmployeeId)
            .FirstOrDefault() ?? "";
    }

    private int GetEmployeeOrder(string? employeeId)
    {
        if (employeeId is null)
            return int.MaxValue;
        return _employees.FirstOrDefault(employee => employee.Id == employeeId)?.Order ?? int.MaxValue;
    }

    private AssignmentKind GetKind(DateOnly date, string employeeId)
    {
        return string.IsNullOrWhiteSpace(employeeId)
            ? AssignmentKind.Work
            : _employeeAssignments.TryGetValue((date, employeeId), out var assignment)
                ? assignment.Kind
                : AssignmentKind.Work;
    }

    private string BuildHintText(DateOnly date, ShiftType shift)
    {
        var hints = new List<string>();
        if (_eventsByDate.TryGetValue(date, out var events))
        {
            foreach (var eventItem in events)
            {
                if (eventItem.StartTime is null)
                    hints.Add("Warnung: Uhrzeit fehlt");
                else
                    hints.Add($"{eventItem.Kind} · {eventItem.Cinema} · {eventItem.StartTime.Value:h\\:mm}");
            }
        }
        var stored = GetShift(date, shift);
        if (stored.StartIsManual || stored.EndIsManual)
            hints.Add("Manuelle Zeitänderung");
        return string.Join("  |  ", hints);
    }

    private static string FormatResolvedShift(ResolvedShift shift)
    {
        var endMarker = shift.EndsNextDay ? "+" : "";
        return $"{shift.Start:h\\:mm}-{endMarker}{shift.End:h\\:mm}";
    }

    private string FormatDate(DateOnly date)
    {
        var text = date.ToString("dd.MM.yyyy (ddd)");
        return _eventsByDate.ContainsKey(date) ? text + "  ⓘ" : text;
    }

    private void RefreshWarnings()
    {
        _warningRows.Clear();
        var settings = _database.LoadSettings();
        var periods = _database.LoadSchoolCinemaPeriods();
        var engine = new ShiftPlanEngine(settings, periods);
        var to = new DateOnly(_month.Year, _month.Month, DateTime.DaysInMonth(_month.Year, _month.Month));

        for (var date = _month; date <= to; date = date.AddDays(1))
        {
            var shift1 = GetShift(date, ShiftType.Shift1);
            var shift2 = GetShift(date, ShiftType.Shift2);
            shift1.EmployeeId = GetEmployeeId(date, ShiftType.Shift1);
            shift2.EmployeeId = GetEmployeeId(date, ShiftType.Shift2);
            var eventItems = _eventsByDate.TryGetValue(date, out var events) ? events : Array.Empty<SpecialEvent>();

            foreach (var warning in engine.GetRuleWarnings(date, shift1, shift2, eventItems))
            {
                _warningRows.Add(new WarningRow(
                    date,
                    warning.Shift,
                    warning.Message,
                    $"{date:dd.MM.}: {warning.Message}"));
            }
        }
    }

    private void ScheduleGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
    {
        if (e.Row.Item is ScheduleRow row)
        {
            Dispatcher.BeginInvoke(() => ApplyRowAssignments(row));
            return;
        }

        if (e.Row.Item is not DataRowView matrixRow ||
            e.Column is not DataGridComboBoxColumn comboColumn ||
            comboColumn.SelectedValueBinding is not System.Windows.Data.Binding selectedBinding ||
            string.IsNullOrWhiteSpace(selectedBinding.Path?.Path) ||
            !_isMatrixView)
            return;

        var employeeId = selectedBinding.Path.Path;
        var dateText = matrixRow["__Date"]?.ToString();
        if (!DateOnly.TryParseExact(dateText, "yyyy-MM-dd", null,
                System.Globalization.DateTimeStyles.None, out var date))
            return;

        Dispatcher.BeginInvoke(() =>
        {
            ApplyMatrixAssignment(date, employeeId, matrixRow[employeeId]?.ToString() ?? "");
            RefreshWarnings();
        });
    }

    private void ApplyMatrixAssignment(DateOnly date, string employeeId, string value)
    {
        foreach (var key in _employeeAssignments.Keys
                     .Where(key => key.Date == date && key.EmployeeId == employeeId)
                     .ToArray())
            _employeeAssignments.Remove(key);

        var assignment = value switch
        {
            "Vacation" => new EmployeeDayAssignment(date, employeeId, ShiftType.Shift1, AssignmentKind.Vacation),
            "Sick" => new EmployeeDayAssignment(date, employeeId, ShiftType.Shift1, AssignmentKind.Sick),
            "Shift1" => new EmployeeDayAssignment(date, employeeId, ShiftType.Shift1, AssignmentKind.Work),
            "Shift2" => new EmployeeDayAssignment(date, employeeId, ShiftType.Shift2, AssignmentKind.Work),
            _ => null
        };

        if (assignment is not null)
            _employeeAssignments[(date, employeeId)] = assignment;
    }

    private void ApplyRowAssignments(ScheduleRow row)
    {
        ApplyShiftAssignment(row.Date, ShiftType.Shift1, row.Shift1Employee, row.Shift1Kind);
        ApplyShiftAssignment(row.Date, ShiftType.Shift2, row.Shift2Employee, row.Shift2Kind);
        RefreshWarnings();
    }

    private void ApplyShiftAssignment(
        DateOnly date,
        ShiftType shift,
        string employeeId,
        AssignmentKind kind)
    {
        foreach (var key in _employeeAssignments.Keys
                     .Where(key => key.Date == date &&
                                   _employeeAssignments[key].Shift == shift)
                     .ToArray())
            _employeeAssignments.Remove(key);

        if (!string.IsNullOrWhiteSpace(employeeId))
        {
            _employeeAssignments[(date, employeeId)] =
                new EmployeeDayAssignment(date, employeeId, shift, kind);
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        ScheduleGrid.CommitEdit(DataGridEditingUnit.Cell, true);
        var from = _month;
        var to = new DateOnly(_month.Year, _month.Month, DateTime.DaysInMonth(_month.Year, _month.Month));
        _database.ReplaceEmployeeDayAssignments(
            from,
            to,
            _employeeAssignments.Values);

        foreach (var assignment in _shiftAssignments.Values)
        {
            if (assignment.Date >= from && assignment.Date <= to)
                _database.SaveShift(assignment);
        }
        LoadMonth();
        StatusText.Text = "Änderungen wurden gespeichert.";
    }

    private void PreviousMonth_Click(object sender, RoutedEventArgs e)
    {
        _month = _month.AddMonths(-1);
        LoadMonth();
    }

    private void NextMonth_Click(object sender, RoutedEventArgs e)
    {
        _month = _month.AddMonths(1);
        LoadMonth();
    }

    private void ToggleView_Click(object sender, RoutedEventArgs e)
    {
        ScheduleGrid.CommitEdit(DataGridEditingUnit.Cell, true);
        _isMatrixView = !_isMatrixView;
        _database.SetMetadata("schedule_view", _isMatrixView ? "matrix" : "shift");
        LoadMonth();
    }


    private void OpenEmployees_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new EmployeeManagerWindow(_database)
        {
            Owner = this
        };
        if (dialog.ShowDialog() == true)
        {
            LoadEmployees();
            LoadMonth();
        }
    }

    private void OpenSettings_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SettingsWindow(_database)
        {
            Owner = this
        };
        if (dialog.ShowDialog() == true)
            LoadMonth();
    }

    private void ChooseDatabaseFolder_Click(object sender, RoutedEventArgs e)
    {
        var path = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Dienstplan",
            "dienstplan.sqlite");
        MessageBox.Show(
            $"Die lokale Datenbank liegt unter:\n{path}",
            "Datenordner",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    private void InitialImport_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Dienstplan-Arbeitsmappe auswählen",
            Filter = "Excel-Arbeitsmappen|*.xlsm;*.xlsx",
            Multiselect = false
        };
        if (dialog.ShowDialog() != true)
            return;

        try
        {
            var result = new ExcelInitialImporter(_database).Import(dialog.FileName);
            LoadEmployees();
            LoadMonth();
            MessageBox.Show(
                $"{result.EmployeeCount} Mitarbeitende, {result.HolidayCount} Ferieneinträge und {result.SchoolCinemaCount} Kinowochen wurden übernommen.",
                "Excel-Erstübernahme",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Excel-Erstübernahme", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void EventImport_Click(object sender, RoutedEventArgs e)
    {
        var importer = new SpecialEventImporter(_database);
        var knownPath = importer.GetSourcePath();
        var dialog = new OpenFileDialog
        {
            Title = "Veranstaltungs-Arbeitsmappe auswählen",
            Filter = "Excel-Arbeitsmappen|*.xlsm;*.xlsx",
            FileName = !string.IsNullOrWhiteSpace(knownPath) ? knownPath : ""
        };
        if (dialog.ShowDialog() != true)
            return;

        try
        {
            var result = importer.Import(dialog.FileName);
            LoadMonth();
            MessageBox.Show(
                $"{result.ImportedCount} Veranstaltungen importiert.{(result.ConflictCount > 0 ? $" {result.ConflictCount} Konflikte prüfen." : "")}",
                "Sonderveranstaltungen",
                MessageBoxButton.OK,
                result.ConflictCount > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Sonderveranstaltungen", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void AddEvent_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SpecialEventWindow(_month)
        {
            Owner = this
        };
        if (dialog.ShowDialog() == true && dialog.Result is not null)
        {
            _database.SaveSpecialEvent(dialog.Result);
            LoadMonth();
        }
    }

    private void ExportExcel_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Dienstplan als Excel exportieren",
            Filter = "Excel-Arbeitsmappe|*.xlsx",
            FileName = $"Dienstplan_{_month:yyyy_MM}.xlsx"
        };
        if (dialog.ShowDialog() != true)
            return;

        try
        {
            var to = new DateOnly(_month.Year, _month.Month, DateTime.DaysInMonth(_month.Year, _month.Month));
            var template = Path.Combine(AppContext.BaseDirectory, "Dienstplan_Template_Makros_Repariert.xlsm");
            if (!File.Exists(template))
            {
                template = Path.Combine(
                    Directory.GetParent(AppContext.BaseDirectory)?.Parent?.Parent?.Parent?.FullName ?? "",
                    "Dienstplan_Template_Makros_Repariert.xlsm");
            }
            var result = new ExcelExporter(_database).Export(
                _month,
                to,
                dialog.FileName,
                File.Exists(template) ? template : null);
            MessageBox.Show(
                $"Export erstellt:\n{result.OutputPath}",
                "Excel-Export",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Excel-Export", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}

public sealed class ScheduleRow : INotifyPropertyChanged
{
    public DateOnly Date { get; set; }
    public string DateText { get; set; } = "";

    private string _shift1Employee = "";
    public string Shift1Employee
    {
        get => _shift1Employee;
        set
        {
            _shift1Employee = value;
            OnPropertyChanged();
        }
    }

    private AssignmentKind _shift1Kind;
    public AssignmentKind Shift1Kind
    {
        get => _shift1Kind;
        set
        {
            _shift1Kind = value;
            OnPropertyChanged();
        }
    }

    public string Shift1Time { get; set; } = "";
    public string Shift1Hints { get; set; } = "";

    private string _shift2Employee = "";
    public string Shift2Employee
    {
        get => _shift2Employee;
        set
        {
            _shift2Employee = value;
            OnPropertyChanged();
        }
    }

    private AssignmentKind _shift2Kind;
    public AssignmentKind Shift2Kind
    {
        get => _shift2Kind;
        set
        {
            _shift2Kind = value;
            OnPropertyChanged();
        }
    }

    public string Shift2Time { get; set; } = "";
    public string Shift2Hints { get; set; } = "";

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([System.Runtime.CompilerServices.CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed record EmployeeChoice(string Id, string Name);
public sealed record KindChoice(AssignmentKind Kind, string Name);
public sealed record MatrixChoice(string Value, string Name);

public sealed record WarningRow(
    DateOnly Date,
    ShiftType? Shift,
    string Message,
    string DateText);
