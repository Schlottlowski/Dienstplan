using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace Dienstplan.App;

// Dropdown-Zellen in DataGrids: ein Klick öffnet die Auswahl, ein Klick auf einen Wert übernimmt ihn.
public static class DataGridComboBehavior
{
    public static void Attach(DataGrid grid)
        => grid.PreviewMouseLeftButtonDown += (_, e) => OnPreviewMouseLeftButtonDown(grid, e);

    private static void OnPreviewMouseLeftButtonDown(DataGrid grid, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject source)
            return;

        var cell = FindAncestor<DataGridCell>(source);
        if (cell is null || cell.IsEditing || cell.IsReadOnly ||
            cell.Column is not DataGridComboBoxColumn ||
            FindAncestor<DataGridColumnHeader>(source) is not null ||
            FindAncestor<Button>(source) is not null)
            return;

        e.Handled = true;
        grid.SelectedItem = cell.DataContext;
        grid.CurrentCell = new DataGridCellInfo(cell);
        cell.Focus();
        if (!grid.BeginEdit())
            return;

        grid.Dispatcher.BeginInvoke(() =>
        {
            if (FindDescendant<ComboBox>(cell) is { } combo)
            {
                combo.Focus();
                combo.DropDownClosed += (_, _) => grid.Dispatcher.BeginInvoke(() =>
                {
                    if (cell.IsEditing)
                        grid.CommitEdit(DataGridEditingUnit.Cell, true);
                }, DispatcherPriority.Background);
                combo.IsDropDownOpen = true;
            }
        }, DispatcherPriority.Input);
    }

    private static T? FindAncestor<T>(DependencyObject? element) where T : DependencyObject
    {
        while (element is not null and not T)
            element = element is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(element)
                : LogicalTreeHelper.GetParent(element);
        return element as T;
    }

    private static T? FindDescendant<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match)
                return match;
            if (FindDescendant<T>(child) is { } nested)
                return nested;
        }
        return null;
    }
}
