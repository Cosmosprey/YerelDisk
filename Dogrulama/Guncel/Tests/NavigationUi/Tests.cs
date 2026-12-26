using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using YerelDisk;
using YerelDisk.Presentation;
using YerelDisk.Wpf;

// Browsing folders with the keyboard: where the focus, the selection and the scroll position are after the rows were replaced.
// Keys go through WPF's own input manager to the element that really has the focus, not to a chosen control.
internal static class NavigationUiTests
{
    static readonly List<string> log = [];
    static string output = "";
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); log.Add("PASS " + label); }
    static async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); }
    [STAThread]
    static int Main(string[] args)
    {
        output = Path.GetFullPath(args[0]); Directory.CreateDirectory(output);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/YerelDisk;component/Theme.xaml") });
        var errors = new StringWriter(); PresentationTraceSources.DataBindingSource.Listeners.Add(new TextWriterTraceListener(errors)); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        app.Startup += async (_, _) =>
        {
            int failures = 0;
            foreach (Func<View, Task> test in new Func<View, Task>[] { EnterAndReturn, FirstRow, EmptyFolder, OtherFocus, ScrollPosition, Sorting, EnterFocusedRow, EnterClosedRow, OtherButtons, Comparison, Treemap, Distribution })
            {
                if (args.Length > 1 && !args[1].Split(',').Contains(test.Method.Name)) continue;
                try { using var view = await View.Open(); await test(view); } catch (Exception ex) { failures++; log.Add("FAIL " + test.Method.Name + ": " + ex); }
            }
            PresentationTraceSources.DataBindingSource.Flush();
            if (errors.ToString().Length > 0) { failures++; log.Add("FAIL Binding errors: " + errors); }
            if (failures == 0) log.Add($"ALL CHECKS PASSED ({log.Count})");
            File.WriteAllLines(Path.Combine(output, "results.txt"), log); Console.WriteLine(log[^1]); app.Shutdown(failures == 0 ? 0 : 1);
        };
        return app.Run();
    }
    static void Screenshot(Window window, string name)
    {
        var area = (FrameworkElement)window.Content; var dpi = VisualTreeHelper.GetDpi(area);
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(area.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(area.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bitmap.Render(area); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap)); using var stream = File.Create(Path.Combine(output, name + ".png")); png.Save(stream);
    }
    // Windows takes the keyboard focus away when somebody activates another window during the run, and every key would go nowhere.
    // The test window ignores that message (WM_KILLFOCUS); focus that the application itself loses is still seen.
    static void KeepKeyboardFocus(Window window)
        => ((HwndSource)PresentationSource.FromVisual(window)!).AddHook((nint _, int message, nint _, nint _, ref bool handled) => { if (message == 0x0008) handled = true; return 0; });
    static async Task EnterAndReturn(View v)
    {
        await v.FocusRow("klasör-05"); Check(v.FocusedRow == "klasör-05" && v.Selected == "klasör-05", "A row has the focus and the selection before Enter");
        await v.Press(Key.Enter, @"C:\gez\klasör-05");
        Check(v.FocusedRow == "alt-00" && v.Selected == null, "Entering a folder moves the focus to its first row without selecting it");
        Check(v.Model.PopulationTarget?.Name == "klasör-05" && v.Model.RefreshTargetNotice.Contains("açık klasör"), "Refresh folder and File structure still mean the opened folder");
        var row = v.Row("alt-00")!; Check(row.BorderThickness.Top > 0 && row.BorderBrush is SolidColorBrush { Color: var edge } && edge == ((SolidColorBrush)Application.Current.Resources["Accent"]).Color, "The focused row that is not selected is marked");
        v.Window.UpdateLayout(); Check(v.Viewer.ScrollableWidth == 0, "The mark does not make the table wider than its area"); Screenshot(v.Window, "focused-first-row");
        await v.Press(Key.Down); Check(v.FocusedRow == "alt-01" && v.Selected == "alt-01" && v.Row("alt-01")!.BorderThickness.Top == 0, "Arrow keys continue from the first row; a selected row needs no extra mark");
        await v.AltUp(@"C:\gez"); Check(v.Selected == "klasör-05" && v.FocusedRow == "klasör-05" && v.InView("klasör-05"), "Going up selects and focuses the folder that was left");
        await v.Press(Key.Down); Check(v.Selected == "klasör-06" && v.FocusedRow == "klasör-06", "Arrow keys continue from the folder that was left");
    }
    static async Task FirstRow(View v)
    {
        await v.FocusRow("klasör-05"); await v.Press(Key.Enter, @"C:\gez\klasör-05"); await v.Press(Key.Enter, @"C:\gez\klasör-05\alt-00");
        Check(v.FocusedRow == "derin" && v.Selected == null, "Enter opens the focused first row although it is not selected");
        await v.AltUp(@"C:\gez\klasör-05"); await v.AltUp(@"C:\gez"); Check(v.Selected == "klasör-05" && v.FocusedRow == "klasör-05", "Going up twice returns to the first folder");
    }
    static async Task EmptyFolder(View v)
    {
        await v.FocusRow("klasör-03"); await v.Press(Key.Enter, @"C:\gez\klasör-03"); Check(v.Model.Rows.Count == 0 && v.Window.ResultsGrid.IsKeyboardFocusWithin, "A folder without subfolders keeps the focus in the empty list");
        await v.AltUp(@"C:\gez"); Check(v.Selected == "klasör-03" && v.FocusedRow == "klasör-03", "Going up from an empty list returns to the folder that was left");
    }
    static async Task OtherFocus(View v)
    {
        await v.FocusRow("klasör-05"); await v.Press(Key.Enter, @"C:\gez\klasör-05");
        v.Window.SearchBox.Focus(); await Idle(); v.UpButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await v.Settle(@"C:\gez");
        Check(v.Window.SearchBox.IsKeyboardFocused && v.Selected == "klasör-05" && v.InView("klasör-05"), "Going up selects the folder that was left but does not take the focus from the search box");
        await v.FocusRow("klasör-07"); var opening = v.Press(Key.Enter, @"C:\gez\klasör-07"); v.Window.SearchBox.Focus(); await opening;
        Check(v.Window.SearchBox.IsKeyboardFocused, "Focus that moved to the search box while the folder opened stays there");
        v.UpButton.Focus(); await Idle(); v.UpButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await v.Settle(@"C:\gez"); Check(!v.Window.ResultsGrid.IsKeyboardFocusWithin, "Going up with the button does not move the focus into the list");
    }
    static async Task ScrollPosition(View v)
    {
        v.Viewer.ScrollToVerticalOffset(760); await Idle(); Check(v.Viewer.VerticalOffset == 760 && !v.InView("klasör-00"), "The list is scrolled down before a folder is opened");
        await v.DoubleClick("klasör-22", @"C:\gez\klasör-22"); Check(v.Viewer.VerticalOffset == 0 && v.InView("alt-00"), "A folder opened with the mouse starts at its largest subfolder");
        v.UpButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await v.Settle(@"C:\gez"); Check(v.Selected == "klasör-22" && v.InView("klasör-22"), "Going up scrolls to the folder that was left");
        await v.FocusRow("klasör-40"); Check(v.Viewer.VerticalOffset > 0, "The list is scrolled down before Enter"); await v.Press(Key.Enter, @"C:\gez\klasör-40"); Check(v.Viewer.VerticalOffset == 0 && v.InView("alt-00"), "A folder opened with the keyboard starts at its largest subfolder");
    }
    static async Task Sorting(View v)
    {
        await v.FocusRow("klasör-02"); await v.Sort("Name"); Check(v.Model.SortKey == "Name" && v.Selected == "klasör-02" && v.InView("klasör-02") && v.FocusedRow == "klasör-02", "A selected row that is still in view keeps the focus after sorting");
        await v.Press(Key.Down); Check(v.Selected == "klasör-03", "Arrow keys work right after sorting");
        await v.FocusRow("klasör-20"); v.Viewer.ScrollToTop(); await Idle(); await v.Sort("Size");
        Check(v.Viewer.VerticalOffset == 0 && v.Selected == "klasör-20" && !v.InView("klasör-20"), "Sorting does not scroll to a selected row that is out of view");
        Check(v.FocusedRow == "klasör-00", "The first visible row takes the focus instead");
        v.Window.SearchBox.Focus(); await Idle(); await v.Sort("Name"); Check(v.Window.SearchBox.IsKeyboardFocused, "Sorting does not take the focus from the search box");
    }
    // After sorting, the focus can be on another row than the selection. Enter means the row that the user sees marked.
    static async Task EnterFocusedRow(View v)
    {
        await v.FocusRow("klasör-20"); v.Viewer.ScrollToTop(); await Idle(); await v.Sort("Name");
        Check(v.Selected == "klasör-20" && v.FocusedRow == "klasör-00", "Sorting leaves the selection out of view and the focus on the first visible row");
        await v.Press(Key.Enter, @"C:\gez\klasör-00"); Check(v.FocusedRow == "alt-00" && v.Selected == null, "Enter opens the focused row, not the selected one");
        await v.AltUp(@"C:\gez"); Check(v.Selected == "klasör-00" && v.FocusedRow == "klasör-00", "Going up returns to the folder that was opened");
    }
    // A folder without a measurement cannot be opened. Enter must not move on to the next row either: a second Enter would open that one.
    static async Task EnterClosedRow(View v)
    {
        await v.FocusRow("klasör-10"); await v.Press(Key.Enter, @"C:\gez\klasör-10"); await v.Sort("Name"); await v.FocusRow("aa-kapalı");
        await v.Press(Key.Enter); await v.Press(Key.Enter); await v.Settle(@"C:\gez\klasör-10");
        Check(v.Selected == "aa-kapalı" && v.FocusedRow == "aa-kapalı", "Enter on a folder that cannot be opened stays on its row");
    }
    static async Task Comparison(View v)
    {
        await v.Window.InspectComparisonFolderAsync(v.Model.Scan!, @"C:\gez\klasör-09"); await v.Settle(@"C:\gez\klasör-09");
        Check(v.FocusedRow == "alt-00" && v.Selected == null, "A folder opened from the comparison window has the focus on its first row"); await v.Press(Key.Down); Check(v.Selected == "alt-01", "Arrow keys work right after the comparison window");
    }
    static async Task Treemap(View v)
    {
        v.Window.TreemapModeButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await v.Settle(@"C:\gez");
        Keyboard.Focus(v.Tile("klasör-04")); await Idle(); Check(v.FocusedTile == "klasör-04" && v.Selected == null, "A tile can take the focus without being selected");
        await v.Press(Key.Space); Check(v.Selected == "klasör-04" && v.FocusedTile == "klasör-04" && v.Tile("klasör-04").BorderThickness.Left == 2, "Space selects the focused tile like a click");
        await v.Press(Key.Right); Check(v.FocusedTile is { } next && next != "klasör-04" && v.Selected == "klasör-04", "Arrow keys move between the tiles and keep the selection"); Keyboard.Focus(v.Tile("klasör-04")); await Idle();
        v.Window.Width = 1300; await Idle(); Check(v.FocusedTile == "klasör-04", "Resizing the window keeps the focus on the same tile");
        await v.Press(Key.Enter, @"C:\gez\klasör-04"); Check(v.FocusedTile == "alt-00" && v.Selected == null, "Entering a folder moves the focus to its first tile without selecting it");
        await v.AltUp(@"C:\gez"); Check(v.Selected == "klasör-04" && v.FocusedTile == "klasör-04", "Going up selects and focuses the tile that was left");
        Keyboard.Focus(v.Tile("klasör-03")); await v.Press(Key.Enter, @"C:\gez\klasör-03"); Check(v.Window.TreemapChart.IsKeyboardFocusWithin, "A folder without subfolders keeps the focus in the map");
        await v.AltUp(@"C:\gez"); Check(v.FocusedTile == "klasör-03", "Going up from it returns to its tile");
        v.Window.SearchBox.Focus(); await Idle(); v.UpButton.IsEnabled = true; await v.Model.EnterAsync(v.Folder("klasör-05")); v.UpButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await v.Settle(@"C:\gez");
        Check(v.Window.SearchBox.IsKeyboardFocused && v.Selected == "klasör-05", "The map does not take the focus from the search box");
    }

    static async Task Distribution(View v)
    {
        v.Window.DistributionModeButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await v.Settle(@"C:\gez");
        Keyboard.Focus(v.Arrow("klasör-04")); await Idle(); Check(v.FocusedArrow == "klasör-04", "The arrow of a bar can take the focus");
        await v.Press(Key.Enter, @"C:\gez\klasör-04"); Check(v.FocusedArrow == "alt-00" && v.Selected == null, "Entering a folder from its bar moves the focus to the arrow of the first bar without selecting it");
        await v.Press(Key.Enter, @"C:\gez\klasör-04\alt-00"); Check(v.FocusedArrow == "derin", "So Enter leads on, level by level");
        await v.AltUp(@"C:\gez\klasör-04"); await v.AltUp(@"C:\gez"); Check(v.Selected == "klasör-04" && v.FocusedArrow == "klasör-04", "Going up selects and focuses the bar that was left");
        Keyboard.Focus(v.Arrow("klasör-03")); await v.Press(Key.Enter, @"C:\gez\klasör-03"); Check(v.Window.DistributionChart.IsKeyboardFocusWithin, "A folder without subfolders keeps the focus in the chart");
        await v.AltUp(@"C:\gez"); Check(v.FocusedArrow == "klasör-03", "Going up from it returns to its bar");
        v.Window.SearchBox.Focus(); await Idle(); await v.Model.EnterAsync(v.Folder("klasör-05")); v.UpButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await v.Settle(@"C:\gez"); Check(v.Window.SearchBox.IsKeyboardFocused && v.Selected == "klasör-05", "The chart does not take the focus from the search box");
    }

    // WPF reports a double-click of every button. Only the left one opens something.
    static async Task OtherButtons(View v)
    {
        foreach (var button in new[] { MouseButton.Right, MouseButton.Middle }) { v.Grid.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, button) { RoutedEvent = Control.MouseDoubleClickEvent, Source = v.Row("klasör-00") }); await v.Settle(v.Model.FolderPath); await Idle(); Check(v.Model.FolderPath == @"C:\gez", $"A double-click with the {button.ToString().ToLowerInvariant()} button does not open a folder"); }
        await v.DoubleClick("klasör-00", @"C:\gez\klasör-00"); Check(true, "One with the left button does");
    }
    sealed class View : IDisposable
    {
        internal WorkspaceViewModel Model { get; } = new(new Fake());
        internal MainWindow Window { get; private set; } = null!;
        internal static async Task<View> Open()
        {
            var v = new View(); v.Window = new MainWindow(v.Model) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -24000, Top = 0, Width = 1400, Height = 800, ShowInTaskbar = false, ShowActivated = false };
            v.Window.Show(); KeepKeyboardFocus(v.Window); v.Model.Roots.Add(@"C:\gez"); await v.Model.ScanAsync(); await v.Settle(@"C:\gez"); return v;
        }
        public void Dispose() { Window.Close(); Model.Dispose(); }
        internal DataGrid Grid => Window.ResultsGrid;
        internal ScrollViewer Viewer => (ScrollViewer)Grid.Template.FindName("DG_ScrollViewer", Grid);
        internal Button UpButton => Descendants<Button>(Window).Single(b => Equals(b.Content, "↑"));
        internal string? Selected => (Model.SelectedRow as FolderEntry)?.Name;
        internal string? FocusedRow => Keyboard.FocusedElement is DependencyObject focus && Grid.IsKeyboardFocusWithin && ItemsControl.ContainerFromElement(Grid, focus) is DataGridRow { Item: FolderEntry folder } ? folder.Name : null;
        internal string? FocusedTile => Keyboard.FocusedElement is Border { Tag: TreemapTile tile } ? tile.Segment.Folder?.Name : null;
        internal Button Arrow(string name) { Window.UpdateLayout(); return Descendants<Button>(Window.DistributionChart).Single(b => Equals(b.Content, "→") && b.DataContext is DistributionSegment segment && segment.Folder?.Name == name); }
        internal string? FocusedArrow => Keyboard.FocusedElement is Button { Content: "→", DataContext: DistributionSegment segment } ? segment.Folder?.Name : null;
        internal FolderEntry Folder(string name) => Model.Rows.OfType<FolderEntry>().Single(f => f.Name == name);
        internal DataGridRow? Row(string name) => Grid.ItemContainerGenerator.ContainerFromItem(Folder(name)) as DataGridRow;
        internal Border Tile(string name) => Window.TreemapChart.MapCanvas.Children.OfType<Border>().Single(b => b.Tag is TreemapTile tile && tile.Segment.Folder?.Name == name);
        internal bool InView(string name)
        {
            Window.UpdateLayout(); if (Row(name) is not { IsVisible: true } row) return false;
            double top = row.TranslatePoint(new Point(0, 0), Grid).Y; return top >= Grid.ColumnHeaderHeight - 1 && top + row.ActualHeight <= Grid.ColumnHeaderHeight + Viewer.ViewportHeight + 4;
        }
        internal async Task Settle(string folder)
        {
            for (int i = 0; i < 80 && (Model.IsRefreshing || Model.IsBusy || Model.FolderPath != folder || Model.AppliedQuery?.Folder?.Path != folder); i++) { await Task.Delay(15); await Idle(); }
            await Idle(); Window.UpdateLayout(); if (Model.FolderPath != folder) throw new Exception($"Expected {folder}, open folder is {Model.FolderPath}");
        }
        internal async Task FocusRow(string name)
        {
            Model.SelectedRow = Folder(name); Grid.ScrollIntoView(Model.SelectedRow); await Idle(); Window.UpdateLayout();
            Keyboard.Focus(Descendants<DataGridCell>(Row(name)!).First()); await Idle();
        }
        internal async Task Sort(string key)
        {
            var header = Descendants<DataGridColumnHeader>(Grid).First(h => h.Column?.SortMemberPath == key);
            typeof(ButtonBase).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(header, null); await Settle(Model.FolderPath);
        }
        internal async Task DoubleClick(string name, string opens)
        {
            Grid.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = Control.MouseDoubleClickEvent, Source = Descendants<DataGridCell>(Row(name)!).First() });
            await Settle(opens);
        }
        internal async Task Press(Key key, string? opens = null) { Send(key, false); if (opens != null) await Settle(opens); else await Idle(); }
        internal async Task AltUp(string opens) { Send(Key.Up, true); await Settle(opens); }
        void Send(Key key, bool alt)
        {
            var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(Window)!, Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            // With Alt held Windows sends a system key; WPF marks it with this internal method.
            if (alt) typeof(KeyEventArgs).GetMethod("MarkSystem", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(args, null);
            InputManager.Current.ProcessInput(args);
        }
        static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) { var child = VisualTreeHelper.GetChild(root, i); if (child is T match) yield return match; foreach (var nested in Descendants<T>(child)) yield return nested; }
        }
    }
    sealed class Fake : IScanService
    {
        public string[] NormalizeRoots(IEnumerable<string> roots) => roots.ToArray();
        public Task<ScanOutcome> ScanAsync(ScanRequest request, IProgress<ScanProgress>? progress, CancellationToken token)
        {
            FolderEntry Add(FolderEntry parent, string name, long size) { var folder = new FolderEntry(parent.Path + "\\" + name, parent) { LogicalBytes = size, AllocatedBytes = size, FileCount = 1 }; parent.Children.Add(folder); return folder; }
            var root = new FolderEntry(@"C:\gez", null) { LogicalBytes = 1_000_000, FileCount = 100 };
            for (int i = 0; i < 60; i++)
            {
                var folder = Add(root, "klasör-" + i.ToString("00"), 20_000 - i * 200); if (i == 3) continue; // klasör-03 has no subfolders.
                for (int k = 0; k < 40; k++) { var child = Add(folder, "alt-" + k.ToString("00"), 400 - k * 5); if (k == 0) Add(child, "derin", 100); }
                if (i == 10) Add(folder, "aa-kapalı", 0).Measurement = MeasurementState.Unknown;
            }
            return Task.FromResult(new ScanOutcome(new ScanResult(root) { Folders = 2500 }, []));
        }
    }
}
