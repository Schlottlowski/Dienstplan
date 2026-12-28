using System.Windows;
using System.Windows.Controls;
using Dienstplan.Core;

namespace Dienstplan.App;

// Kleiner Dialog "Zeiten anpassen" für eine Matrix-Zelle; leeres Feld = automatische Zeit.
public sealed class ShiftTimeCellWindow : Window
{
    private readonly TextBox _start = new();
    private readonly TextBox _end = new();
    private readonly ShiftTimeSpan _span;

    public TimeSpan? Start { get; private set; }
    public TimeSpan? End { get; private set; }

    public ShiftTimeCellWindow(string subtitle, ShiftTimeSpan span)
    {
        _span = span;
        Title = "Zeiten anpassen";
        Width = 380;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        DialogStyle.Apply(this);

        _start.Text = span.ManualStart?.ToString(@"hh\:mm") ?? "";
        _end.Text = span.ManualEnd?.ToString(@"hh\:mm") ?? "";

        var fields = new Grid();
        fields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        fields.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        fields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });
        AddRow(fields, 0, "Beginn", $"automatisch {span.AutoStart:hh\\:mm}", _start);
        AddRow(fields, 1, "Ende", $"automatisch {span.AutoEnd:hh\\:mm}", _end);

        var reset = new Button { Content = "Zurücksetzen", IsEnabled = span.HasOverride, ToolTip = "Beide Zeiten auf Standard" };
        reset.Click += (_, _) =>
        {
            Start = null;
            End = null;
            DialogResult = true;
        };
        var cancel = new Button { Content = "Abbrechen", IsCancel = true };
        var save = DialogParts.Accent("Übernehmen");
        save.IsDefault = true;
        save.Click += Save_Click;

        Content = new StackPanel
        {
            Margin = new Thickness(24, 20, 24, 20),
            Children =
            {
                DialogStyle.Header("Zeiten anpassen", subtitle),
                new Border { Style = (Style)FindResource("Card"), Child = fields },
                DialogParts.ButtonRow(reset, cancel, save)
            }
        };
        Loaded += (_, _) => _start.Focus();
    }

    private static void AddRow(Grid grid, int row, string label, string automatic, TextBox box)
    {
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var title = new TextBlock { Text = label, Margin = new Thickness(0, 6, 8, 6), VerticalAlignment = VerticalAlignment.Center };
        var hint = new TextBlock
        {
            Text = automatic,
            Style = (Style)Application.Current.FindResource("Caption"),
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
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
        if (!DialogParts.TryTime(_start.Text, out var start) || !DialogParts.TryTime(_end.Text, out var end))
        {
            MessageBox.Show(this, "Zeiten müssen im Format HH:mm eingegeben werden.", "Zeiten anpassen",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        Start = start == _span.AutoStart ? null : start;
        End = end == _span.AutoEnd ? null : end;
        DialogResult = true;
    }
}
