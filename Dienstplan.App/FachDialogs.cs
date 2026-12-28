using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Dienstplan.Core;

namespace Dienstplan.App;

internal static class DialogParts
{
    public static StackPanel ButtonRow(params Button[] buttons)
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0)
        };
        foreach (var button in buttons)
        {
            button.Margin = new Thickness(8, 0, 0, 0);
            row.Children.Add(button);
        }
        return row;
    }

    public static Button Accent(string text)
        => new() { Content = text, Style = (Style)Application.Current.FindResource("AccentButton") };

    public static DockPanel Layout(UIElement header, UIElement content, UIElement buttons)
    {
        var layout = new DockPanel { Margin = new Thickness(24, 20, 24, 20) };
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        layout.Children.Add(header);
        layout.Children.Add(buttons);
        layout.Children.Add(content);
        return layout;
    }

    public static DataGrid ReadOnlyGrid(object itemsSource, params (string Header, string Path, double Width)[] columns)
    {
        var grid = new DataGrid
        {
            ItemsSource = (System.Collections.IEnumerable)itemsSource,
            AutoGenerateColumns = false,
            CanUserAddRows = false,
            IsReadOnly = true,
            HeadersVisibility = DataGridHeadersVisibility.Column
        };
        foreach (var (header, path, width) in columns)
        {
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = header,
                Binding = new System.Windows.Data.Binding(path),
                Width = new DataGridLength(width, DataGridLengthUnitType.Star)
            });
        }
        return grid;
    }

    public static bool TryTime(string text, out TimeSpan? time)
    {
        time = null;
        if (string.IsNullOrWhiteSpace(text))
            return true;
        if (!TimeSpan.TryParseExact(text.Trim(), @"hh\:mm", CultureInfo.InvariantCulture, out var parsed))
            return false;
        time = parsed;
        return true;
    }
}

// Zeitabgleichsdialog (Anforderungen 8.3): keine Aktion gilt implizit, Schließen entspricht „Abbrechen“.
public sealed class TimeReconcileWindow : Window
{
    public TimeReconcileDecision Decision { get; private set; } = TimeReconcileDecision.Cancel;

    public TimeReconcileWindow(string reason, IReadOnlyList<ShiftTimeChange> changes)
    {
        Title = "Zeitabgleich";
        Width = 640;
        Height = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        DialogStyle.Apply(this);

        var grid = DialogParts.ReadOnlyGrid(
            changes.Select(c => new
            {
                Datum = c.Date.ToString("dd.MM.yyyy"),
                Schicht = c.Shift == ShiftType.Shift1 ? "Schicht 1" : "Schicht 2",
                Zeit = c.Boundary == ShiftBoundary.Start ? "Beginn" : "Ende",
                Alt = c.OldTime.ToString(@"hh\:mm"),
                Neu = c.NewTime.ToString(@"hh\:mm")
            }).ToList(),
            ("Datum", "Datum", 1.2), ("Schicht", "Schicht", 1), ("Zeit", "Zeit", 1),
            ("Alte Zeit", "Alt", 1), ("Neue vorgeschlagene Zeit", "Neu", 1.4));

        var auto = DialogParts.Accent("Automatisch übernehmen");
        auto.Click += (_, _) => Close(TimeReconcileDecision.ApplyAutomatically);
        var keep = new Button { Content = "Manuell behalten" };
        keep.Click += (_, _) => Close(TimeReconcileDecision.KeepManual);
        var cancel = new Button { Content = "Abbrechen", IsCancel = true };
        cancel.Click += (_, _) => Close(TimeReconcileDecision.Cancel);

        Content = DialogParts.Layout(
            DialogStyle.Header("Zeitabgleich", $"{reason} Betroffene Schichtzeiten (inkl. abhängiger Zeiten):"),
            grid,
            DialogParts.ButtonRow(auto, keep, cancel));
    }

    private void Close(TimeReconcileDecision decision)
    {
        Decision = decision;
        DialogResult = decision != TimeReconcileDecision.Cancel;
    }
}

// Speichern-Abfrage bei ungespeicherten Änderungen: Schließen entspricht „Abbrechen“.
public sealed class SaveChangesWindow : Window
{
    public MessageBoxResult Result { get; private set; } = MessageBoxResult.Cancel;

