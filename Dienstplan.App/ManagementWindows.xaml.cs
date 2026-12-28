using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Dienstplan.Core;

namespace Dienstplan.App;

public static class DialogStyle
{
    public static void Apply(Window window)
    {
        window.Background = (Brush)Application.Current.FindResource("CanvasBrush");
        window.FontFamily = new FontFamily("Segoe UI");
        window.FontSize = 13;
        window.UseLayoutRounding = true;
    }

    public static UIElement Header(string title, string subtitle)
    {
        var header = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        header.Children.Add(new TextBlock { Text = title, FontSize = 20, FontWeight = FontWeights.SemiBold });
        header.Children.Add(new TextBlock
        {
            Text = subtitle,
            Style = (Style)Application.Current.FindResource("Caption"),
            Margin = new Thickness(0, 2, 0, 0)
        });
        return header;
    }
}

public sealed class EmployeeManagerWindow : Window
{
    private readonly AppDatabase _database;
    private readonly ObservableCollection<EmployeeEditRow> _rows = new();
    private readonly DataGrid _grid = new()
    {
        AutoGenerateColumns = false,
        CanUserAddRows = false,
        CanUserDeleteRows = false
    };

    public EmployeeManagerWindow(AppDatabase database)
    {
        _database = database;
        Title = "Mitarbeitende";
        Width = 820;
        Height = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.CanResize;
        DialogStyle.Apply(this);
        BuildLayout();
        Load();
    }

