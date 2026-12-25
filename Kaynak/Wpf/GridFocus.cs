using System.Windows.Controls;

namespace YerelDisk.Wpf;

internal static class GridFocus
{
    // Focus only: the selection decides what the buttons act on, so it changes only when the user selects something.
    internal static void MoveTo(DataGrid grid, object? item)
    {
        if (item != null && grid.Columns.Count > 0)
        {
            var column = grid.ColumnFromDisplayIndex(0);
            grid.UpdateLayout(); grid.ScrollIntoView(item, column); grid.UpdateLayout();
            if (grid.ItemContainerGenerator.ContainerFromItem(item) is DataGridRow row && column.GetCellContent(row)?.Parent is DataGridCell cell && cell.Focus()) return;
        }
        grid.Focus();
    }
}