    public SaveChangesWindow()
    {
        Title = "Änderungen speichern?";
        Width = 440;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        DialogStyle.Apply(this);

        var save = DialogParts.Accent("Speichern");
        save.IsDefault = true;
        save.Click += (_, _) => Finish(MessageBoxResult.Yes);
        var discard = new Button { Content = "Verwerfen" };
        discard.Click += (_, _) => Finish(MessageBoxResult.No);
        var cancel = new Button { Content = "Abbrechen", IsCancel = true };
        cancel.Click += (_, _) => Finish(MessageBoxResult.Cancel);

        Content = DialogParts.Layout(
            DialogStyle.Header("Änderungen speichern?", "Es gibt ungespeicherte Änderungen. Möchten Sie diese speichern?"),
            new Border(),
            DialogParts.ButtonRow(save, discard, cancel));
    }

    private void Finish(MessageBoxResult result)
    {
        Result = result;
        DialogResult = result != MessageBoxResult.Cancel;
    }
}

// Gegenschicht-Auswahl: ein Klick auf einen Namen weist die Gegenschicht zu; „Keine“/Schließen bricht ab.
public sealed class CounterShiftWindow : Window
{
    public Employee? Selected { get; private set; }

    public CounterShiftWindow(DateOnly date, ShiftType counterShift, IReadOnlyList<Employee> candidates, string? sourceEmployeeId = null)
    {
        var shiftName = counterShift == ShiftType.Shift1 ? "Schicht 1 (Früh)" : "Schicht 2 (Spät)";
        Title = "Gegenschicht";
        Width = 380;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        DialogStyle.Apply(this);

        var list = new StackPanel();
        foreach (var employee in candidates)
        {
            var label = employee.Id == sourceEmployeeId ? $"{employee.Name} (Beide Schichten)" : employee.Name;
            var button = new Button { Content = label, Margin = new Thickness(0, 0, 0, 6), MinHeight = 32 };
            button.Click += (_, _) =>
            {
                Selected = employee;
                DialogResult = true;
            };
            list.Children.Add(button);
        }

        var none = new Button { Content = "Keine", IsCancel = true };
        Content = DialogParts.Layout(
            DialogStyle.Header("Gegenschicht", $"{date:dd.MM.yyyy}: {shiftName} zuweisen an:"),
            list,
            DialogParts.ButtonRow(none));
    }
}

public sealed class MonthPresetWindow : Window
{
    private readonly ComboBox _employee1 = new() { MinHeight = 32, Margin = new Thickness(0, 0, 0, 8), DisplayMemberPath = nameof(Employee.Name) };
    private readonly ComboBox _employee2 = new() { MinHeight = 32, DisplayMemberPath = nameof(Employee.Name) };

    public Employee? Employee1 => _employee1.SelectedItem as Employee;
    public Employee? Employee2 => _employee2.SelectedItem as Employee;

    public MonthPresetWindow(DateOnly month, IReadOnlyList<Employee> employees)
    {
        Title = "Monats Autofill";
        Width = 420;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        DialogStyle.Apply(this);

        _employee1.ItemsSource = employees;
        _employee2.ItemsSource = employees;
        _employee1.SelectedIndex = employees.Count > 0 ? 0 : -1;
        _employee2.SelectedIndex = employees.Count > 1 ? 1 : -1;

        var fields = new StackPanel
        {
            Children =
            {
                new TextBlock { Text = "Schicht 1", Margin = new Thickness(0, 0, 0, 4) },
                _employee1,
                new TextBlock { Text = "Schicht 2", Margin = new Thickness(0, 0, 0, 4) },
                _employee2
            }
        };

        var cancel = new Button { Content = "Abbrechen", IsCancel = true };
        var autofill = DialogParts.Accent("Autofill");
        autofill.IsDefault = true;
        autofill.Click += (_, _) =>
        {
            if (Employee1 is null || Employee2 is null || Employee1.Id == Employee2.Id)
            {
                MessageBox.Show(this, "Bitte zwei unterschiedliche Mitarbeiter auswählen.", "Monats Autofill",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            DialogResult = true;
        };

        Content = DialogParts.Layout(
            DialogStyle.Header("Monats Autofill",
                $"{month:MMMM yyyy}: Soll die Woche (Mo–Fr) abwechselnd für die folgenden Angestellten gefüllt werden?"),
            fields,
            DialogParts.ButtonRow(cancel, autofill));
    }
}

public sealed class MonthCopyWindow : Window
{
    private readonly ComboBox _source = new() { MinHeight = 32 };

    public DateOnly? SourceMonth => _source.SelectedItem is DateOnly month ? month : null;

    public MonthCopyWindow(DateOnly targetMonth, IReadOnlyList<DateOnly> sourceMonths, DateOnly selected)
    {
        Title = "Schichten kopieren";
        Width = 420;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        DialogStyle.Apply(this);

        _source.ItemsSource = sourceMonths;
        _source.ItemTemplate = new DataTemplate();
        var factory = new FrameworkElementFactory(typeof(TextBlock));
        factory.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding
        {
            StringFormat = "MMMM yyyy"
        });
        _source.ItemTemplate.VisualTree = factory;
        _source.SelectedItem = selected;

        var cancel = new Button { Content = "Nein", IsCancel = true };
        var copy = DialogParts.Accent("Ja, kopieren");
        copy.IsDefault = true;
        copy.Click += (_, _) => DialogResult = true;

        Content = DialogParts.Layout(
            DialogStyle.Header("Schichten kopieren",
                $"{targetMonth:MMMM yyyy} enthält noch keine Schichten. Schichten aus einem anderen Monat übernehmen?"),
            new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = "Quellmonat", Margin = new Thickness(0, 0, 0, 4) },
                    _source
                }
            },
            DialogParts.ButtonRow(cancel, copy));
    }
}

