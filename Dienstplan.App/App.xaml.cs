using System.Windows;

namespace Dienstplan.App;

public partial class App : Application
{
    public App()
    {
        DispatcherUnhandledException += (_, e) =>
        {
            MessageBox.Show(e.Exception.ToString(), "Unerwarteter Fehler", MessageBoxButton.OK, MessageBoxImage.Error);
            e.Handled = true;
        };
    }
}
