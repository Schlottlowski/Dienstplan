using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Dienstplan.Core;

namespace Dienstplan.App;

public sealed class EmployeeManagerWindow : Window
{
    private readonly AppDatabase _database;
    private readonly ObservableCollection<EmployeeEditRow> _rows = new();
    private readonly DataGrid _grid = new()
    {
        AutoGenerateColumns = false,
        CanUserAddRows = true,
        CanUserDeleteRows = false,
        Margin = new Thickness(12)
    };

    public EmployeeManagerWindow(AppDatabase database)
    {
        _database = database;
        Title = "Mitarbeitende";
        Width = 820;
        Height = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.CanResize;
        BuildLayout();
        Load();
    }

    private void BuildLayout()
    {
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
            SelectedItemBinding = new System.Windows.Data.Binding(nameof(EmployeeEditRow.Role))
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

        var panel = new DockPanel();
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(12)
        };
        DockPanel.SetDock(buttons, Dock.Bottom);
        var cancel = new Button { Content = "Abbrechen", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
        var save = new Button { Content = "Speichern", IsDefault = true, Style = (Style)FindResource("AccentButton") };
        save.Click += Save_Click;
        buttons.Children.Add(cancel);
        buttons.Children.Add(save);
        panel.Children.Add(buttons);
        panel.Children.Add(_grid);
        _grid.ItemsSource = _rows;
        Content = panel;
    }

    private DataTemplate BuildDeleteTemplate()
    {
        var template = new DataTemplate();
        var factory = new FrameworkElementFactory(typeof(Button));
        factory.SetValue(ContentControl.ContentProperty, "Löschen");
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

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        foreach (var row in _rows)
        {
            if (string.IsNullOrWhiteSpace(row.Name))
                continue;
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

    public SettingsWindow(AppDatabase database)
    {
        _database = database;
        Title = "Einstellungen";
        Width = 480;
        Height = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        BuildLayout();
        Load();
    }

    private void BuildLayout()
    {
        var grid = new Grid
        {
            Margin = new Thickness(18)
        };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(260) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });

        var rows = new[]
        {
            ("Beginn Schicht 1", _shift1Start),
            ("Ende Schicht 1", _shift1End),
            ("Beginn Schicht 2", _shift2Start),
            ("Ende Schicht 2", _shift2End),
            ("Ende Schicht 2 Fr/Sa", _fridayEnd),
            ("Schicht 1 Beginn Schulkinowoche", _schoolStart),
            ("Warngrenze (Minuten)", _warningThreshold)
        };
        for (var index = 0; index < rows.Length; index++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.Children.Add(new TextBlock
            {
                Text = rows[index].Item1,
                Margin = new Thickness(0, 8, 12, 8),
                VerticalAlignment = VerticalAlignment.Center
            });
            rows[index].Item2.Margin = new Thickness(0, 8, 0, 8);
            Grid.SetRow(rows[index].Item2, index);
            Grid.SetColumn(rows[index].Item2, 1);
            grid.Children.Add(rows[index].Item2);
            Grid.SetRow(grid.Children[^2], index);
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
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(buttonPanel, rows.Length);
        Grid.SetColumnSpan(buttonPanel, 2);
        grid.Children.Add(buttonPanel);
        Content = grid;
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
        Height = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        _date.Text = initialDate.ToString("dd.MM.yyyy");
        BuildLayout();
    }

    private void BuildLayout()
    {
        var panel = new StackPanel { Margin = new Thickness(18) };
        AddField(panel, "Datum (TT.MM.JJJJ)", _date);
        AddField(panel, "Uhrzeit (optional)", _time);
        AddField(panel, "Art", _kind);
        AddField(panel, "Kino", _cinema);
        AddField(panel, "Bemerkungen", _remarks);
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0)
        };
        var cancel = new Button { Content = "Abbrechen", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
        var save = new Button { Content = "Hinzufügen", IsDefault = true, Style = (Style)FindResource("AccentButton") };
        save.Click += Save_Click;
        buttons.Children.Add(cancel);
        buttons.Children.Add(save);
        panel.Children.Add(buttons);
        Content = panel;
    }

    private static void AddField(StackPanel panel, string label, TextBox box)
    {
        panel.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 8, 0, 4) });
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