public sealed class ShiftTimeWindow : Window
{
    private readonly TextBox _shift1Start = new();
    private readonly TextBox _shift1End = new();
    private readonly TextBox _shift2Start = new();
    private readonly TextBox _shift2End = new();
    private readonly TextBlock _shift2StartHint = new();
    private readonly ShiftPlanEngine? _engine;
    private readonly DateOnly _date;
    private readonly TimeSpan _automaticShift1End;

    public (TimeSpan? Start, TimeSpan? End) Shift1 { get; private set; }
    public (TimeSpan? Start, TimeSpan? End) Shift2 { get; private set; }

    public ShiftTimeWindow(
        DateOnly date,
        ShiftAssignment shift1,
        ShiftAssignment shift2,
        ResolvedShift automatic1,
        ResolvedShift automatic2,
        ShiftPlanEngine? engine = null)
    {
        _engine = engine;
        _date = date;
        _automaticShift1End = automatic1.End;
        Title = "Schichtzeiten";
        Width = 520;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        DialogStyle.Apply(this);

        Fill(_shift1Start, shift1.StartIsManual ? shift1.ManualStart : null);
        Fill(_shift1End, shift1.EndIsManual ? shift1.ManualEnd : null);
        Fill(_shift2Start, shift2.StartIsManual ? shift2.ManualStart : null);
        Fill(_shift2End, shift2.EndIsManual ? shift2.ManualEnd : null);

        var fields = new Grid();
        fields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        fields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
        fields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
        AddRow(fields, 0, "Schicht 1 Beginn", $"automatisch {automatic1.Start:hh\\:mm}", _shift1Start);
        AddRow(fields, 1, "Schicht 1 Ende", $"automatisch {automatic1.End:hh\\:mm}", _shift1End);
        AddRow(fields, 2, "Schicht 2 Beginn", "", _shift2Start, _shift2StartHint);
        AddRow(fields, 3, "Schicht 2 Ende", $"automatisch {automatic2.End:hh\\:mm}", _shift2End);
        UpdateShift2StartHint();
        // Beginn von Schicht 2 folgt dem Ende von Schicht 1; der Hinweis zeigt die abgeleitete Zeit sofort an.
        _shift1End.TextChanged += (_, _) => UpdateShift2StartHint();

        var cancel = new Button { Content = "Abbrechen", IsCancel = true };
        var save = DialogParts.Accent("Übernehmen");
        save.IsDefault = true;
        save.Click += Save_Click;
        Content = new StackPanel
        {
            Margin = new Thickness(24, 20, 24, 20),
            Children =
            {
                DialogStyle.Header($"Schichtzeiten {date:dd.MM.yyyy}", "Leeres Feld = automatische Zeit (HH:mm)"),
                new Border { Style = (Style)FindResource("Card"), Child = fields },
                DialogParts.ButtonRow(cancel, save)
            }
        };
    }

    private static void Fill(TextBox box, TimeSpan? time)
        => box.Text = time?.ToString(@"hh\:mm") ?? "";