    private void BuildLayout()
    {
        DataGridComboBehavior.Attach(_grid);
        _grid.Columns.Add(new DataGridTextColumn
        {
            Header = "ID",
            Binding = new System.Windows.Data.Binding(nameof(EmployeeEditRow.Id)),
            IsReadOnly = true,
            Width = 90
        });
        _grid.Columns.Add(new DataGridTextColumn
        {
            Header = "Name",
            Binding = new System.Windows.Data.Binding(nameof(EmployeeEditRow.Name))
        });
        _grid.Columns.Add(new DataGridComboBoxColumn
        {
            Header = "Rolle",
            ItemsSource = new[] { "Vollzeit", "Aushilfe" },
            SelectedItemBinding = new System.Windows.Data.Binding(nameof(EmployeeEditRow.Role)),
            ElementStyle = (Style)FindResource("CellCombo"),
            EditingElementStyle = (Style)FindResource("CellCombo")
        });
        _grid.Columns.Add(new DataGridTextColumn
        {
            Header = "Reihenfolge",
            Binding = new System.Windows.Data.Binding(nameof(EmployeeEditRow.Order))
        });
        _grid.Columns.Add(new DataGridTextColumn
        {
            Header = "E-Mail",
            Binding = new System.Windows.Data.Binding(nameof(EmployeeEditRow.Email))
        });
        _grid.Columns.Add(new DataGridTemplateColumn
        {
            Header = "",
            CellTemplate = BuildDeleteTemplate()
        });

        var panel = new DockPanel { Margin = new Thickness(24, 20, 24, 20) };
        var header = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        DockPanel.SetDock(header, Dock.Top);
        header.Children.Add(new TextBlock { Text = "Mitarbeitende", FontSize = 20, FontWeight = FontWeights.SemiBold });
        header.Children.Add(new TextBlock
        {
            Text = "Mit „Neuer Mitarbeiter“ eine Zeile ergänzen; Name ist Pflicht und muss eindeutig sein.",
            Style = (Style)FindResource("Caption"),
            Margin = new Thickness(0, 2, 0, 0)
        });
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 16, 0, 0)
        };
        DockPanel.SetDock(buttons, Dock.Bottom);
        var add = new Button { Content = "Neuer Mitarbeiter", Margin = new Thickness(0, 0, 8, 0) };
        add.Click += Add_Click;
        var cancel = new Button { Content = "Abbrechen", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
        var save = new Button { Content = "Speichern", IsDefault = true, Style = (Style)FindResource("AccentButton") };
        save.Click += Save_Click;
        buttons.Children.Add(add);
        buttons.Children.Add(cancel);
        buttons.Children.Add(save);
        panel.Children.Add(header);
        panel.Children.Add(buttons);
        panel.Children.Add(new Border
        {
            Style = (Style)FindResource("Card"),
            Padding = new Thickness(0),
            ClipToBounds = true,
            Child = _grid
        });
        _grid.ItemsSource = _rows;
        Content = panel;
    }

    private DataTemplate BuildDeleteTemplate()
    {
        var template = new DataTemplate();
        var factory = new FrameworkElementFactory(typeof(Button));
        factory.SetValue(ContentControl.ContentProperty, "Löschen");
        factory.SetValue(FrameworkElement.StyleProperty, Application.Current.FindResource("GhostButton"));
        factory.SetValue(Control.ForegroundProperty, Application.Current.FindResource("DangerBrush"));
        factory.SetValue(FrameworkElement.MinHeightProperty, 28.0);
        factory.SetValue(Control.PaddingProperty, new Thickness(10, 2, 10, 2));
        factory.SetBinding(Button.TagProperty, new System.Windows.Data.Binding("."));
        factory.AddHandler(Button.ClickEvent, new RoutedEventHandler(Delete_Click));
        template.VisualTree = factory;
        return template;
    }

    private void Load()
    {
        _rows.Clear();
        foreach (var employee in _database.LoadEmployees())
            _rows.Add(new EmployeeEditRow(
                employee.Id,
                employee.Name,
                employee.Role,
                employee.Order,
                employee.Email,
                employee.Active));
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not EmployeeEditRow row)
            return;
        if (MessageBox.Show(
                $"Mitarbeiter „{row.Name}“ löschen?",
                "Mitarbeiter löschen",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) == MessageBoxResult.Yes)
        {
            if (!string.IsNullOrWhiteSpace(row.Id))
                _database.DeleteEmployee(row.Id, DateOnly.FromDateTime(DateTime.Today));
            _rows.Remove(row);
        }
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        _grid.CommitEdit(DataGridEditingUnit.Row, true);
        var order = _rows.Select(item => item.Order).DefaultIfEmpty(0).Max() + 1;
        var row = new EmployeeEditRow("", "", "Vollzeit", order, "", true);
        _rows.Add(row);
        _grid.SelectedItem = row;
        _grid.CurrentCell = new DataGridCellInfo(row, _grid.Columns[1]);
        _grid.ScrollIntoView(row);
        _grid.Focus();
        _grid.BeginEdit();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!_grid.CommitEdit(DataGridEditingUnit.Row, true))
            return;

        var errors = EmployeeValidator.Validate(_rows
            .Select(row => new Employee(row.Id, row.Name, row.Active, row.Role, row.Order, row.Email))
            .ToArray());
        if (errors.Count > 0)
        {
            MessageBox.Show(string.Join(Environment.NewLine, errors), "Mitarbeitende",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        foreach (var row in _rows)
        {
            var savedId = _database.SaveEmployee(new Employee(
                row.Id,
                row.Name.Trim(),
                row.Active,
                row.Role == "Aushilfe" ? "Aushilfe" : "Vollzeit",
                row.Order,
                row.Email));
            row.Id = savedId;
        }
        DialogResult = true;
    }
}

public sealed class EmployeeEditRow : INotifyPropertyChanged
{
    public EmployeeEditRow(
        string id,
        string name,
        string role,
        int order,
        string email,
        bool active)
    {
        Id = id;
        Name = name;
        Role = role == "Aushilfe" ? "Aushilfe" : "Vollzeit";
        Order = order;
        Email = email;
        Active = active;
    }

    private string _id = "";
    private string _name = "";
    private string _role = "Vollzeit";
    private int _order;
    private string _email = "";
    private bool _active;

