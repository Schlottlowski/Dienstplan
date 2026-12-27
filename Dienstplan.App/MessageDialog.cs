global using MessageBox = Dienstplan.App.MessageDialog;
using System.Windows;
using System.Windows.Controls;

namespace Dienstplan.App;

// Ersatz für MessageBox.Show im App-Design; gleiche Signatur und Rückgabewerte.
public sealed class MessageDialog : Window
{
    private MessageBoxResult _result;
    private readonly MessageBoxResult _closeResult;

    public static MessageBoxResult Show(
        string text,
        string caption,
        MessageBoxButton button = MessageBoxButton.OK,
        MessageBoxImage image = MessageBoxImage.None,
        MessageBoxResult defaultResult = MessageBoxResult.None)
        => Show(null, text, caption, button, image, defaultResult);

    public static MessageBoxResult Show(
        Window? owner,
        string text,
        string caption,
        MessageBoxButton button = MessageBoxButton.OK,
        MessageBoxImage image = MessageBoxImage.None,
        MessageBoxResult defaultResult = MessageBoxResult.None)
    {
        var main = Application.Current?.MainWindow;
        owner ??= main is { IsVisible: true } ? main : null;
        var dialog = new MessageDialog(text, caption, button, image, defaultResult);
        if (owner is not null && owner.IsVisible)
            dialog.Owner = owner;
        else
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        dialog.ShowDialog();
        return dialog._result;
    }

    private MessageDialog(string text, string caption, MessageBoxButton button, MessageBoxImage image, MessageBoxResult defaultResult)
    {
        Title = caption;
        Width = 460;
        MaxHeight = 640;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        DialogStyle.Apply(this);

        var buttons = button switch
        {
            MessageBoxButton.OK => new[] { MessageBoxResult.OK },
            MessageBoxButton.OKCancel => new[] { MessageBoxResult.OK, MessageBoxResult.Cancel },
            MessageBoxButton.YesNo => new[] { MessageBoxResult.Yes, MessageBoxResult.No },
            _ => new[] { MessageBoxResult.Yes, MessageBoxResult.No, MessageBoxResult.Cancel }
        };
        _closeResult = buttons.Contains(MessageBoxResult.Cancel) ? MessageBoxResult.Cancel
            : buttons.Contains(MessageBoxResult.No) ? MessageBoxResult.No
            : MessageBoxResult.OK;
        _result = _closeResult;
        if (defaultResult == MessageBoxResult.None || !buttons.Contains(defaultResult))
            defaultResult = buttons[0];

        var buttonControls = buttons.Select(result =>
        {
            var label = Label(result);
            var control = result == defaultResult ? DialogParts.Accent(label) : new Button { Content = label };
            control.MinWidth = 88;
            control.IsDefault = result == defaultResult;
            control.IsCancel = result == _closeResult;
            control.Click += (_, _) =>
            {
                _result = result;
                DialogResult = true;
            };
            return control;
        }).ToArray();

        var body = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }
        };
        Content = DialogParts.Layout(
            DialogStyle.Header(caption, Subtitle(image)),
            body,
            DialogParts.ButtonRow(buttonControls));
        Loaded += (_, _) => buttonControls.First(b => b.IsDefault).Focus();
    }

    private static string Subtitle(MessageBoxImage image) => image switch
    {
        MessageBoxImage.Error => "Fehler",
        MessageBoxImage.Warning => "Warnung",
        MessageBoxImage.Question => "Rückfrage",
        MessageBoxImage.Information => "Hinweis",
        _ => string.Empty
    };

    private static string Label(MessageBoxResult result) => result switch
    {
        MessageBoxResult.Yes => "Ja",
        MessageBoxResult.No => "Nein",
        MessageBoxResult.Cancel => "Abbrechen",
        _ => "OK"
    };
}