    private void UpdateShift2StartHint()
    {
        var shift1End = DialogParts.TryTime(_shift1End.Text, out var typed) && typed is not null
            ? typed.Value
            : _automaticShift1End;
        var standard = _engine?.GetShift2Start(_date, _engine.GetShift1End(_date, null), null);
        var automatic = _engine?.GetShift2Start(_date, shift1End, null);
        _shift2StartHint.Text = automatic is null
            ? ""
            : automatic == standard
                ? $"automatisch {automatic:hh\\:mm}"
                : $"automatisch {automatic:hh\\:mm} (aus Ende Schicht 1)";
    }

    private static void AddRow(Grid grid, int row, string label, string automatic, TextBox box, TextBlock? hintBlock = null)
    {
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var title = new TextBlock { Text = label, Margin = new Thickness(0, 6, 8, 6), VerticalAlignment = VerticalAlignment.Center };
        var hint = hintBlock ?? new TextBlock();
        hint.Text = automatic;
        hint.Style = (Style)Application.Current.FindResource("Caption");
        hint.VerticalAlignment = VerticalAlignment.Center;
        box.Margin = new Thickness(0, 6, 0, 6);
        box.HorizontalContentAlignment = HorizontalAlignment.Center;
        foreach (var (element, column) in new UIElement[] { title, hint, box }.Select((e, i) => (e, i)))
        {
            Grid.SetRow(element, row);
            Grid.SetColumn(element, column);
            grid.Children.Add(element);
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!DialogParts.TryTime(_shift1Start.Text, out var s1Start) ||
            !DialogParts.TryTime(_shift1End.Text, out var s1End) ||
            !DialogParts.TryTime(_shift2Start.Text, out var s2Start) ||
            !DialogParts.TryTime(_shift2End.Text, out var s2End))
        {
            MessageBox.Show("Zeiten müssen im Format HH:mm eingegeben werden.", "Schichtzeiten",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        Shift1 = (s1Start, s1End);
        Shift2 = (s2Start, s2End);
        DialogResult = true;
    }
}

public sealed class SchoolCinemaWindow : Window
{
    private readonly ObservableCollection<PeriodRow> _rows;
    private readonly DatePicker _from = new();
    private readonly DatePicker _to = new();
    private readonly DataGrid _grid;

    public IReadOnlyList<SchoolCinemaPeriod> Result =>
        _rows.Select(r => new SchoolCinemaPeriod(r.From, r.To)).ToList();

    public SchoolCinemaWindow(IEnumerable<SchoolCinemaPeriod> periods)
    {
        Title = "Schulkinowochen";
        Width = 520;
        Height = 460;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        DialogStyle.Apply(this);
        _rows = new ObservableCollection<PeriodRow>(periods.Select(p => new PeriodRow(p.From, p.To)));
        _grid = DialogParts.ReadOnlyGrid(_rows, ("Von", "FromText", 1), ("Bis", "ToText", 1));

        var add = new Button { Content = "Hinzufügen" };
        add.Click += Add_Click;
        var remove = new Button { Content = "Entfernen" };
        remove.Click += (_, _) =>
        {
            if (_grid.SelectedItem is PeriodRow row)
                _rows.Remove(row);
        };
        var input = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        input.Children.Add(_from);
        input.Children.Add(new TextBlock { Text = " bis ", VerticalAlignment = VerticalAlignment.Center });
        input.Children.Add(_to);
        add.Margin = new Thickness(8, 0, 0, 0);
        remove.Margin = new Thickness(8, 0, 0, 0);
        input.Children.Add(add);
        input.Children.Add(remove);

        var body = new DockPanel();
        DockPanel.SetDock(input, Dock.Bottom);
        body.Children.Add(input);
        body.Children.Add(_grid);

        var cancel = new Button { Content = "Abbrechen", IsCancel = true };
        var save = DialogParts.Accent("Speichern");
        save.IsDefault = true;
        save.Click += (_, _) => DialogResult = true;
        Content = DialogParts.Layout(
            DialogStyle.Header("Schulkinowochen", "Zeiträume, in denen Schicht 1 früher beginnt"),
            body,
            DialogParts.ButtonRow(cancel, save));
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        if (_from.SelectedDate is not { } from || _to.SelectedDate is not { } to || to < from)
        {
            MessageBox.Show("Bitte einen gültigen Zeitraum wählen (Ende nicht vor Beginn).", "Schulkinowochen",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var row = new PeriodRow(DateOnly.FromDateTime(from), DateOnly.FromDateTime(to));
        if (_rows.Any(r => r.From <= row.To && row.From <= r.To))
        {
            MessageBox.Show("Der Zeitraum überschneidet sich mit einem vorhandenen Eintrag.", "Schulkinowochen",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        _rows.Add(row);
    }

    private sealed record PeriodRow(DateOnly From, DateOnly To)
    {
        public string FromText => From.ToString("dd.MM.yyyy");
        public string ToText => To.ToString("dd.MM.yyyy");
    }
}

public sealed class HolidayWindow : Window
{
    private readonly AppDatabase _database;
    private readonly TextBox _name = new();
    private readonly DatePicker _from = new();
    private readonly DatePicker _to = new();
    private readonly ObservableCollection<HolidayRow> _rows = new();
    private readonly DataGrid _grid;

    public HolidayWindow(AppDatabase database)
    {
        _database = database;
        Title = "Ferien";
        Width = 780;
        Height = 500;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        DialogStyle.Apply(this);
        _grid = DialogParts.ReadOnlyGrid(_rows,
            ("Name", "Holiday.Name", 1.5), ("Von", "FromText", 1), ("Bis", "ToText", 1), ("Quelle", "Source", 1));
        Reload();

        _name.Width = 140;
        var add = new Button { Content = "Manuell hinzufügen", Margin = new Thickness(8, 0, 0, 0) };
        add.Click += Add_Click;
        var remove = new Button { Content = "Entfernen", Margin = new Thickness(8, 0, 0, 0) };
        remove.Click += Remove_Click;
        var online = new Button { Content = "Aus Internet laden", Margin = new Thickness(8, 0, 0, 0) };
        online.Click += async (_, _) =>
        {
            online.IsEnabled = false;
            try
            {
                await FetchAndConfirmAsync(this, _database, DateTime.Today.Year, silent: false);
                Reload();
            }
            finally
            {
                online.IsEnabled = true;
            }
        };
        var input = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        input.Children.Add(_name);
        input.Children.Add(_from);
        input.Children.Add(new TextBlock { Text = " bis ", VerticalAlignment = VerticalAlignment.Center });
        input.Children.Add(_to);
        input.Children.Add(add);
        input.Children.Add(remove);
        input.Children.Add(online);

        var body = new DockPanel();
        DockPanel.SetDock(input, Dock.Bottom);
        body.Children.Add(input);
        body.Children.Add(_grid);

        var close = new Button { Content = "Schließen", IsCancel = true, IsDefault = true };
        Content = DialogParts.Layout(
            DialogStyle.Header("Ferien", "Manuell erfasste Einträge werden durch Internetdaten nie überschrieben"),
            body,
            DialogParts.ButtonRow(close));
    }

    private void Reload()
    {
        _rows.Clear();
        foreach (var holiday in _database.LoadHolidays())
            _rows.Add(new HolidayRow(holiday));
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_name.Text) ||
            _from.SelectedDate is not { } from || _to.SelectedDate is not { } to || to < from)
        {
            MessageBox.Show("Bitte Name und einen gültigen Zeitraum angeben.", "Ferien",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var fromDate = DateOnly.FromDateTime(from);
        var toDate = DateOnly.FromDateTime(to);
        _database.AddHoliday(_name.Text.Trim(), fromDate, toDate, manual: true);
        _database.SaveChangeLog(
            $"Ferien {_name.Text.Trim()}", "", $"{fromDate:dd.MM.yyyy}–{toDate:dd.MM.yyyy}",
            "manuell", "Nutzer");
        _name.Clear();
        Reload();
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (_grid.SelectedItem is not HolidayRow { Holiday.Manual: true } row)
        {
            MessageBox.Show("Nur manuell erfasste Ferien können entfernt werden.", "Ferien",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        _database.DeleteHoliday(row.Holiday.Name, row.Holiday.From, row.Holiday.To);
        _database.SaveChangeLog(
            $"Ferien {row.Holiday.Name}", $"{row.Holiday.From:dd.MM.yyyy}–{row.Holiday.To:dd.MM.yyyy}", "",
            "manuell", "Nutzer");
        Reload();
    }

    // Ruft Ferien online ab; bei Offline/Fehler bleibt die App nutzbar (manuelle Erfassung).
    public static async Task<bool> FetchAndConfirmAsync(Window owner, AppDatabase database, int year, bool silent)
    {
        var (from, to) = SchoolHolidayClient.RangeFor(year);
        var result = await new SchoolHolidayClient().FetchAsync(from, to);
        if (!result.IsSuccess)
        {
            if (!silent)
                MessageBox.Show(owner, result.Message, "Ferien", MessageBoxButton.OK, MessageBoxImage.Information);
            return false;
        }

        var merged = SchoolHolidayClient.MergeWithExisting(database.LoadHolidays(), result.Holidays, from, to);
        var changed = ConfirmAndApplyImport(owner, database, merged);
        if (!changed && !silent)
            MessageBox.Show(owner, "Die Ferien sind bereits aktuell.", "Ferien",
                MessageBoxButton.OK, MessageBoxImage.Information);
        return changed;
    }

    // Einstiegspunkt für den Internetabruf: Änderungen werden erst nach Bestätigung angewendet.
    public static bool ConfirmAndApplyImport(Window owner, AppDatabase database, IReadOnlyList<Holiday> imported)
    {
        var existing = database.LoadHolidays();
        var preview = database.ReplaceImportedHolidays(imported, applyChanges: false);
        var summary = HolidayChangeSummary.Build(existing, imported, preview.ManualConflicts);
        if (!summary.HasChanges && summary.ManualKept.Count == 0)
            return false;

        var dialog = new HolidayUpdateWindow(summary) { Owner = owner };
        if (dialog.ShowDialog() != true)
            return false;

        database.ReplaceImportedHolidays(imported, applyChanges: true);
        database.SaveChangeLog(
            "Ferien (Internetdaten)",
            $"{summary.Removed.Count} entfernt",
            $"{summary.Added.Count} neu",
            "automatisch", "Regel/Einstellung");
        return true;
    }

    private sealed record HolidayRow(Holiday Holiday)
    {
        public string FromText => Holiday.From.ToString("dd.MM.yyyy");
        public string ToText => Holiday.To.ToString("dd.MM.yyyy");
        public string Source => Holiday.Manual ? "Manuell" : "Internet";
    }
}

public sealed class HolidayUpdateWindow : Window
{
    public HolidayUpdateWindow(HolidayChangeSummary summary)
    {
        Title = "Ferien aktualisieren";
        Width = 560;
        Height = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        DialogStyle.Apply(this);

        static string Line(Holiday h) => $"{h.Name}: {h.From:dd.MM.yyyy}–{h.To:dd.MM.yyyy}";
        var lines = new List<string> { $"Unverändert: {summary.Unchanged}" };
        lines.Add($"Neu ({summary.Added.Count}):");
        lines.AddRange(summary.Added.Select(h => "  + " + Line(h)));
        lines.Add($"Entfernt ({summary.Removed.Count}):");
        lines.AddRange(summary.Removed.Select(h => "  − " + Line(h)));
        lines.Add($"Manuelle Einträge mit abweichenden Internetdaten – bleiben erhalten ({summary.ManualKept.Count}):");
        lines.AddRange(summary.ManualKept.Select(h => "  = " + Line(h)));

        var apply = DialogParts.Accent("Änderungen übernehmen");
        apply.Click += (_, _) => DialogResult = true;
        var cancel = new Button { Content = "Abbrechen", IsCancel = true };
        Content = DialogParts.Layout(
            DialogStyle.Header("Ferien aktualisieren", "Abgerufene Änderungen werden erst nach Bestätigung angewendet."),
            new ScrollViewer { Content = new TextBlock { Text = string.Join("\n", lines), TextWrapping = TextWrapping.Wrap } },
            DialogParts.ButtonRow(cancel, apply));
    }
}

public sealed class ChangeLogWindow : Window
{
    public ChangeLogWindow(IReadOnlyList<ChangeLogEntry> entries)
    {
        Title = "Änderungsprotokoll";
        Width = 900;
        Height = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        DialogStyle.Apply(this);
        var grid = DialogParts.ReadOnlyGrid(
            entries.Select(e => new
            {
                Zeit = e.ChangedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm"),
                e.Target,
                Alt = e.PreviousValue,
                Neu = e.NewValue,
                Art = e.ChangeKind,
                Quelle = e.Source
            }).ToList(),
            ("Zeitpunkt", "Zeit", 1.2), ("Zelle/Datensatz", "Target", 2), ("Vorher", "Alt", 1.3),
            ("Nachher", "Neu", 1.3), ("Art", "Art", 0.9), ("Quelle", "Quelle", 1.2));
        var close = new Button { Content = "Schließen", IsCancel = true, IsDefault = true };
        Content = DialogParts.Layout(
            DialogStyle.Header("Änderungsprotokoll", "Manuelle und automatische Änderungen (neueste zuerst)"),
            grid,
            DialogParts.ButtonRow(close));
    }
}