    public string Id
    {
        get => _id;
        set { _id = value; OnPropertyChanged(); }
    }
    public string Name
    {
        get => _name;
        set { _name = value; OnPropertyChanged(); }
    }
    public string Role
    {
        get => _role;
        set { _role = value; OnPropertyChanged(); }
    }
    public int Order
    {
        get => _order;
        set { _order = value; OnPropertyChanged(); }
    }
    public string Email
    {
        get => _email;
        set { _email = value; OnPropertyChanged(); }
    }
    public bool Active
    {
        get => _active;
        set { _active = value; OnPropertyChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([System.Runtime.CompilerServices.CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class SettingsWindow : Window
{
    private readonly AppDatabase _database;
    private readonly TextBox _shift1Start = new();
    private readonly TextBox _shift1End = new();
    private readonly TextBox _shift2Start = new();
    private readonly TextBox _shift2End = new();
    private readonly TextBox _fridayEnd = new();
    private readonly TextBox _schoolStart = new();
    private readonly TextBox _warningThreshold = new();
    private readonly TextBox _vacationHours = new();
    private readonly TextBox _sickHours = new();
    private readonly TextBox _outlookCc = new();

    public SettingsWindow(AppDatabase database)
    {
        _database = database;
        Title = "Einstellungen";
        Width = 480;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        DialogStyle.Apply(this);
        BuildLayout();
        Load();
        // Laut Regel liegt der Beginn von Schicht 2 30 Minuten vor dem Ende von Schicht 1; Änderung sofort im Feld anzeigen.
        _shift1End.TextChanged += (_, _) =>
        {
            if (TryTime(_shift1End, out var end))
            {
                var start = end - TimeSpan.FromMinutes(30);
                if (start < TimeSpan.Zero)
                    start += TimeSpan.FromHours(24);
                _shift2Start.Text = start.ToString(@"hh\:mm");
            }
        };
    }

    private void BuildLayout()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });

        var rows = new[]
        {
            ("Beginn Schicht 1", _shift1Start),
            ("Ende Schicht 1", _shift1End),
            ("Beginn Schicht 2", _shift2Start),
            ("Ende Schicht 2", _shift2End),
            ("Ende Schicht 2 Fr/Sa", _fridayEnd),
            ("Schicht 1 Beginn Schulkinowoche", _schoolStart),
            ("Warngrenze (Minuten)", _warningThreshold),
            ("Gutschrift Urlaub (Stunden)", _vacationHours),
            ("Gutschrift Krank (Stunden)", _sickHours),
            ("Outlook Cc (HR u. a., mit ; getrennt)", _outlookCc)
        };
        for (var index = 0; index < rows.Length; index++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var label = new TextBlock
            {
                Text = rows[index].Item1,
                Margin = new Thickness(0, 6, 12, 6),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetRow(label, index);
            grid.Children.Add(label);
            rows[index].Item2.Margin = new Thickness(0, 6, 0, 6);
            rows[index].Item2.HorizontalContentAlignment = HorizontalAlignment.Center;
            Grid.SetRow(rows[index].Item2, index);
            Grid.SetColumn(rows[index].Item2, 1);
            grid.Children.Add(rows[index].Item2);
        }

        var buttonPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 16, 0, 0)
        };
        var cancel = new Button { Content = "Abbrechen", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
        var save = new Button { Content = "Speichern", IsDefault = true, Style = (Style)FindResource("AccentButton") };
        save.Click += Save_Click;
        buttonPanel.Children.Add(cancel);
        buttonPanel.Children.Add(save);

        var panel = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
        panel.Children.Add(DialogStyle.Header("Einstellungen", "Zeiten im Format HH:mm"));
        panel.Children.Add(new Border { Style = (Style)FindResource("Card"), Child = grid });
        panel.Children.Add(buttonPanel);
        Content = panel;
    }

    private void Load()
    {
        var settings = _database.LoadSettings();
        _shift1Start.Text = settings.Shift1Start.ToString(@"hh\:mm");
        _shift1End.Text = settings.Shift1End.ToString(@"hh\:mm");
        _shift2Start.Text = settings.Shift2Start.ToString(@"hh\:mm");
        _shift2End.Text = settings.Shift2End.ToString(@"hh\:mm");
        _fridayEnd.Text = settings.FridaySaturdayShift2End.ToString(@"hh\:mm");
        _schoolStart.Text = settings.SchoolCinemaShift1Start.ToString(@"hh\:mm");
        _warningThreshold.Text = settings.WarningThresholdMinutes.ToString();
        _outlookCc.Text = settings.OutlookCcRecipients;
        _vacationHours.Text = settings.VacationHours.ToString(System.Globalization.CultureInfo.CurrentCulture);
        _sickHours.Text = settings.SickHours.ToString(System.Globalization.CultureInfo.CurrentCulture);
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var settings = _database.LoadSettings();
        if (TryTime(_shift1Start, out var shift1Start)) settings.Shift1Start = shift1Start;
        if (TryTime(_shift1End, out var shift1End)) settings.Shift1End = shift1End;
        if (TryTime(_shift2Start, out var shift2Start)) settings.Shift2Start = shift2Start;
        if (TryTime(_shift2End, out var shift2End)) settings.Shift2End = shift2End;
        if (TryTime(_fridayEnd, out var fridayEnd)) settings.FridaySaturdayShift2End = fridayEnd;
        if (TryTime(_schoolStart, out var schoolStart)) settings.SchoolCinemaShift1Start = schoolStart;
        if (int.TryParse(_warningThreshold.Text, out var threshold))
            settings.WarningThresholdMinutes = Math.Max(0, threshold);
        if (decimal.TryParse(_vacationHours.Text, out var vacation) && vacation >= 0) settings.VacationHours = vacation;
        if (decimal.TryParse(_sickHours.Text, out var sick) && sick >= 0) settings.SickHours = sick;
        settings.OutlookCcRecipients = string.Join("; ", OutlookDraftBuilder.SplitAddresses(_outlookCc.Text));
        _database.SaveSettings(settings);
        DialogResult = true;
    }

    private static bool TryTime(TextBox box, out TimeSpan time)
        => TimeSpan.TryParseExact(box.Text.Trim(), @"hh\:mm", null, out time);
}

public sealed class SpecialEventWindow : Window
{
    private readonly TextBox _date = new();
    private readonly TextBox _time = new();
    private readonly TextBox _kind = new();
    private readonly TextBox _cinema = new();
    private readonly TextBox _remarks = new();

    public SpecialEvent? Result { get; private set; }

    public SpecialEventWindow(DateOnly initialDate)
    {
        Title = "Sonderveranstaltung";
        Width = 480;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        DialogStyle.Apply(this);
        _date.Text = initialDate.ToString("dd.MM.yyyy");
        BuildLayout();
    }

    private void BuildLayout()
    {
        var fields = new StackPanel();
        AddField(fields, "Datum (TT.MM.JJJJ)", _date);
        AddField(fields, "Uhrzeit (optional, HH:mm)", _time);
        AddField(fields, "Art", _kind);
        AddField(fields, "Kino", _cinema);
        AddField(fields, "Bemerkungen", _remarks);
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 16, 0, 0)
        };
        var cancel = new Button { Content = "Abbrechen", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
        var save = new Button { Content = "Hinzufügen", IsDefault = true, Style = (Style)FindResource("AccentButton") };
        save.Click += Save_Click;
        buttons.Children.Add(cancel);
        buttons.Children.Add(save);
        var panel = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
        panel.Children.Add(DialogStyle.Header("Sonderveranstaltung", "Manuell erfasste Veranstaltung hinzufügen"));
        panel.Children.Add(new Border { Style = (Style)FindResource("Card"), Child = fields });
        panel.Children.Add(buttons);
        Content = panel;
    }

    private static void AddField(StackPanel panel, string label, TextBox box)
    {
        panel.Children.Add(new TextBlock
        {
            Text = label,
            Style = (Style)Application.Current.FindResource("Caption"),
            Margin = new Thickness(0, 6, 0, 4)
        });
        panel.Children.Add(box);
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!DateOnly.TryParseExact(_date.Text.Trim(), "dd.MM.yyyy", null,
                System.Globalization.DateTimeStyles.None, out var date) ||
            string.IsNullOrWhiteSpace(_kind.Text))
        {
            MessageBox.Show("Bitte Datum und Art der Veranstaltung prüfen.", "Sonderveranstaltung",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        TimeSpan? time = null;
        if (!string.IsNullOrWhiteSpace(_time.Text))
        {
            if (!TimeSpan.TryParseExact(_time.Text.Trim(), @"hh\:mm", null, out var parsed))
            {
                MessageBox.Show("Die Uhrzeit muss im Format HH:mm eingegeben werden.", "Sonderveranstaltung",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            time = parsed;
        }
        Result = new SpecialEvent
        {
            SourceKey = "manual-" + Guid.NewGuid().ToString("N"),
            Date = date,
            StartTime = time,
            ImportedStartTime = time,
            StartTimeIsManual = time.HasValue,
            Kind = _kind.Text.Trim(),
            Cinema = _cinema.Text.Trim(),
            Remarks = _remarks.Text.Trim(),
            ManualFieldsJson = "[]",
            ImportedSnapshotJson = "{}"
        };
        DialogResult = true;
    }
}

public sealed class ExportPeriodWindow : Window
{
    private readonly RadioButton _default = new() { IsChecked = true, Margin = new Thickness(0, 4, 0, 4) };
    private readonly RadioButton _year = new() { Margin = new Thickness(0, 4, 0, 4) };
    private readonly RadioButton _custom = new() { Margin = new Thickness(0, 4, 0, 4) };
    private readonly TextBox _yearBox = new();
    private readonly DatePicker _from = new();
    private readonly DatePicker _to = new();

    public ExportPeriod? Result { get; private set; }

    public ExportPeriodWindow(DateOnly today)
    {
        Title = "Export Zeitraum ändern";
        Width = 480;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        DialogStyle.Apply(this);

        var standard = ExportPeriod.Default(today);
        _default.Content = $"Standard: {standard.From:MMMM yyyy} und {standard.To:MMMM yyyy}";
        _year.Content = "Ganzes Jahr";
        _custom.Content = "Benutzerdefiniert (ganze Monate, höchstens 12)";
        _yearBox.Text = today.Year.ToString();
        _from.SelectedDate = standard.From.ToDateTime(TimeOnly.MinValue);
        _to.SelectedDate = standard.To.ToDateTime(TimeOnly.MinValue);

        var fields = new StackPanel();
        fields.Children.Add(_default);
        fields.Children.Add(_year);
        fields.Children.Add(Labeled("Jahr", _yearBox));
        fields.Children.Add(_custom);
        fields.Children.Add(Labeled("Von", _from));
        fields.Children.Add(Labeled("Bis", _to));

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 16, 0, 0)
        };
        var cancel = new Button { Content = "Abbrechen", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
        var ok = new Button { Content = "Weiter", IsDefault = true, Style = (Style)FindResource("AccentButton") };
        ok.Click += Ok_Click;
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);

        var panel = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
        panel.Children.Add(DialogStyle.Header("Export Zeitraum", "Zeitraum für den Excel-Export wählen"));
        panel.Children.Add(new Border { Style = (Style)FindResource("Card"), Child = fields });
        panel.Children.Add(buttons);
        Content = panel;
    }

    private static StackPanel Labeled(string label, Control control)
    {
        var panel = new StackPanel { Margin = new Thickness(24, 0, 0, 4) };
        panel.Children.Add(new TextBlock
        {
            Text = label,
            Style = (Style)Application.Current.FindResource("Caption"),
            Margin = new Thickness(0, 4, 0, 4)
        });
        panel.Children.Add(control);
        return panel;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_year.IsChecked == true)
            {
                if (!int.TryParse(_yearBox.Text.Trim(), out var year) || year < 2000 || year > 2100)
                    throw new ArgumentException("Bitte ein gültiges Jahr eingeben.");
                Result = ExportPeriod.FullYear(year);
            }
            else if (_custom.IsChecked == true)
            {
                if (_from.SelectedDate is not { } from || _to.SelectedDate is not { } to)
                    throw new ArgumentException("Bitte Start- und Enddatum wählen.");
                Result = ExportPeriod.Custom(DateOnly.FromDateTime(from), DateOnly.FromDateTime(to));
            }
            else
            {
                Result = ExportPeriod.Default(DateOnly.FromDateTime(DateTime.Today));
            }
            DialogResult = true;
        }
        catch (ArgumentException ex)
        {
            MessageBox.Show(ex.Message, "Export Zeitraum", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}

public sealed class EventConflictRow : INotifyPropertyChanged
{
    private bool _takeNew;

    public EventConflictRow(SpecialEventFieldConflict conflict, string label)
    {
        Conflict = conflict;
        Label = label;
    }

    public SpecialEventFieldConflict Conflict { get; }
    public string Label { get; }
    public bool TakeNew
    {
        get => _takeNew;
        set
        {
            _takeNew = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TakeNew)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class EventConflictWindow : Window
{
    private readonly ObservableCollection<EventConflictRow> _rows;

    public IReadOnlyList<SpecialEventFieldConflict> AcceptedNewValues =>
        _rows.Where(r => r.TakeNew).Select(r => r.Conflict).ToList();

    public EventConflictWindow(IEnumerable<(SpecialEventFieldConflict Conflict, string Label)> conflicts)
    {
        Title = "Importkonflikte";
        Width = 820;
        Height = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        DialogStyle.Apply(this);
        _rows = new ObservableCollection<EventConflictRow>(
            conflicts.Select(c => new EventConflictRow(c.Conflict, c.Label)));

        var grid = new DataGrid
        {
            ItemsSource = _rows,
            AutoGenerateColumns = false,
            CanUserAddRows = false,
            HeadersVisibility = DataGridHeadersVisibility.Column
        };
        grid.Columns.Add(new DataGridTextColumn { Header = "Veranstaltung", Binding = new System.Windows.Data.Binding("Label"), IsReadOnly = true, Width = new DataGridLength(1.4, DataGridLengthUnitType.Star) });
        grid.Columns.Add(new DataGridTextColumn { Header = "Feld", Binding = new System.Windows.Data.Binding("Conflict.FieldName"), IsReadOnly = true });
        grid.Columns.Add(new DataGridTextColumn { Header = "Ursprünglicher Import", Binding = new System.Windows.Data.Binding("Conflict.OriginalImportValue"), IsReadOnly = true, Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        grid.Columns.Add(new DataGridTextColumn { Header = "Manueller Wert", Binding = new System.Windows.Data.Binding("Conflict.ManualValue"), IsReadOnly = true, Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        grid.Columns.Add(new DataGridTextColumn { Header = "Neuer Quellwert", Binding = new System.Windows.Data.Binding("Conflict.NewSourceValue"), IsReadOnly = true, Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        grid.Columns.Add(new DataGridCheckBoxColumn { Header = "Neuen Wert übernehmen", Binding = new System.Windows.Data.Binding("TakeNew") { Mode = System.Windows.Data.BindingMode.TwoWay } });

        var takeAll = new Button { Content = "Alle neuen Werte übernehmen", Margin = new Thickness(0, 0, 8, 0) };
        takeAll.Click += (_, _) => SetAll(true);
        var keepAll = new Button { Content = "Alle manuellen Korrekturen behalten", Margin = new Thickness(0, 0, 8, 0) };
        keepAll.Click += (_, _) => SetAll(false);
        var apply = new Button { Content = "Auswahl anwenden", IsDefault = true, Style = (Style)FindResource("AccentButton") };
        apply.Click += (_, _) => DialogResult = true;
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0)
        };
        buttons.Children.Add(takeAll);
        buttons.Children.Add(keepAll);
        buttons.Children.Add(apply);

        var layout = new DockPanel { Margin = new Thickness(24, 20, 24, 20) };
        var header = DialogStyle.Header("Importkonflikte", "Die Quelle hat sich bei manuell korrigierten Feldern geändert. Standard: manuelle Korrektur behalten.");
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        layout.Children.Add(header);
        layout.Children.Add(buttons);
        layout.Children.Add(grid);
        Content = layout;
    }

    private void SetAll(bool takeNew)
    {
        foreach (var row in _rows)
            row.TakeNew = takeNew;
    }
}

public sealed class UnclearRowEdit : INotifyPropertyChanged
{
    private string _correctedDate = "";
    private bool _ignore;

    public UnclearRowEdit(UnclearEventRow row) => Row = row;

    public UnclearEventRow Row { get; }
    public string CorrectedDate
    {
        get => _correctedDate;
        set { _correctedDate = value; Notify(nameof(CorrectedDate)); }
    }
    public bool Ignore
    {
        get => _ignore;
        set { _ignore = value; Notify(nameof(Ignore)); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Notify(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class UnclearDatesWindow : Window
{
    private readonly ObservableCollection<UnclearRowEdit> _rows;

    // Fingerprint -> korrigiertes Datum bzw. "" (Zeile ignorieren); unbearbeitete Zeilen fehlen.
    public IReadOnlyDictionary<string, string> Overrides { get; private set; } = new Dictionary<string, string>();

    public UnclearDatesWindow(IEnumerable<UnclearEventRow> rows)
    {
        Title = "Unklare Datumsangaben";
        Width = 860;
        Height = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        DialogStyle.Apply(this);
        _rows = new ObservableCollection<UnclearRowEdit>(rows.Select(r => new UnclearRowEdit(r)));

        var grid = new DataGrid
        {
            ItemsSource = _rows,
            AutoGenerateColumns = false,
            CanUserAddRows = false,
            HeadersVisibility = DataGridHeadersVisibility.Column
        };
        grid.Columns.Add(new DataGridTextColumn { Header = "Zeile", Binding = new System.Windows.Data.Binding("Row.SourceRow"), IsReadOnly = true });
        grid.Columns.Add(new DataGridTextColumn { Header = "Datum (Quelle)", Binding = new System.Windows.Data.Binding("Row.DateText"), IsReadOnly = true, Width = new DataGridLength(1.2, DataGridLengthUnitType.Star) });
        grid.Columns.Add(new DataGridTextColumn { Header = "Art", Binding = new System.Windows.Data.Binding("Row.Kind"), IsReadOnly = true, Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        grid.Columns.Add(new DataGridTextColumn { Header = "Kino", Binding = new System.Windows.Data.Binding("Row.Cinema"), IsReadOnly = true, Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        grid.Columns.Add(new DataGridTextColumn
        {
            Header = "Korrigiertes Datum (TT.MM.JJJJ oder „a bis b“)",
            Binding = new System.Windows.Data.Binding("CorrectedDate") { Mode = System.Windows.Data.BindingMode.TwoWay, UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged },
            Width = new DataGridLength(1.4, DataGridLengthUnitType.Star)
        });
        grid.Columns.Add(new DataGridCheckBoxColumn { Header = "Ignorieren", Binding = new System.Windows.Data.Binding("Ignore") { Mode = System.Windows.Data.BindingMode.TwoWay } });

        var later = new Button { Content = "Später", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
        var apply = new Button { Content = "Übernehmen", IsDefault = true, Style = (Style)FindResource("AccentButton") };
        apply.Click += Apply_Click;
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0)
        };
        buttons.Children.Add(later);
        buttons.Children.Add(apply);

        var layout = new DockPanel { Margin = new Thickness(24, 20, 24, 20) };
        var header = DialogStyle.Header("Unklare Datumsangaben",
            "Diese Zeilen konnten nicht als Datum gelesen werden. Datum eingeben oder Zeile ignorieren; leere Zeilen werden beim nächsten Import erneut gefragt.");
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        layout.Children.Add(header);
        layout.Children.Add(buttons);
        layout.Children.Add(grid);
        Content = layout;
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        var result = new Dictionary<string, string>();
        foreach (var row in _rows)
        {
            var text = row.CorrectedDate.Trim();
            if (row.Ignore)
            {
                result[row.Row.Fingerprint] = "";
                continue;
            }
            if (text.Length == 0)
                continue;
            if (SpecialEventImporter.ParseDates(text, DateTime.Today.Year).Count == 0)
            {
                MessageBox.Show($"Zeile {row.Row.SourceRow}: Das Datum „{text}“ ist ungültig.", "Unklare Datumsangaben",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            result[row.Row.Fingerprint] = text;
        }
        Overrides = result;
        DialogResult = true;
    }
}

public sealed class MissingTimeRow : INotifyPropertyChanged
{
    private string _time = "";

    public MissingTimeRow(SpecialEvent item) => Item = item;

    public SpecialEvent Item { get; }
    public string Label => $"{Item.Date:dd.MM.yyyy} · {Item.Kind} · {Item.Cinema}";
    public string Time
    {
        get => _time;
        set { _time = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Time))); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class MissingTimeWindow : Window
{
    private readonly ObservableCollection<MissingTimeRow> _rows;

    // Events mit eingetragener Uhrzeit (StartTime gesetzt, noch nicht gespeichert).
    public IReadOnlyList<SpecialEvent> Completed { get; private set; } = Array.Empty<SpecialEvent>();

    public MissingTimeWindow(IEnumerable<SpecialEvent> events)
    {
        Title = "Fehlende Uhrzeiten";
        Width = 700;
        Height = 440;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        DialogStyle.Apply(this);
        _rows = new ObservableCollection<MissingTimeRow>(events.Select(e => new MissingTimeRow(e)));

        var grid = new DataGrid
        {
            ItemsSource = _rows,
            AutoGenerateColumns = false,
            CanUserAddRows = false,
            HeadersVisibility = DataGridHeadersVisibility.Column
        };
        grid.Columns.Add(new DataGridTextColumn { Header = "Veranstaltung", Binding = new System.Windows.Data.Binding("Label"), IsReadOnly = true, Width = new DataGridLength(2, DataGridLengthUnitType.Star) });
        grid.Columns.Add(new DataGridTextColumn
        {
            Header = "Uhrzeit (HH:mm)",
            Binding = new System.Windows.Data.Binding("Time") { Mode = System.Windows.Data.BindingMode.TwoWay, UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged },
            Width = new DataGridLength(1, DataGridLengthUnitType.Star)
        });

        var close = new Button { Content = "Schließen", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
        var apply = new Button { Content = "Übernehmen", IsDefault = true, Style = (Style)FindResource("AccentButton") };
        apply.Click += Apply_Click;
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0)
        };
        buttons.Children.Add(close);
        buttons.Children.Add(apply);

        var layout = new DockPanel { Margin = new Thickness(24, 20, 24, 20) };
        var header = DialogStyle.Header("Fehlende Uhrzeiten",
            "Für diese kommenden Veranstaltungen fehlt die Uhrzeit. Eingabe als HH:mm; leere Zeilen bleiben offen.");
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        layout.Children.Add(header);
        layout.Children.Add(buttons);
        layout.Children.Add(grid);
        Content = layout;
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        var done = new List<SpecialEvent>();
        foreach (var row in _rows.Where(r => !string.IsNullOrWhiteSpace(r.Time)))
        {
            if (!TimeSpan.TryParseExact(row.Time.Trim(), @"h\:mm", null, out var time) &&
                !TimeSpan.TryParseExact(row.Time.Trim(), @"hh\:mm", null, out time))
            {
                MessageBox.Show($"{row.Label}: Die Uhrzeit muss im Format HH:mm eingegeben werden.", "Fehlende Uhrzeiten",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            row.Item.StartTime = time;
            row.Item.StartTimeIsManual = true;
            var fields = System.Text.Json.JsonSerializer
                .Deserialize<HashSet<string>>(string.IsNullOrWhiteSpace(row.Item.ManualFieldsJson) ? "[]" : row.Item.ManualFieldsJson)
                ?? new HashSet<string>();
            fields.Add("StartTime");
            row.Item.ManualFieldsJson = System.Text.Json.JsonSerializer.Serialize(fields);
            done.Add(row.Item);
        }
        Completed = done;
        DialogResult = true;
    }
}
