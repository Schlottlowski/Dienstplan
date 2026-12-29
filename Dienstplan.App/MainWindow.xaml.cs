using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Data;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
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
    private ShiftPlanEngine _engine = null!;
    private bool _isMatrixView;

    // DIENSTPLAN_DATA_DIR überschreibt den Standardordner (%LOCALAPPDATA%\Dienstplan), z. B. für Laufwerks-/Share-Betrieb.
    private static string GetDatabasePath()
    {
        var folder = Environment.GetEnvironmentVariable("DIENSTPLAN_DATA_DIR");
        if (string.IsNullOrWhiteSpace(folder))
        {
            folder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Dienstplan");
        }

        return Path.Combine(Path.GetFullPath(folder), "dienstplan.sqlite");
    }

    public MainWindow()
    {
        InitializeComponent();
        DataGridComboBehavior.Attach(ScheduleGrid);

        var databasePath = GetDatabasePath();
        Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
        _database = new AppDatabase(databasePath);
        _month = new DateOnly(DateTime.Today.Year, DateTime.Today.Month, 1);
        _isMatrixView = _database.GetMetadata("schedule_view") == "matrix";

        Closed += (_, _) => _database.Dispose();
        Closing += Window_Closing;
        // Nur ein Tooltip gleichzeitig: öffnet ein Hover-Tooltip, wird der Klick-Tooltip geschlossen.
        AddHandler(ToolTipService.ToolTipOpeningEvent, new ToolTipEventHandler((_, _) =>
        {
            if (_dateClickTip is not null)
                _dateClickTip.IsOpen = false;
        }), true);
        LoadEmployees();
        SeedDefaultEmployees();
        LoadMonth();
        Loaded += (_, _) => OfferMonthCopy();
        Loaded += (_, _) => RunEventImport(interactive: false);
        Loaded += async (_, _) => await CheckHolidaysForYearChangeAsync();
    }

    // Jahreswechsel: fehlen Ferien für das aktuelle (ab November auch nächste) Jahr, wird still online abgefragt.
    private async Task CheckHolidaysForYearChangeAsync()
    {
        var today = DateTime.Today;
        var years = new[] { today.Year, today.Month >= 11 ? today.Year + 1 : today.Year }.Distinct().ToArray();
        var publicHolidaysChanged = false;
        foreach (var year in years)
            publicHolidaysChanged |= await PublicHolidaySync.EnsureYearAsync(_database, year);
        if (publicHolidaysChanged)
        {
            ScheduleGrid.CommitEdit(DataGridEditingUnit.Row, true);
            LoadMonth();
        }

        var holidays = _database.LoadHolidays();
        var missing = years
            .FirstOrDefault(year => !SchoolHolidayClient.HasHolidaysInYear(holidays, year));
        if (missing == 0)
            return;
        if (await HolidayWindow.FetchAndConfirmAsync(this, _database, missing, silent: true))
        {
            ScheduleGrid.CommitEdit(DataGridEditingUnit.Row, true);
            LoadMonth();
        }
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var upcoming = _database.LoadSpecialEvents(today, null);
        if (upcoming.Count == 0)
            return;

        var engine = new ShiftPlanEngine(_database.LoadSettings(), _database.LoadSchoolCinemaPeriods());
        var last = upcoming.Max(item => item.Date);
        var shifts = _database.LoadShifts(today, last)
            .ToDictionary(item => (item.Date, item.Shift));
        var problems = EventShiftHints.FindEventsNeedingAttention(
            engine,
            upcoming,
            (date, shift) => shifts.TryGetValue((date, shift), out var item)
                ? item
                : new ShiftAssignment { Date = date, Shift = shift },
            today);
        if (problems.Count == 0)
            return;

        var lines = problems.Take(10).Select(item => item.StartTime is null
            ? $"• {item.Date:dd.MM.} {item.Kind} {item.Cinema}: Uhrzeit fehlt"
            : $"• {item.Date:dd.MM.} {item.Kind} {item.Cinema}: {item.StartTime:h\\:mm} außerhalb der Schichten");
        var more = problems.Count > 10 ? $"\n… und {problems.Count - 10} weitere" : "";
        var answer = MessageBox.Show(
            $"Es gibt {problems.Count} kommende Veranstaltung(en) außerhalb der regulären Schichtzeiten " +
            $"oder ohne Uhrzeit:\n\n{string.Join("\n", lines)}{more}\n\nTrotzdem beenden?",
            "Dienstplan beenden",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes)
            e.Cancel = true;
    }

    private void ToggleWarnings_Click(object sender, RoutedEventArgs e)
    {
        var show = WarningPanel.Visibility != Visibility.Visible;
        WarningPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        WarningColumn.Width = show ? new GridLength(330) : new GridLength(0);
    }

    private bool _sidebarCollapsed;

    private void ToggleSidebar_Click(object sender, RoutedEventArgs e)
    {
        _sidebarCollapsed = !_sidebarCollapsed;
        var labelVisibility = _sidebarCollapsed ? Visibility.Collapsed : Visibility.Visible;

        SidebarColumn.Width = new GridLength(_sidebarCollapsed ? 72 : 232);
        foreach (UIElement element in new UIElement[]
                 { BrandText, MenuHeader, PlanLabel, WarningsLabel, EmployeesLabel, SettingsLabel, DatabaseLabel, SidebarToggleLabel })
            element.Visibility = labelVisibility;

        BrandPanel.Margin = _sidebarCollapsed ? new Thickness(19, 26, 0, 22) : new Thickness(22, 26, 22, 22);
        WarningsNavContent.Width = _sidebarCollapsed ? 26 : 170;
        foreach (var (button, iconWidth) in new[]
                 {
                     (PlanNavigationButton, 26), (WarningsNavigationButton, 26), (EmployeesNavigationButton, 26),
                     (SettingsNavigationButton, 26), (DatabaseNavigationButton, 22), (SidebarToggleButton, 22),
                 })
            button.Padding = _sidebarCollapsed ? new Thickness((44 - iconWidth) / 2.0, 0, 0, 0) : new Thickness(14, 0, 14, 0);

        SidebarToggleIcon.Text = _sidebarCollapsed ? "\uE76C" : "\uE76B";
        SidebarToggleButton.ToolTip = _sidebarCollapsed ? "Navigation ausklappen" : "Navigation einklappen";
    }

    private void More_Click(object sender, RoutedEventArgs e)
    {
        MoreButton.ContextMenu.PlacementTarget = MoreButton;
        MoreButton.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        MoreButton.ContextMenu.IsOpen = true;
    }

    private void Today_Click(object sender, RoutedEventArgs e)
    {
        var current = new DateOnly(DateTime.Today.Year, DateTime.Today.Month, 1);
        if (current != _month)
        {
            _month = current;
            LoadMonth();
        }
        SelectDate(DateOnly.FromDateTime(DateTime.Today));
    }

    private void SetView_Click(object sender, RoutedEventArgs e)
    {
        var matrix = (sender as FrameworkElement)?.Tag as string == "matrix";
        if (matrix == _isMatrixView)
            return;
        if (!ConfirmSaveOrDiscardChanges())
        {
            // Radio-Button auf die aktuelle Ansicht zurücksetzen, da der Klick ihn bereits umgeschaltet hat.
            ShiftViewRadio.IsChecked = !_isMatrixView;
            MatrixViewRadio.IsChecked = _isMatrixView;
            return;
        }
        _isMatrixView = matrix;
        _database.SetMetadata("schedule_view", _isMatrixView ? "matrix" : "shift");
        LoadMonth();
    }

    // Fragt bei ungespeicherten Änderungen nach. false = Abbruch (Ansicht beibehalten).
    private bool ConfirmSaveOrDiscardChanges()
    {
        ScheduleGrid.CommitEdit(DataGridEditingUnit.Cell, true);
        if (DirtyBadge.Visibility != Visibility.Visible)
            return true;

        var dialog = new SaveChangesWindow { Owner = this };
        dialog.ShowDialog();
        var answer = dialog.Result;
        if (answer == MessageBoxResult.Cancel)
            return false;
        if (answer == MessageBoxResult.Yes)
            Save_Click(this, new RoutedEventArgs());
        return true;
    }

    private void WarningList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (WarningList.SelectedItem is WarningRow warning)
            SelectDate(warning.Date, warning.Shift);
    }

    private void SelectDate(DateOnly date, ShiftType? shift = null)
    {
        object? target = _isMatrixView
            ? (ScheduleGrid.ItemsSource as DataView)?.Cast<DataRowView>()
                .FirstOrDefault(row => row["__Date"]?.ToString() == date.ToString("yyyy-MM-dd"))
            : _scheduleRows.FirstOrDefault(row => row.Date == date);
        if (target is null)
            return;
        ScheduleGrid.SelectedItem = target;
        ScheduleGrid.ScrollIntoView(target);

        // Schichtansicht: Zelle der betroffenen Schicht anspringen (Spalte 1 = Schicht 1, Spalte 4 = Schicht 2).
        if (shift is not null && !_isMatrixView && target is ScheduleRow)
        {
            var column = ScheduleGrid.Columns[shift == ShiftType.Shift1 ? 1 : 3];
            ScheduleGrid.CurrentCell = new DataGridCellInfo(target, column);
        }
    }

    private DateOnly? GetSelectedDate()
    {
        return ScheduleGrid.SelectedItem switch
        {
            ScheduleRow row => row.Date,
            DataRowView view when DateOnly.TryParseExact(view["__Date"]?.ToString(), "yyyy-MM-dd", out var date) => date,
            _ => null
        };
    }

    private void MarkDirty()
    {
        DirtyBadge.Visibility = Visibility.Visible;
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
        ShiftViewRadio.IsChecked = !_isMatrixView;
        MatrixViewRadio.IsChecked = _isMatrixView;
        DirtyBadge.Visibility = Visibility.Collapsed;

        var from = _month;
        var to = new DateOnly(_month.Year, _month.Month, DateTime.DaysInMonth(_month.Year, _month.Month));
        _engine = new ShiftPlanEngine(_database.LoadSettings(), _database.LoadSchoolCinemaPeriods());
        _employeeAssignments.Clear();
        foreach (var assignment in _database.LoadEmployeeDayAssignments(from, to))
        {
            if (assignment.EmployeeId is not null)
                _employeeAssignments[(assignment.Date, assignment.EmployeeId)] = assignment;
        }

        // Ein Tag Vorlauf: Vorbereitungshinweise für Events am Folgetag des Monatsletzten.
        _shiftAssignments.Clear();
        foreach (var assignment in _database.LoadShifts(from, to.AddDays(1)))
            _shiftAssignments[(assignment.Date, assignment.Shift)] = assignment;

        _eventsByDate.Clear();
        foreach (var group in _database.LoadSpecialEvents(from, to.AddDays(1)).GroupBy(item => item.Date))
            _eventsByDate[group.Key] = group.ToArray();

        _holidayCalendar = new HolidayCalendar(
            _database.LoadHolidays(from, to),
            _database.LoadSchoolCinemaPeriods(from, to));

        _publicHolidayDates = HolidayBonusPolicy.Enabled
            ? _database.LoadPublicHolidays(from, to).Select(h => h.Date).ToHashSet()
            : [];

        _latestChanges = CellChangeInfo.LatestByDate(_database.LoadChangeLog(5000));
        if (_isMatrixView)
            BuildMatrixView();
        else
            BuildShiftView();

        RefreshWarnings();
        StatusText.Text = $"Stand: {_month:MMMM yyyy}  |  {_employees.Count} aktive Mitarbeitende";
    }

    private HolidayCalendar _holidayCalendar = new([]);
    private HashSet<DateOnly> _publicHolidayDates = [];

    private IReadOnlyDictionary<DateOnly, ChangeLogEntry> _latestChanges = new Dictionary<DateOnly, ChangeLogEntry>();

    private string? BuildChangeTip(DateOnly date)
        => _latestChanges.TryGetValue(date, out var entry) ? CellChangeInfo.FormatTooltip(entry) : null;

    private void BuildShiftView()
    {
        _scheduleRows.Clear();
        ScheduleGrid.ItemsSource = _scheduleRows;
        ScheduleGrid.Columns.Clear();
        ScheduleGrid.ClearValue(DataGrid.ColumnHeaderStyleProperty);
        ScheduleGrid.RowStyle = CreateRowStyle("IsWeekend", "IsHoliday", "IsToday");

        ScheduleGrid.Columns.Add(CreateDateColumn("DateCellShift", nameof(ScheduleRow.DateTip), nameof(ScheduleRow.DateLevel)));

        var employees = new ObservableCollection<EmployeeChoice>
        {
            new("", "")
        };
        foreach (var employee in _employees)
            employees.Add(new EmployeeChoice(employee.Id, employee.Name));

        ScheduleGrid.Columns.Add(CreateEmployeeColumn("Shift1Employee", "Schicht 1", employees,
            CreateShiftCellStyle("Shift1Employee", "Shift1Brush", "Shift1InkBrush")));
        ScheduleGrid.Columns.Add(CreateTextColumn("Shift1Time", "Zeit"));
        ScheduleGrid.Columns.Add(CreateEmployeeColumn("Shift2Employee", "Schicht 2", employees,
            CreateShiftCellStyle("Shift2Employee", "Shift2Brush", "Shift2InkBrush")));
        ScheduleGrid.Columns.Add(CreateTextColumn("Shift2Time", "Zeit"));
        ScheduleGrid.Columns.Add(new DataGridTextColumn
        {
            Header = "Hinweise",
            Binding = new Binding(nameof(ScheduleRow.Hints)) { Mode = BindingMode.OneWay },
            IsReadOnly = true,
            ElementStyle = CreateHintStyle(nameof(ScheduleRow.Hints)),
            Width = new DataGridLength(1, DataGridLengthUnitType.Star)
        });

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

            _scheduleRows.Add(new ScheduleRow
            {
                Date = date,
                Weekday = date.ToString("ddd"),
                DayText = date.ToString("dd.MM."),
                IsWeekend = IsWeekend(date),
                IsHoliday = _holidayCalendar.IsHoliday(date),
                IsToday = date == DateOnly.FromDateTime(DateTime.Today),
                HasEvents = _eventsByDate.ContainsKey(date),
                DateTip = BuildDateTip(date),
                DateLevel = GetDateLevel(date),
                Shift1Employee = GetWorkEmployeeId(date, ShiftType.Shift1),
                Shift1Time = FormatResolvedShift(resolved1),
                Shift2Employee = GetWorkEmployeeId(date, ShiftType.Shift2),
                Shift2Time = FormatResolvedShift(resolved2),
                Hints = BuildHintText(date)
            });
        }
    }

    private void BuildMatrixView()
    {
        var table = new DataTable();
        table.Columns.Add("__Date", typeof(string));
        table.Columns.Add("__Weekday", typeof(string));
        table.Columns.Add("__Day", typeof(string));
        table.Columns.Add("__Weekend", typeof(bool));
        table.Columns.Add("__Holiday", typeof(bool));
        table.Columns.Add("__Today", typeof(bool));
        table.Columns.Add("__Events", typeof(bool));
        table.Columns.Add("__Warn", typeof(bool));
        table.Columns.Add("__Info", typeof(bool));
        table.Columns.Add("__Tip", typeof(string));
        table.Columns.Add("__Level", typeof(string));
        foreach (var employee in _employees)
        {
            table.Columns.Add(employee.Id, typeof(string));
            table.Columns.Add(MatrixTimeColumn(employee.Id), typeof(string));
            table.Columns.Add(MatrixWorkColumn(employee.Id), typeof(bool));
        }

        var to = new DateOnly(_month.Year, _month.Month, DateTime.DaysInMonth(_month.Year, _month.Month));
        for (var date = _month; date <= to; date = date.AddDays(1))
        {
            var row = table.NewRow();
            row["__Date"] = date.ToString("yyyy-MM-dd");
            row["__Weekday"] = date.ToString("ddd");
            row["__Day"] = date.ToString("dd.MM.");
            row["__Weekend"] = IsWeekend(date);
            row["__Holiday"] = _holidayCalendar.IsHoliday(date);
            row["__Today"] = date == DateOnly.FromDateTime(DateTime.Today);
            row["__Events"] = _eventsByDate.ContainsKey(date);
            row["__Warn"] = false;
            row["__Info"] = false;
            row["__Tip"] = (object?)BuildDateTip(date) ?? DBNull.Value;
            row["__Level"] = GetDateLevel(date);
            foreach (var employee in _employees)
            {
                var timeLabel = "";
                var isWork = false;
                if (_employeeAssignments.TryGetValue((date, employee.Id), out var assignment))
                {
                    row[employee.Id] = assignment.Kind switch
                    {
                        AssignmentKind.Vacation => "Vacation",
                        AssignmentKind.Sick => "Sick",
                        AssignmentKind.Blocked => "Blocked",
                        _ => assignment.Shift switch
                        {
                            ShiftType.Both => "Both",
                            ShiftType.Shift2 => "Shift2",
                            _ => "Shift1"
                        }
                    };
                    if (assignment.Kind == AssignmentKind.Work)
                    {
                        isWork = true;
                        timeLabel = ShiftTimeOverrides.FormatLabel(
                            ShiftTimeOverrides.Describe(_engine, date, assignment.Shift ?? ShiftType.Shift1, GetShift));
                    }
                }
                else
                    row[employee.Id] = "";
                row[MatrixTimeColumn(employee.Id)] = timeLabel;
                row[MatrixWorkColumn(employee.Id)] = isWork;
            }
            table.Rows.Add(row);
        }

        ScheduleGrid.Columns.Clear();
        // Zeilen wachsen nur, wenn eine angepasste Zeit als zweite Zeile angezeigt wird
        ScheduleGrid.RowHeight = double.NaN;
        ScheduleGrid.MinRowHeight = 38;
        ScheduleGrid.RowStyle = CreateRowStyle("[__Weekend]", "[__Holiday]", "[__Today]");
        var dateColumn = CreateDateColumn("DateCellMatrix", "[__Tip]", "[__Level]");
        AddColumnSeparator(dateColumn.CellStyle);
        ScheduleGrid.Columns.Add(dateColumn);
        var headerStyle = new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader), (Style)FindResource(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader)));
        headerStyle.Setters.Add(new Setter(Control.BorderBrushProperty, FindResource("BorderBrush")));
        headerStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0, 0, 1, 1)));
                // Zeilen haben links einen 3px-Rand (Markierung); Header entsprechend versetzen.
                headerStyle.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(3, 0, -3, 0)));
        ScheduleGrid.ColumnHeaderStyle = headerStyle;
        foreach (var employee in _employees)
        {
            ScheduleGrid.Columns.Add(new DataGridComboBoxColumn
            {
                Header = employee.Name,
                ItemsSource = MatrixChoices,
                SelectedValuePath = nameof(MatrixChoice.Value),
                DisplayMemberPath = nameof(MatrixChoice.Name),
                SelectedValueBinding = new Binding(employee.Id)
                {
                    UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
                },
                ElementStyle = (Style)FindResource("CellCombo"),
                EditingElementStyle = (Style)FindResource("CellCombo"),
                CellStyle = CreateMatrixCellStyle(employee.Id),
                Width = new DataGridLength(1, DataGridLengthUnitType.Star),
                MinWidth = 150
            });
        }
        ScheduleGrid.ItemsSource = table.DefaultView;
    }

    private static readonly MatrixChoice[] MatrixChoices =
    {
        new("", ""),
        new("Shift1", "Schicht 1"),
        new("Shift2", "Schicht 2"),
        new("Both", "Beide"),
        new("Vacation", "Urlaub"),
        new("Sick", "Krank"),
        new("Blocked", "Blocker")
    };

    private static bool IsWeekend(DateOnly date)
        => date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

    private DataGridTemplateColumn CreateDateColumn(string templateKey, string tipPath, string levelPath)
    {
        var cellStyle = new Style(typeof(DataGridCell), (Style)FindResource(typeof(DataGridCell)));
        cellStyle.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding(tipPath)));
        cellStyle.Setters.Add(new EventSetter(UIElement.PreviewMouseLeftButtonUpEvent,
            new MouseButtonEventHandler(DateCell_Click)));
        foreach (var (level, brushKey) in new[]
                 {
                     ("Holiday", "DateHolidayBrush"), ("Cinema", "DateCinemaBrush"),
                     ("Warning", "DateWarningBrush"), ("Event", "DateEventBrush")
                 })
        {
            var trigger = new DataTrigger { Binding = new Binding(levelPath), Value = level };
            trigger.Setters.Add(new Setter(Control.BackgroundProperty, FindResource(brushKey)));
            cellStyle.Triggers.Add(trigger);
        }

        return new DataGridTemplateColumn
        {
            Header = "Tag",
            CellTemplate = (DataTemplate)FindResource(templateKey),
            CellStyle = cellStyle,
            IsReadOnly = true,
            Width = new DataGridLength(134),
            MinWidth = 100
        };
    }

    private ToolTip? _dateClickTip;

    // Klick auf die Datumszelle zeigt den Tooltip dauerhaft bis zum nächsten Klick außerhalb.
    private void DateCell_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is not DataGridCell cell || cell.ToolTip is not string text || string.IsNullOrEmpty(text))
            return;
        if (_dateClickTip is not null)
            _dateClickTip.IsOpen = false;
        _dateClickTip = new ToolTip
        {
            Content = text,
            PlacementTarget = cell,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
            StaysOpen = false,
            IsOpen = true
        };
    }

    private Style CreateRowStyle(string weekendPath, string holidayPath, string todayPath)
    {
        var style = new Style(typeof(DataGridRow), (Style)FindResource(typeof(DataGridRow)));
        style.Triggers.Add(BoolTrigger(weekendPath, "WeekendBrush"));
        style.Triggers.Add(BoolTrigger(holidayPath, "HolidayBrush"));
        style.Triggers.Add(BoolTrigger(todayPath, "TodayBrush"));
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Control.BackgroundProperty, FindResource("HoverBrush")));
        style.Triggers.Add(hover);
        var selected = new Trigger { Property = DataGridRow.IsSelectedProperty, Value = true };
        selected.Setters.Add(new Setter(Control.BackgroundProperty, FindResource("AccentSoftBrush")));
        selected.Setters.Add(new Setter(Control.BorderBrushProperty, FindResource("AccentBrush")));
        style.Triggers.Add(selected);
        return style;
    }

    private DataTrigger BoolTrigger(string path, string brushKey)
    {
        var trigger = new DataTrigger { Binding = new Binding(path), Value = true };
        trigger.Setters.Add(new Setter(Control.BackgroundProperty, FindResource(brushKey)));
        return trigger;
    }

    private Style CreateCellStyle(
        Brush? defaultBackground,
        Brush? defaultForeground,
        params (string Path, object Value, string Background, string Foreground)[] rules)
    {
        var style = new Style(typeof(DataGridCell), (Style)FindResource(typeof(DataGridCell)));
        if (defaultBackground is not null)
            style.Setters.Add(new Setter(Control.BackgroundProperty, defaultBackground));
        if (defaultForeground is not null)
            style.Setters.Add(new Setter(Control.ForegroundProperty, defaultForeground));
        foreach (var rule in rules)
        {
            var trigger = new DataTrigger { Binding = new Binding(rule.Path), Value = rule.Value };
            trigger.Setters.Add(new Setter(Control.BackgroundProperty,
                rule.Background == "" ? Brushes.Transparent : FindResource(rule.Background)));
            trigger.Setters.Add(new Setter(Control.ForegroundProperty,
                FindResource(rule.Foreground == "" ? "InkBrush" : rule.Foreground)));
            style.Triggers.Add(trigger);
        }
        return style;
    }

    // Leere Mitarbeiter-Zelle bleibt trotz Standardfarbe neutral
    private Style CreateShiftCellStyle(string employeePath, string workBrush, string workInkBrush)
        => CreateCellStyle(
            (Brush)FindResource(workBrush),
            (Brush)FindResource(workInkBrush),
            (employeePath, "", "", ""));

    private Style CreateMatrixCellStyle(string employeeId)
    {
        var style = CreateCellStyle(null, null,
            (employeeId, "Shift1", "Shift1Brush", "Shift1InkBrush"),
            (employeeId, "Shift2", "Shift2Brush", "Shift2InkBrush"),
            (employeeId, "Both", "BothBrush", "BothInkBrush"),
            (employeeId, "Vacation", "VacationBrush", "VacationInkBrush"),
            (employeeId, "Sick", "SickBrush", "SickInkBrush"),
            (employeeId, "Blocked", "BlockerBrush", "BlockerInkBrush"));
        AddColumnSeparator(style);
        style.Setters.Add(new Setter(FrameworkElement.TagProperty, employeeId));
        style.Setters.Add(new Setter(Control.TemplateProperty, CreateMatrixCellTemplate(employeeId)));
        style.Setters.Add(new EventSetter(
            System.Windows.Controls.Primitives.ButtonBase.ClickEvent,
            new RoutedEventHandler(MatrixTimeButton_Click)));
        return style;
    }

    private static string MatrixTimeColumn(string employeeId) => $"{employeeId}__Time";

    private static string MatrixWorkColumn(string employeeId) => $"{employeeId}__Work";

    // Zelle wie die Standardzelle, ergänzt um Zeit-Label (nur bei angepassten Zeiten) und Hover-Icon (nur bei Arbeitsschichten).
    private ControlTemplate CreateMatrixCellTemplate(string employeeId)
    {
        FrameworkElementFactory FromTemplatedParent(FrameworkElementFactory factory, DependencyProperty target, DependencyProperty source)
        {
            factory.SetBinding(target, new Binding
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent),
                Path = new PropertyPath(source)
            });
            return factory;
        }

        var border = new FrameworkElementFactory(typeof(Border));
        FromTemplatedParent(border, Border.BackgroundProperty, Control.BackgroundProperty);
        FromTemplatedParent(border, Border.PaddingProperty, Control.PaddingProperty);
        FromTemplatedParent(border, Border.BorderBrushProperty, Control.BorderBrushProperty);
        FromTemplatedParent(border, Border.BorderThicknessProperty, Control.BorderThicknessProperty);
        border.SetValue(FrameworkElement.SnapsToDevicePixelsProperty, true);

        var grid = new FrameworkElementFactory(typeof(Grid));
        var stack = new FrameworkElementFactory(typeof(StackPanel));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        stack.AppendChild(presenter);

        var line = new FrameworkElementFactory(typeof(DockPanel), "TimeLine");
        line.SetValue(FrameworkElement.MarginProperty, new Thickness(10, 0, 6, 3));
        line.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);

        var lineButton = new FrameworkElementFactory(typeof(Button));
        lineButton.SetValue(FrameworkElement.StyleProperty, FindResource("CellIconButton"));
        lineButton.SetValue(ContentControl.ContentProperty, "\uE916");
        lineButton.SetValue(FrameworkElement.ToolTipProperty, "Zeiten anpassen");
        lineButton.SetValue(DockPanel.DockProperty, Dock.Right);
        line.AppendChild(lineButton);

        var label = new FrameworkElementFactory(typeof(TextBlock));
        label.SetBinding(TextBlock.TextProperty, new Binding($"[{MatrixTimeColumn(employeeId)}]") { Mode = BindingMode.OneWay });
        label.SetValue(TextBlock.FontSizeProperty, 10.5);
        label.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        label.SetValue(TextBlock.ForegroundProperty, FindResource("MutedBrush"));
        label.SetValue(UIElement.IsHitTestVisibleProperty, false);
        label.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        line.AppendChild(label);
        stack.AppendChild(line);
        grid.AppendChild(stack);

        // Rechts neben dem Dropdown-Pfeil der ComboBox (Padding 26)
        var overlay = new FrameworkElementFactory(typeof(StackPanel));
        overlay.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
        overlay.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right);
        overlay.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        overlay.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 28, 0));

        var button = new FrameworkElementFactory(typeof(Button), "TimeButton");
        button.SetValue(FrameworkElement.StyleProperty, FindResource("CellIconButton"));
        button.SetValue(ContentControl.ContentProperty, "\uE916");
        button.SetValue(FrameworkElement.ToolTipProperty, "Zeiten anpassen");
        button.SetValue(UIElement.OpacityProperty, 0.0);
        overlay.AppendChild(button);
        grid.AppendChild(overlay);
        border.AppendChild(grid);

        var template = new ControlTemplate(typeof(DataGridCell)) { VisualTree = border };
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(UIElement.OpacityProperty, 1.0, "TimeButton"));
        template.Triggers.Add(hover);
        var hasTime = new DataTrigger
        {
            Binding = new Binding($"[{MatrixTimeColumn(employeeId)}]") { Converter = new NonEmptyStringConverter() },
            Value = true
        };
        hasTime.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "TimeLine"));
        hasTime.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Collapsed, "TimeButton"));
        template.Triggers.Add(hasTime);
        var notWork = new DataTrigger
        {
            Binding = new Binding($"[{MatrixWorkColumn(employeeId)}]"),
            Value = false
        };
        notWork.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Collapsed, "TimeButton"));
        template.Triggers.Add(notWork);
        return template;
    }

    private void MatrixTimeButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not DataGridCell { Tag: string employeeId, DataContext: DataRowView row } ||
            e.OriginalSource is not Button ||
            !DateOnly.TryParseExact(row["__Date"]?.ToString(), "yyyy-MM-dd", out var date) ||
            !_employeeAssignments.TryGetValue((date, employeeId), out var assignment) ||
            assignment.Kind != AssignmentKind.Work)
            return;

        e.Handled = true;
        var shift = assignment.Shift ?? ShiftType.Shift1;
        var span = ShiftTimeOverrides.Describe(_engine, date, shift, GetShift);
        var name = _employees.FirstOrDefault(employee => employee.Id == employeeId)?.Name ?? employeeId;
        var slot = shift switch { ShiftType.Both => "Beide Schichten", ShiftType.Shift2 => "Schicht 2", _ => "Schicht 1" };
        var dialog = new ShiftTimeCellWindow($"{name} · {date:ddd dd.MM.yyyy} · {slot}", span) { Owner = this };
        if (dialog.ShowDialog() != true)
            return;

        ApplyShiftTimeChange(date, () =>
            ShiftTimeOverrides.Apply(shift, date, span, dialog.Start, dialog.End, GetOrCreateShift));
    }

    // Trennlinie rechts der Zelle (Matrix-Ansicht), bei vielen Mitarbeitern besser lesbar.
    private void AddColumnSeparator(Style style)
    {
        style.Setters.Add(new Setter(Control.BorderBrushProperty, FindResource("BorderBrush")));
        style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0, 0, 1, 0)));
    }

    private Style CreateHintStyle(string path)
    {
        var style = new Style(typeof(TextBlock), (Style)FindResource("CellTextMuted"));
        style.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding(path)));
        return style;
    }

    private DataGridComboBoxColumn CreateEmployeeColumn(
        string propertyName,
        string header,
        ObservableCollection<EmployeeChoice> employees,
        Style cellStyle)
    {
        return new DataGridComboBoxColumn
        {
            Header = header,
            ItemsSource = employees,
            SelectedValuePath = nameof(EmployeeChoice.Id),
            DisplayMemberPath = nameof(EmployeeChoice.Name),
            SelectedValueBinding = new Binding(propertyName)
            {
                UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
            },
            ElementStyle = (Style)FindResource("CellCombo"),
            EditingElementStyle = (Style)FindResource("CellCombo"),
            CellStyle = cellStyle,
            Width = new DataGridLength(1, DataGridLengthUnitType.Star),
            MinWidth = 130
        };
    }

    // Zeit-Zelle der Schichten-Ansicht: "HH:mm-HH:mm" direkt bearbeitbar (leer = Standardzeit).
    private DataGridTextColumn CreateTextColumn(string propertyName, string header)
    {
        return new DataGridTextColumn
        {
            Header = header,
            Binding = new Binding(propertyName) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus },
            ElementStyle = (Style)FindResource("CellTextMuted"),
            Width = new DataGridLength(110)
        };
    }

    private ShiftAssignment GetShift(DateOnly date, ShiftType shift)
    {
        if (_shiftAssignments.TryGetValue((date, shift), out var assignment))
            return assignment;
        return new ShiftAssignment { Date = date, Shift = shift };
    }

    private string GetEmployeeId(DateOnly date, ShiftType shift)
        => EmployeeDayAssignmentEditor.FindSlotEmployeeId(
            _employeeAssignments.Values, date, shift, GetEmployeeOrder) ?? "";

    private string GetEmployeeName(string employeeId)
        => _employees.FirstOrDefault(employee => employee.Id == employeeId)?.Name ?? employeeId;

    // Schichtansicht: nur Arbeitsschichten; Urlaub/Krank/Blocker belegen keine Schicht.
    private string GetWorkEmployeeId(DateOnly date, ShiftType shift)
        => EmployeeDayAssignmentEditor.FindSlotEmployeeId(
            _employeeAssignments.Values.Where(item => item.Kind == AssignmentKind.Work),
            date, shift, GetEmployeeOrder) ?? "";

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

    // Tooltip je Tag; Reihenfolge = Priorität: Sonderveranstaltung > Warnung > Schulkinowoche > Ferien.
    private string? BuildDateTip(DateOnly date)
    {
        var lines = new List<string>();
        lines.AddRange(BuildEventLines(date));
        lines.AddRange(_warningRows.Where(item => item.Date == date).Select(item => item.Message));
        if (_holidayCalendar.IsSchoolCinemaWeek(date))
            lines.Add("Schulkinowoche");
        lines.AddRange(_holidayCalendar.NamesOn(date));
        return lines.Count == 0 ? null : string.Join("\n", lines.Select(line => "- " + line));
    }

    private string GetDateLevel(DateOnly date)
    {
        if (_eventsByDate.ContainsKey(date))
            return "Event";
        if (_warningRows.Any(item => item.Date == date && item.Severity == RuleSeverity.Warning))
            return "Warning";
        if (_holidayCalendar.IsSchoolCinemaWeek(date))
            return "Cinema";
        return _holidayCalendar.IsHoliday(date) ? "Holiday" : "";
    }

    private IEnumerable<string> BuildEventLines(DateOnly date)
    {
        if (!_eventsByDate.TryGetValue(date, out var events))
            return [];
        return events.Select(item => item.StartTime is null
            ? $"{item.Kind} · {item.Cinema} · Uhrzeit fehlt"
            : $"{item.Kind} · {item.Cinema} · {item.StartTime.Value:h\\:mm}");
    }

    private string BuildHintText(DateOnly date)
        => ShiftCellHints.Format(ShiftCellHints.Build(
            _engine,
            date,
            source => _eventsByDate.TryGetValue(source, out var events) ? events : Array.Empty<SpecialEvent>(),
            GetShift));

    private static string FormatResolvedShift(ResolvedShift shift)
    {
        var endMarker = shift.EndsNextDay ? "+" : "";
        return $"{shift.Start:h\\:mm}-{endMarker}{shift.End:h\\:mm}";
    }

    private void RefreshWarnings()
    {
        _warningRows.Clear();
        var settings = _database.LoadSettings();
        var periods = _database.LoadSchoolCinemaPeriods();
        var engine = new ShiftPlanEngine(settings, periods);
        var to = new DateOnly(_month.Year, _month.Month, DateTime.DaysInMonth(_month.Year, _month.Month));
        var today = DateOnly.FromDateTime(DateTime.Today);

        for (var date = _month; date <= to; date = date.AddDays(1))
        {
            // Vergangene Tage werden nicht mehr bewarnt.
            if (date < today)
                continue;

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
                    $"{date:dd.MM.}: {warning.Message}",
                    warning.Severity));
            }

            foreach (var warning in DuplicateShiftWarnings.Find(date, _employeeAssignments.Values, GetEmployeeName))
            {
                _warningRows.Add(new WarningRow(
                    date,
                    warning.Shift,
                    warning.Message,
                    $"{date:dd.MM.}: {warning.Message}"));
            }

            foreach (var warning in StaffingWarnings.Find(
                         date,
                         DateOnly.FromDateTime(DateTime.Today),
                         shift1.EmployeeId,
                         GetKind(date, shift1.EmployeeId ?? ""),
                         shift2.EmployeeId,
                         GetKind(date, shift2.EmployeeId ?? "")))
            {
                _warningRows.Add(new WarningRow(
                    date,
                    warning.Shift,
                    warning.Message,
                    $"{date:dd.MM.}: {warning.Message}"));
            }
        }

        // Warnungen zuerst; die Sortierung ist stabil und erhält die Datumsreihenfolge.
        var ordered = _warningRows.OrderByDescending(item => item.Severity).ToList();
        _warningRows.Clear();
        foreach (var item in ordered)
            _warningRows.Add(item);

        var warnedDates = _warningRows.Where(item => item.Severity == RuleSeverity.Warning)
            .Select(item => item.Date).ToHashSet();
        var infoDates = _warningRows.Where(item => item.Severity == RuleSeverity.Info)
            .Select(item => item.Date).ToHashSet();
        foreach (var row in _scheduleRows)
        {
            row.HasWarning = warnedDates.Contains(row.Date);
            row.HasInfo = infoDates.Contains(row.Date);
            row.DateTip = BuildDateTip(row.Date);
            row.DateLevel = GetDateLevel(row.Date);
        }
        if (ScheduleGrid.ItemsSource is DataView view)
        {
            foreach (DataRowView row in view)
            {
                var parsed = DateOnly.TryParseExact(row["__Date"]?.ToString(), "yyyy-MM-dd", out var date);
                var warned = parsed && warnedDates.Contains(date);
                var info = parsed && infoDates.Contains(date);
                if ((bool)row["__Warn"] != warned)
                    row["__Warn"] = warned;
                if ((bool)row["__Info"] != info)
                    row["__Info"] = info;
                if (!parsed)
                    continue;
                row["__Tip"] = (object?)BuildDateTip(date) ?? DBNull.Value;
                row["__Level"] = GetDateLevel(date);
            }
        }

        var warningCount = _warningRows.Count(item => item.Severity == RuleSeverity.Warning);
        var infoCount = _warningRows.Count - warningCount;
        var count = _warningRows.Count;
        WarningList.ItemsSource = _warningRows;
        WarningBadge.Visibility = warningCount > 0 ? Visibility.Visible : Visibility.Collapsed;
        WarningBadgeText.Text = warningCount.ToString();
        WarningEmptyState.Visibility = count > 0 ? Visibility.Collapsed : Visibility.Visible;
        WarningPanelSubtitle.Text = count == 0
            ? $"{_month:MMMM yyyy}"
            : $"{warningCount} {(warningCount == 1 ? "Warnung" : "Warnungen")}, " +
              $"{infoCount} {(infoCount == 1 ? "Info" : "Infos")} in {_month:MMMM yyyy}";
        WarningSummaryText.Text = count == 0
            ? "Keine Warnungen"
            : string.Join("   ", new[]
            {
                warningCount > 0 ? $"⚠ {warningCount} Warnungen" : "Keine Warnungen",
                infoCount > 0 ? $"ⓘ {infoCount} Infos" : ""
            }.Where(text => text.Length > 0));
        UpdateHoursSummary();
    }

    private void UpdateHoursSummary()
    {
        var calculator = new HoursCalculator(_database.LoadSettings());
        var to = new DateOnly(_month.Year, _month.Month, DateTime.DaysInMonth(_month.Year, _month.Month));
        var days = new List<DailyHours>();
        for (var date = _month; date <= to; date = date.AddDays(1))
        {
            var shift1 = GetShift(date, ShiftType.Shift1);
            var shift2 = GetShift(date, ShiftType.Shift2);
            var resolved = new[]
            {
                _engine.Resolve(date, ShiftType.Shift1, shift1),
                _engine.Resolve(date, ShiftType.Shift2, shift2, shift1)
            };
            var assignments = _employeeAssignments.Values
                .Where(item => item.Date == date)
                .Select(item => new ShiftAssignment
                {
                    Date = date,
                    Shift = item.Shift ?? ShiftType.Shift1,
                    EmployeeId = item.EmployeeId,
                    Kind = item.Kind
                });
            days.Add(calculator.CalculateDay(
                date, assignments, resolved, _employees,
                HolidayBonusPolicy.IsBonusDay(date, _publicHolidayDates)));
        }

        var total = calculator.CalculatePeriod(days);
        var bonusText = HolidayBonusPolicy.Enabled ? $", Zuschlag {total.BonusHours:0.##} h" : "";
        HoursSummaryText.Text =
            $"Monatssumme: {total.TotalHours:0.##} h (gearbeitet {total.WorkedHours:0.##} h, Urlaub {total.VacationHours:0.##} h, Krank {total.SickHours:0.##} h{bonusText})";
    }

    private void ScheduleGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
    {
        var isTimeEdit = e.Column is DataGridTextColumn { Binding: Binding { Path.Path: "Shift1Time" or "Shift2Time" } };
        if (e.EditAction == DataGridEditAction.Commit && !isTimeEdit)
            MarkDirty();

        if (e.Row.Item is ScheduleRow row)
        {
            if (e.Column is DataGridTextColumn { Binding: Binding { Path.Path: "Shift1Time" or "Shift2Time" } timeBinding })
            {
                if (e.EditAction == DataGridEditAction.Commit && e.EditingElement is TextBox box)
                {
                    var shift = timeBinding.Path.Path == "Shift1Time" ? ShiftType.Shift1 : ShiftType.Shift2;
                    var text = box.Text;
                    // Neuaufbau erst nach Ende der Zellbearbeitung (DataGrid wirft sonst während EditItem).
                    Dispatcher.BeginInvoke(() => ApplyShiftViewTimeEdit(row.Date, shift, text),
                        System.Windows.Threading.DispatcherPriority.ContextIdle);
                }
                return;
            }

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
            "Blocked" => new EmployeeDayAssignment(date, employeeId, ShiftType.Shift1, AssignmentKind.Blocked),
            "Shift1" => new EmployeeDayAssignment(date, employeeId, ShiftType.Shift1, AssignmentKind.Work),
            "Shift2" => new EmployeeDayAssignment(date, employeeId, ShiftType.Shift2, AssignmentKind.Work),
            "Both" => new EmployeeDayAssignment(date, employeeId, ShiftType.Both, AssignmentKind.Work),
            _ => null
        };

        if (assignment is not null)
        {
            _employeeAssignments[(date, employeeId)] = assignment;
            OfferCounterShift(assignment);
        }
    }

    private readonly HashSet<DateOnly> _declinedMonthPresets = new();

    private bool OfferMonthPreset(EmployeeDayAssignment source)
    {
        if (_declinedMonthPresets.Contains(_month) ||
            !EmployeeDayAssignmentEditor.IsFirstWeekdayShiftOfMonth(_employeeAssignments.Values, source))
            return false;

        if (!ShowMonthPreset())
        {
            _declinedMonthPresets.Add(_month);
            return false;
        }

        return true;
    }

    // Öffnet den Autofill-Dialog und füllt alle Mo–Fr des angezeigten Monats; true, wenn angewendet.
    private bool ShowMonthPreset()
    {
        var candidates = _employees
            .Where(employee => employee.Active && EmployeeDayAssignmentEditor.IsFullTime(employee))
            .OrderBy(employee => employee.Order)
            .ThenBy(employee => employee.Name)
            .ToArray();
        if (candidates.Length < 2)
            return false;

        var dialog = new MonthPresetWindow(_month, candidates) { Owner = this };
        if (dialog.ShowDialog() != true || dialog.Employee1 is null || dialog.Employee2 is null)
            return false;

        var plan = EmployeeDayAssignmentEditor.PlanMonthPreset(
            _employeeAssignments.Values, _month.Year, _month.Month,
            dialog.Employee1.Id, dialog.Employee2.Id, overwriteShifts: true);
        if (plan.Replaced.Count > 0)
        {
            var answer = MessageBox.Show(this,
                $"Bestehende Einträge überschreiben?\n\n{plan.Replaced.Count} vorhandene Schicht(en) in diesem Monat würden ersetzt. " +
                "Urlaub, Krank und Blocker bleiben in jedem Fall erhalten.\n\nJa = überschreiben, Nein = vorhandene Schichten behalten.",
                "Monats Autofill", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (answer == MessageBoxResult.Cancel)
                return false;
            if (answer == MessageBoxResult.No)
                plan = EmployeeDayAssignmentEditor.PlanMonthPreset(
                    _employeeAssignments.Values, _month.Year, _month.Month,
                    dialog.Employee1.Id, dialog.Employee2.Id, overwriteShifts: false);
        }

        foreach (var assignment in plan.Replaced)
            _employeeAssignments.Remove((assignment.Date, assignment.EmployeeId!));
        foreach (var assignment in plan.Created)
            _employeeAssignments[(assignment.Date, assignment.EmployeeId!)] = assignment;
        MarkDirty();
        // Neuaufbau erst nach Ende der Zellbearbeitung, sonst wirft das DataGrid (Refresh während EditItem).
        Dispatcher.BeginInvoke(() =>
        {
            ScheduleGrid.CommitEdit(DataGridEditingUnit.Row, true);
            RebuildView();
        }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        return true;
    }

    private void MonthPreset_Click(object sender, RoutedEventArgs e)
    {
        ScheduleGrid.CommitEdit(DataGridEditingUnit.Cell, true);
        ShowMonthPreset();
    }

    private void OfferCounterShift(EmployeeDayAssignment source)
    {
        if (OfferMonthPreset(source))
            return;

        // "Beide" per Gegenschicht-Auswahl nur in der Schichten-Ansicht (Matrix hat eine eigene Beide-Option).
        var candidates = EmployeeDayAssignmentEditor.GetCounterShiftCandidates(
            _employeeAssignments.Values, _employees, source, allowSourceEmployee: !_isMatrixView);
        if (candidates.Count == 0)
            return;

        Employee? selected;
        if (candidates.Count == 1 && candidates[0].Id != source.EmployeeId)
        {
            selected = candidates[0];
        }
        else
        {
            var counterShift = source.Shift == ShiftType.Shift1 ? ShiftType.Shift2 : ShiftType.Shift1;
            var dialog = new CounterShiftWindow(source.Date, counterShift, candidates, source.EmployeeId) { Owner = this };
            if (dialog.ShowDialog() != true)
                return;
            selected = dialog.Selected;
        }

        if (selected is null)
            return;

        var counter = EmployeeDayAssignmentEditor.CreateCounterShift(source, selected);
        _employeeAssignments[(counter.Date, counter.EmployeeId!)] = counter;
        MarkDirty();
        // Neuaufbau erst nach Ende der Zellbearbeitung, sonst wirft das DataGrid (Refresh während EditItem).
        Dispatcher.BeginInvoke(() =>
        {
            ScheduleGrid.CommitEdit(DataGridEditingUnit.Row, true);
            RebuildView();
        }, System.Windows.Threading.DispatcherPriority.ContextIdle);
    }

    private void ApplyRowAssignments(ScheduleRow row)
    {
        var changed = new[] { ShiftType.Shift1, ShiftType.Shift2 }
            .Where(shift => GetWorkEmployeeId(row.Date, shift) !=
                            (shift == ShiftType.Shift1 ? row.Shift1Employee : row.Shift2Employee))
            .ToArray();
        foreach (var key in _employeeAssignments
                     .Where(item => item.Key.Date == row.Date && item.Value.Shift == ShiftType.Both)
                     .Select(item => item.Key)
                     .ToArray())
            _employeeAssignments.Remove(key);

        // Derselbe Mitarbeiter in Schicht 1 und 2 entspricht "Beide".
        if (!string.IsNullOrWhiteSpace(row.Shift1Employee) &&
            row.Shift1Employee == row.Shift2Employee)
        {
            ApplyShiftAssignment(row.Date, ShiftType.Shift1, "");
            ApplyShiftAssignment(row.Date, ShiftType.Shift2, "");
            _employeeAssignments[(row.Date, row.Shift1Employee)] =
                new EmployeeDayAssignment(row.Date, row.Shift1Employee, ShiftType.Both, AssignmentKind.Work);
        }
        else
        {
            ApplyShiftAssignment(row.Date, ShiftType.Shift1, row.Shift1Employee);
            ApplyShiftAssignment(row.Date, ShiftType.Shift2, row.Shift2Employee);
        }
        foreach (var assignment in _employeeAssignments.Values
                     .Where(a => a.Date == row.Date && a.Kind == AssignmentKind.Work &&
                                 a.Shift is { } shift && changed.Contains(shift))
                     .ToArray())
            OfferCounterShift(assignment);
        RefreshWarnings();
    }

    // Ersetzt nur Arbeitsschichten des Slots; Urlaub/Krank/Blocker bleiben erhalten.
    private void ApplyShiftAssignment(DateOnly date, ShiftType shift, string employeeId)
    {
        foreach (var key in _employeeAssignments
                     .Where(item => item.Key.Date == date &&
                                    item.Value.Kind == AssignmentKind.Work &&
                                    item.Value.Shift == shift)
                     .Select(item => item.Key)
                     .ToArray())
            _employeeAssignments.Remove(key);

        if (!string.IsNullOrWhiteSpace(employeeId))
        {
            _employeeAssignments[(date, employeeId)] =
                new EmployeeDayAssignment(date, employeeId, shift, AssignmentKind.Work);
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        ScheduleGrid.CommitEdit(DataGridEditingUnit.Cell, true);
        var from = _month;
        var to = new DateOnly(_month.Year, _month.Month, DateTime.DaysInMonth(_month.Year, _month.Month));
        LogAssignmentChanges(_database.LoadEmployeeDayAssignments(from, to), _employeeAssignments.Values, from, to);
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
        OfferMonthCopy();
    }

    private void NextMonth_Click(object sender, RoutedEventArgs e)
    {
        _month = _month.AddMonths(1);
        LoadMonth();
        OfferMonthCopy();
    }

    private readonly HashSet<DateOnly> _declinedMonthCopies = new();

    private void MonthCopy_Click(object sender, RoutedEventArgs e)
    {
        ScheduleGrid.CommitEdit(DataGridEditingUnit.Cell, true);
        if (!HasMonthCopySource())
            MessageBox.Show(this, "Es gibt keinen früheren Monat mit Schichten.", "Schichten kopieren",
                MessageBoxButton.OK, MessageBoxImage.Information);
        else
            ShowMonthCopy();
    }

    private bool HasMonthCopySource()
        => _database.LoadMonthsWithAssignments().Any(month => month < _month);

    // Automatisches Angebot nur für Monate ohne jeden Eintrag; nach Ablehnung nicht erneut in dieser Sitzung.
    private void OfferMonthCopy()
    {
        if (_employeeAssignments.Count > 0 || _declinedMonthCopies.Contains(_month))
            return;
        if (!ShowMonthCopy())
            _declinedMonthCopies.Add(_month);
    }

    // false, wenn abgebrochen oder keine Quelle vorhanden.
    private bool ShowMonthCopy()
    {
        var sources = _database.LoadMonthsWithAssignments().Where(month => month < _month).OrderByDescending(month => month).ToArray();
        var preselected = MonthCopyPlanner.FindDefaultSource(_month, sources);
        if (preselected is null)
            return false;

        var dialog = new MonthCopyWindow(_month, sources, preselected.Value) { Owner = this };
        if (dialog.ShowDialog() != true || dialog.SourceMonth is not { } source)
            return false;

        var sourceEnd = source.AddMonths(1).AddDays(-1);
        var activeIds = _employees.Where(employee => employee.Active).Select(employee => employee.Id).ToHashSet();
        var plan = MonthCopyPlanner.PlanCopy(
            _database.LoadEmployeeDayAssignments(source, sourceEnd), source, _month, _employeeAssignments.Values, activeIds);
        foreach (var assignment in plan)
            _employeeAssignments[(assignment.Date, assignment.EmployeeId!)] = assignment;
        if (plan.Count > 0)
            MarkDirty();
        RebuildView();
        StatusText.Text = $"{plan.Count} Schicht(en) aus {source:MMMM yyyy} übernommen (noch nicht gespeichert).";
        return true;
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
        var oldSettings = _database.LoadSettings();
        var periods = _database.LoadSchoolCinemaPeriods();
        var dialog = new SettingsWindow(_database)
        {
            Owner = this
        };
        if (dialog.ShowDialog() != true)
            return;

        var newSettings = _database.LoadSettings();
        // Betrachtet wird ab dem laufenden Monat; Vergangenheit bleibt unberührt.
        var from = new DateOnly(DateTime.Today.Year, DateTime.Today.Month, 1);
        var last = _database.LoadShifts(from, null).Select(item => item.Date).DefaultIfEmpty(from).Max();
        var to = new DateOnly(Math.Max(last.Year, from.Year), 12, 31);
        if (!ReconcileShiftTimes(
                "Die Einstellungen haben Schichtzeiten verändert.",
                new ShiftPlanEngine(oldSettings, periods),
                new ShiftPlanEngine(newSettings, periods),
                from,
                to))
        {
            _database.SaveSettings(oldSettings);
            LoadMonth();
            return;
        }

        LogSettingChange("Schicht 1 Beginn", oldSettings.Shift1Start, newSettings.Shift1Start);
        LogSettingChange("Schicht 1 Ende", oldSettings.Shift1End, newSettings.Shift1End);
        LogSettingChange("Schicht 2 Beginn", oldSettings.Shift2Start, newSettings.Shift2Start);
        LogSettingChange("Schicht 2 Ende", oldSettings.Shift2End, newSettings.Shift2End);
        LogSettingChange("Schicht 2 Ende Fr/Sa", oldSettings.FridaySaturdayShift2End, newSettings.FridaySaturdayShift2End);
        LogSettingChange("Schicht 1 Beginn Schulkinowoche", oldSettings.SchoolCinemaShift1Start, newSettings.SchoolCinemaShift1Start);
        LoadMonth();
    }

    private void LogSettingChange(string name, TimeSpan oldValue, TimeSpan newValue)
    {
        if (oldValue != newValue)
            _database.SaveChangeLog($"Einstellung {name}", oldValue.ToString(@"hh\:mm"),
                newValue.ToString(@"hh\:mm"), "manuell", "Nutzer");
    }

    // Zeigt betroffene Zeiten und wendet die Entscheidung an; false = Abbrechen (Aufrufer stellt alte Werte wieder her).
    private bool ReconcileShiftTimes(
        string reason,
        ShiftPlanEngine oldEngine,
        ShiftPlanEngine newEngine,
        DateOnly from,
        DateOnly to)
    {
        var changes = ShiftTimeReconciliation.FindChanges(oldEngine, GetShift, newEngine, GetShift, from, to);
        if (changes.Count == 0)
            return true;

        var dialog = new TimeReconcileWindow(reason, changes) { Owner = this };
        dialog.ShowDialog();
        switch (dialog.Decision)
        {
            case TimeReconcileDecision.ApplyAutomatically:
                foreach (var change in changes)
                    _database.SaveChangeLog(
                        $"{change.Date:dd.MM.yyyy} {(change.Shift == ShiftType.Shift1 ? "Schicht 1" : "Schicht 2")} {(change.Boundary == ShiftBoundary.Start ? "Beginn" : "Ende")}",
                        change.OldTime.ToString(@"hh\:mm"), change.NewTime.ToString(@"hh\:mm"),
                        "automatisch", "Regel/Einstellung");
                return true;
            case TimeReconcileDecision.KeepManual:
                var fixedShifts = ShiftTimeReconciliation.KeepOldTimes(changes, GetOrCreateShift);
                foreach (var shift in fixedShifts)
                    _database.SaveShift(shift);
                foreach (var change in changes)
                    _database.SaveChangeLog(
                        $"{change.Date:dd.MM.yyyy} {(change.Shift == ShiftType.Shift1 ? "Schicht 1" : "Schicht 2")} {(change.Boundary == ShiftBoundary.Start ? "Beginn" : "Ende")}",
                        change.NewTime.ToString(@"hh\:mm"), change.OldTime.ToString(@"hh\:mm"),
                        "manuell", "Nutzer");
                return true;
            default:
                return false;
        }
    }

    private ShiftAssignment GetOrCreateShift(DateOnly date, ShiftType shift)
    {
        if (!_shiftAssignments.TryGetValue((date, shift), out var assignment))
        {
            assignment = new ShiftAssignment { Date = date, Shift = shift };
            _shiftAssignments[(date, shift)] = assignment;
        }
        return assignment;
    }

    private void RebuildView()
    {
        _latestChanges = CellChangeInfo.LatestByDate(_database.LoadChangeLog(5000));
        if (_isMatrixView)
            BuildMatrixView();
        else
            BuildShiftView();
        RefreshWarnings();
    }

    private string DescribeAssignment(IEnumerable<EmployeeDayAssignment> items, DateOnly date, ShiftType shift)
    {
        var parts = items
            .Where(item => item.Date == date && item.Shift.Covers(shift) && item.EmployeeId is not null)
            .Select(item =>
            {
                var name = _employees.FirstOrDefault(employee => employee.Id == item.EmployeeId)?.Name ?? item.EmployeeId;
                var kind = item.Kind switch
                {
                    AssignmentKind.Vacation => "Urlaub",
                    AssignmentKind.Sick => "Krank",
                    AssignmentKind.Blocked => "Blocker",
                    _ => "Arbeitszeit"
                };
                return $"{name} ({kind})";
            });
        return string.Join(", ", parts);
    }

    private void LogAssignmentChanges(
        IEnumerable<EmployeeDayAssignment> before,
        IEnumerable<EmployeeDayAssignment> after,
        DateOnly from,
        DateOnly to)
    {
        var oldItems = before.ToList();
        var newItems = after.Where(item => item.Date >= from && item.Date <= to).ToList();
        for (var date = from; date <= to; date = date.AddDays(1))
        {
            foreach (var shift in new[] { ShiftType.Shift1, ShiftType.Shift2 })
            {
                var oldText = DescribeAssignment(oldItems, date, shift);
                var newText = DescribeAssignment(newItems, date, shift);
                if (oldText != newText)
                    _database.SaveChangeLog(
                        $"{date:dd.MM.yyyy} {(shift == ShiftType.Shift1 ? "Schicht 1" : "Schicht 2")}",
                        oldText, newText, "manuell", "Nutzer");
            }
        }
    }

    private void ShiftTime_Click(object sender, RoutedEventArgs e)
    {
        ScheduleGrid.CommitEdit(DataGridEditingUnit.Cell, true);
        if (GetSelectedDate() is not { } date)
        {
            MessageBox.Show("Bitte zuerst einen Tag im Plan auswählen.", "Schichtzeiten",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var shift1 = GetShift(date, ShiftType.Shift1);
        var shift2 = GetShift(date, ShiftType.Shift2);
        var automatic1 = _engine.Resolve(date, ShiftType.Shift1, new ShiftAssignment { Date = date, Shift = ShiftType.Shift1 });
        var automatic2 = _engine.Resolve(date, ShiftType.Shift2, new ShiftAssignment { Date = date, Shift = ShiftType.Shift2 });
        var dialog = new ShiftTimeWindow(date, shift1, shift2, automatic1, automatic2, _engine) { Owner = this };
        if (dialog.ShowDialog() != true)
            return;

        ApplyShiftTimeChange(date, () =>
        {
            ShiftTimeOverrides.SetTimes(GetOrCreateShift(date, ShiftType.Shift1), dialog.Shift1.Start, dialog.Shift1.End);
            ShiftTimeOverrides.SetTimes(GetOrCreateShift(date, ShiftType.Shift2), dialog.Shift2.Start, dialog.Shift2.End);
        });
    }

    // Wendet eine Zeitänderung an, protokolliert geänderte Grenzen, speichert beide Schicht-Slots und baut die Ansicht neu auf.
    private void ApplyShiftTimeChange(DateOnly date, Action change)
    {
        var shift1 = GetShift(date, ShiftType.Shift1);
        var oldResolved1 = _engine.Resolve(date, ShiftType.Shift1, shift1);
        var oldResolved2 = _engine.Resolve(date, ShiftType.Shift2, GetShift(date, ShiftType.Shift2), shift1);
        change();
        var newShift1 = GetShift(date, ShiftType.Shift1);
        var newResolved1 = _engine.Resolve(date, ShiftType.Shift1, newShift1);
        var newResolved2 = _engine.Resolve(date, ShiftType.Shift2, GetShift(date, ShiftType.Shift2), newShift1);

        // Beginn Schicht 2 ohne manuelle Zeit wird aus dem Ende von Schicht 1 abgeleitet.
        var shift2StartDerived = GetShift(date, ShiftType.Shift2) is not { StartIsManual: true };
        foreach (var (label, oldValue, newValue, derived) in new[]
                 {
                     ("Schicht 1 Beginn", oldResolved1.Start, newResolved1.Start, false),
                     ("Schicht 1 Ende", oldResolved1.End, newResolved1.End, false),
                     ("Schicht 2 Beginn", oldResolved2.Start, newResolved2.Start, shift2StartDerived),
                     ("Schicht 2 Ende", oldResolved2.End, newResolved2.End, false)
                 })
        {
            if (oldValue != newValue)
                _database.SaveChangeLog($"{date:dd.MM.yyyy} {label}", oldValue.ToString(@"hh\:mm"),
                    newValue.ToString(@"hh\:mm"), derived ? "automatisch" : "manuell",
                    derived ? "Regel" : "Nutzer");
        }

        _database.SaveShift(GetShift(date, ShiftType.Shift1));
        _database.SaveShift(GetShift(date, ShiftType.Shift2));
        RebuildView();
    }

    // Schichten-Ansicht: Zeit-Zelle "HH:mm-HH:mm" bearbeitet; leer = Standardzeiten.
    private void ApplyShiftViewTimeEdit(DateOnly date, ShiftType shift, string text)
    {
        var span = ShiftTimeOverrides.Describe(_engine, date, shift, GetShift);
        if (!ShiftTimeOverrides.TryParseRange(text, span, out var start, out var end))
        {
            MessageBox.Show(this, "Bitte die Zeit als HH:mm-HH:mm eingeben (leer = Standardzeit).", "Schichtzeit",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            RebuildView();
            return;
        }

        ApplyShiftTimeChange(date, () =>
            ShiftTimeOverrides.Apply(shift, date, span, start ?? span.AutoStart, end ?? span.AutoEnd, GetOrCreateShift));
    }

    private void SchoolCinema_Click(object sender, RoutedEventArgs e)
    {
        var oldPeriods = _database.LoadSchoolCinemaPeriods();
        var dialog = new SchoolCinemaWindow(oldPeriods) { Owner = this };
        if (dialog.ShowDialog() != true)
            return;

        var newPeriods = dialog.Result;
        if (oldPeriods.OrderBy(p => p.From).SequenceEqual(newPeriods.OrderBy(p => p.From)))
            return;

        ReplaceSchoolCinemaPeriods(oldPeriods, newPeriods);
        var settings = _database.LoadSettings();
        var all = oldPeriods.Concat(newPeriods).ToList();
        if (!ReconcileShiftTimes(
                "Die Schulkinowochen wurden geändert.",
                new ShiftPlanEngine(settings, oldPeriods),
                new ShiftPlanEngine(settings, newPeriods),
                all.Min(p => p.From),
                all.Max(p => p.To)))
        {
            ReplaceSchoolCinemaPeriods(newPeriods, oldPeriods);
            return;
        }

        string Format(IEnumerable<SchoolCinemaPeriod> items) =>
            string.Join("; ", items.OrderBy(p => p.From).Select(p => $"{p.From:dd.MM.yyyy}–{p.To:dd.MM.yyyy}"));
        _database.SaveChangeLog("Schulkinowochen", Format(oldPeriods), Format(newPeriods), "manuell", "Nutzer");
        LoadMonth();
    }

    private void ReplaceSchoolCinemaPeriods(
        IEnumerable<SchoolCinemaPeriod> current,
        IEnumerable<SchoolCinemaPeriod> replacement)
    {
        foreach (var period in current)
            _database.DeleteSchoolCinemaPeriod(period.From, period.To);
        foreach (var period in replacement)
            _database.AddSchoolCinemaPeriod("Schulkinowoche", period.From, period.To);
    }

    private void Holidays_Click(object sender, RoutedEventArgs e)
    {
        new HolidayWindow(_database) { Owner = this }.ShowDialog();
        LoadMonth();
    }

    private void ChangeLog_Click(object sender, RoutedEventArgs e)
        => new ChangeLogWindow(_database.LoadChangeLog()) { Owner = this }.ShowDialog();

    private void ChooseDatabaseFolder_Click(object sender, RoutedEventArgs e)
    {
        var path = GetDatabasePath();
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

    private void EventImport_Click(object sender, RoutedEventArgs e) => RunEventImport(interactive: true);

    private void RunEventImport(bool interactive)
    {
        var importer = new SpecialEventImporter(_database);
        var sourcePath = importer.GetSourcePath();
        if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
        {
            if (!interactive)
                return;
            var dialog = new OpenFileDialog
            {
                Title = "Veranstaltungs-Arbeitsmappe auswählen",
                Filter = "Excel-Arbeitsmappen|*.xlsm;*.xlsx",
                FileName = sourcePath ?? ""
            };
            if (dialog.ShowDialog() != true)
                return;
            sourcePath = dialog.FileName;
        }

        if (interactive &&
            MessageBox.Show(
                "Bitte die Quelldatei in Excel schließen und danach mit OK importieren.\n" +
                "Bleibt sie geöffnet, wird der zuletzt gespeicherte Stand gelesen.",
                "Sonderveranstaltungen",
                MessageBoxButton.OKCancel,
                MessageBoxImage.Information) != MessageBoxResult.OK)
            return;

        var tempCopy = Path.Combine(Path.GetTempPath(), $"dienstplan-events-{Guid.NewGuid():N}{Path.GetExtension(sourcePath)}");
        try
        {
            using (var source = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var target = File.Create(tempCopy))
                source.CopyTo(target);

            var result = importer.Import(tempCopy);
            importer.SetSourcePath(sourcePath);
            var fieldConflicts = result.FieldConflicts;
            var changedEvents = result.ChangedEvents.ToList();

            if (result.UnclearRows.Count > 0)
            {
                var unclearWindow = new UnclearDatesWindow(result.UnclearRows) { Owner = this };
                if (unclearWindow.ShowDialog() == true && unclearWindow.Overrides.Count > 0)
                {
                    importer.SaveDateOverrides(unclearWindow.Overrides);
                    result = importer.Import(tempCopy);
                    changedEvents.AddRange(result.ChangedEvents);
                }
            }

            if (fieldConflicts.Count > 0)
            {
                var known = _database.LoadSpecialEvents();
                var rows = fieldConflicts.Select(c =>
                {
                    var item = known.FirstOrDefault(k => k.SourceKey == c.SourceKey && k.PresentationIndex == c.PresentationIndex);
                    var label = item is null ? c.SourceKey : $"{item.Date:dd.MM.yyyy} {item.Kind}";
                    return (c, label);
                });
                var conflictWindow = new EventConflictWindow(rows) { Owner = this };
                if (conflictWindow.ShowDialog() == true)
                    importer.ApplyNewSourceValues(conflictWindow.AcceptedNewValues);
            }

            var missingTimes = _database.LoadSpecialEvents(DateOnly.FromDateTime(DateTime.Today), null)
                .Where(item => item.StartTime is null)
                .ToList();
            if (missingTimes.Count > 0)
            {
                var timeWindow = new MissingTimeWindow(missingTimes) { Owner = this };
                if (timeWindow.ShowDialog() == true)
                    foreach (var item in timeWindow.Completed)
                    {
                        _database.SaveSpecialEvent(item);
                        _database.SaveChangeLog(
                            $"{item.Date:dd.MM.yyyy} {item.Kind} {item.Cinema} · Uhrzeit",
                            "fehlt", item.StartTime?.ToString(@"hh\:mm") ?? "", "manuell", "Nutzer");
                        changedEvents.Add(item);
                    }
            }

            EventAssignmentLog.Write(_database, changedEvents);
            LoadMonth();
            if (interactive)
                MessageBox.Show(
                    $"{result.ImportedCount} Veranstaltungen importiert.",
                    "Sonderveranstaltungen",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Sonderveranstaltungen", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            if (File.Exists(tempCopy))
                File.Delete(tempCopy);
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
            _database.SaveChangeLog(
                $"{dialog.Result.Date:dd.MM.yyyy} {dialog.Result.Kind} {dialog.Result.Cinema}",
                "", "Veranstaltung manuell angelegt", "manuell", "Nutzer");
            EventAssignmentLog.Write(_database, new[] { dialog.Result });
            LoadMonth();
        }
    }

    private void ExportExcel_Click(object sender, RoutedEventArgs e)
    {
        var periodDialog = new ExportPeriodWindow(DateOnly.FromDateTime(DateTime.Today)) { Owner = this };
        if (periodDialog.ShowDialog() != true || periodDialog.Result is not { } period)
            return;

        var dialog = new SaveFileDialog
        {
            Title = "Dienstplan als Excel exportieren",
            Filter = "Excel-Arbeitsmappe|*.xlsx",
            FileName = $"Dienstplan_{period.From:yyyy_MM}-{period.To:yyyy_MM}.xlsx"
        };
        if (dialog.ShowDialog() != true)
            return;

        try
        {
            var template = Path.Combine(AppContext.BaseDirectory, "Dienstplan_Template_Makros_Repariert.xlsm");
            if (!File.Exists(template))
            {
                template = Path.Combine(
                    Directory.GetParent(AppContext.BaseDirectory)?.Parent?.Parent?.Parent?.FullName ?? "",
                    "Dienstplan_Template_Makros_Repariert.xlsm");
            }
            var result = new ExcelExporter(_database).Export(
                period.From,
                period.To,
                dialog.FileName,
                File.Exists(template) ? template : null);
            MessageBox.Show(
                $"Export erstellt:\n{result.OutputPath}",
                "Excel-Export",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            CreateOutlookDraft(result);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Excel-Export", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void CreateOutlookDraft(ExcelExportResult result)
    {
        if (MessageBox.Show(
                "Outlook-Entwurf mit dem Export als Anhang erstellen? Die E-Mail wird nicht gesendet.",
                "Outlook-Entwurf",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        try
        {
            var draft = OutlookDraftBuilder.Build(
                _database.LoadEmployees(),
                _database.LoadSpecialEvents(result.From, result.To),
                _database.LoadSettings().OutlookCcRecipients,
                result.From,
                result.To,
                DateOnly.FromDateTime(DateTime.Today));
            if (draft.EmployeesWithoutEmail.Count > 0)
                MessageBox.Show(
                    "Ohne gültige E-Mail-Adresse (nicht in „An“):\n" + string.Join("\n", draft.EmployeesWithoutEmail),
                    "Outlook-Entwurf",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            OutlookDraftService.CreateDraft(draft, result.OutputPath);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Outlook-Entwurf", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}

public sealed class ScheduleRow : INotifyPropertyChanged
{
    public DateOnly Date { get; set; }
    public string Weekday { get; set; } = "";
    public string DayText { get; set; } = "";
    public bool IsWeekend { get; set; }
    public bool IsToday { get; set; }
    public bool IsHoliday { get; set; }
    public bool HasEvents { get; set; }
    public string? DateTip
    {
        get => _dateTip;
        set
        {
            if (_dateTip == value)
                return;
            _dateTip = value;
            OnPropertyChanged();
        }
    }

    private string? _dateTip;
    private string _dateLevel = "";
    public string DateLevel
    {
        get => _dateLevel;
        set
        {
            if (_dateLevel == value)
                return;
            _dateLevel = value;
            OnPropertyChanged();
        }
    }
    public string Hints { get; set; } = "";

    public bool HasInfo
    {
        get => _hasInfo;
        set
        {
            if (_hasInfo == value)
                return;
            _hasInfo = value;
            OnPropertyChanged();
        }
    }

    private bool _hasInfo;
    private bool _hasWarning;
    public bool HasWarning
    {
        get => _hasWarning;
        set
        {
            if (_hasWarning == value)
                return;
            _hasWarning = value;
            OnPropertyChanged();
        }
    }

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

    public string Shift1Time { get; set; } = "";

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

    public string Shift2Time { get; set; } = "";

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([System.Runtime.CompilerServices.CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed record EmployeeChoice(string Id, string Name)
{
    public override string ToString() => Name;
}

public sealed record MatrixChoice(string Value, string Name)
{
    public override string ToString() => Name;
}

public sealed record WarningRow(
    DateOnly Date,
    ShiftType? Shift,
    string Message,
    string DateText,
    RuleSeverity Severity = RuleSeverity.Warning);

internal sealed class NonEmptyStringConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
        !string.IsNullOrEmpty(value as string);

    public object ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
        throw new NotSupportedException();
}
