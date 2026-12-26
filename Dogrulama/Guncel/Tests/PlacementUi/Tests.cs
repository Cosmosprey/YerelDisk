using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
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

// Window sizes on small and scaled screens. Sizes are in WPF units, so a 1920x1080 screen at 150% is 1280x720 minus a 48-unit taskbar.
internal static class PlacementUiTests
{
    static readonly List<string> log = [];
    static string output = "";
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); log.Add("PASS " + label); }
    static async Task Idle() => await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
    static readonly (string Name, double Width, double Height, bool Small)[] Screens =
    [
        ("1920x1080 100%", 1920, 1032, false), ("1920x1080 125%", 1536, 816, false), ("1920x1080 150%", 1280, 672, true),
        ("1920x1080 175%", 1920 / 1.75, 1080 / 1.75 - 48, true), ("1366x768 100%", 1366, 720, true)
    ];
    [STAThread]
    static int Main(string[] args)
    {
        output = Path.GetFullPath(args[0]); Directory.CreateDirectory(output);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/YerelDisk;component/Theme.xaml") });
        var errors = new StringWriter(); PresentationTraceSources.DataBindingSource.Listeners.Add(new TextWriterTraceListener(errors)); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        EventManager.RegisterClassHandler(typeof(MainWindow), FrameworkElement.LoadedEvent, new RoutedEventHandler(AnySize));
        EventManager.RegisterClassHandler(typeof(MainWindow), FrameworkElement.LoadedEvent, new RoutedEventHandler(Hide));
        app.Startup += async (_, _) =>
        {
            int failures = 0;
            foreach (Func<Task> test in new Func<Task>[] { Sidebar, SmallScreen, SecondaryWindows, DetailsWidth, DetailsLeaveRoom, HeaderLines, SortArrows, Titles, ColumnWidths, ColumnWidthsInUse, SessionOnly, RestoredSize })
            {
                if (args.Length > 1 && !args[1].Split(',').Contains(test.Method.Name)) continue;
                try { await test(); } catch (Exception ex) { failures++; log.Add("FAIL " + test.Method.Name + ": " + ex); }
            }
            PresentationTraceSources.DataBindingSource.Flush();
            if (errors.ToString().Length > 0) { failures++; log.Add("FAIL Binding errors: " + errors); }
            if (failures == 0) log.Add($"ALL CHECKS PASSED ({log.Count})");
            File.WriteAllLines(Path.Combine(output, "results.txt"), log); Console.WriteLine(log[^1]); app.Shutdown(failures == 0 ? 0 : 1);
        };
        return app.Run();
    }
    static Rect Bounds(FrameworkElement element, Visual window) => element.TransformToAncestor(window).TransformBounds(new Rect(element.RenderSize));
    // Visible as a whole, above the fixed buttons at the bottom of the sidebar, and the target of a click at its centre.
    static bool Reachable(MainWindow window, FrameworkElement element)
    {
        window.UpdateLayout(); var box = Bounds(element, window); var language = Bounds(window.LanguageButton, window);
        return box.Bottom <= language.Top + .5 && box.Top >= 0
            && window.InputHitTest(new Point(box.X + box.Width / 2, box.Y + box.Height / 2)) is DependencyObject hit && (ReferenceEquals(hit, element) || element.IsAncestorOf(hit));
    }
    static async Task Sidebar()
    {
        using var model = new WorkspaceViewModel(new Fake());
        var window = new MainWindow(model) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -24000, Top = 0, ShowInTaskbar = false, ShowActivated = false }; window.Show();
        // Another window that is activated during the run must not take the keyboard focus from this one (WM_KILLFOCUS).
        ((HwndSource)PresentationSource.FromVisual(window)!).AddHook((nint _, int message, nint _, nint _, ref bool handled) => { if (message == 0x0008) handled = true; return 0; });
        model.Roots.Add(@"C:\example"); await model.ScanAsync();
        foreach (var screen in Screens)
            foreach (bool maximized in new[] { false, true })
            {
                var layout = WindowPlacement.Calculate(new Rect(0, 0, screen.Width, screen.Height), 1480, 940, 940, 680);
                window.MinWidth = layout.MinWidth; window.MinHeight = layout.MinHeight;
                window.Width = maximized ? screen.Width : layout.Bounds.Width; window.Height = maximized ? screen.Height : layout.Bounds.Height;
                await Idle(); window.UpdateLayout(); string label = $"{screen.Name}{(maximized ? ", maximized" : "")} ({window.ActualWidth:F0}x{window.ActualHeight:F0})";
                window.FoldersNav.BringIntoView(); await Idle(); Check(Reachable(window, window.FoldersNav), "The first page is reachable in the sidebar: " + label);
                for (int i = 0; i < 4; i++) { window.IssuesNav.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, -120) { RoutedEvent = Mouse.MouseWheelEvent }); await Idle(); }
                Check(Reachable(window, window.SettingsNav), "Settings is reachable with the mouse: " + label);
                window.FoldersNav.Focus(); await Idle(); Check(Reachable(window, window.FoldersNav), "Going back to the first page scrolls up again: " + label); window.SettingsNav.Focus(); await Idle();
                Check(Reachable(window, window.SettingsNav), "Settings comes into view with the keyboard focus: " + label);
                Check(window.LanguageButton.IsVisible && Bounds(window.LanguageButton, window).Bottom < window.ActualHeight, "The fixed buttons below the pages stay inside the window: " + label);
                if (!maximized) Screenshot(window, screen.Name.Replace("%", "").Replace(' ', '-'));
            }
        window.Close();
    }
    static void Screenshot(Window window, string name)
    {
        var area = (FrameworkElement)window.Content; var dpi = VisualTreeHelper.GetDpi(area);
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(area.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(area.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bitmap.Render(area); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap)); using var stream = File.Create(Path.Combine(output, name + ".png")); png.Save(stream);
    }
    // Below the designed minimum height the table has almost no room, so the main window uses the whole screen there.
    static Task SmallScreen()
    {
        foreach (var screen in Screens)
            Check(WindowPlacement.IsSmall(new Rect(0, 0, screen.Width, screen.Height), 940, 680) == screen.Small, $"{screen.Name}: the main window opens {(screen.Small ? "maximized" : "at its normal size")}");
        var area = SystemParameters.WorkArea;
        foreach (bool small in new[] { true, false })
        {
            using var model = new WorkspaceViewModel(new Fake()); var window = new MainWindow(model) { MinHeight = small ? area.Height : 300, MinWidth = 300, ShowInTaskbar = false };
            new WindowInteropHelper(window).EnsureHandle(); var state = window.WindowState; double height = window.Height; window.Close();
            Check(state == (small ? WindowState.Maximized : WindowState.Normal) && height <= area.Height, small ? "A window that would be lower than its design opens maximized and keeps a size that fits when restored" : "A window that fits is not maximized");
        }
        var details = new DetailsWindow(new SelectionDetails("", "", "", [], "")) { MinHeight = area.Height, ShowInTaskbar = false }; new WindowInteropHelper(details).EnsureHandle();
        Check(details.WindowState == WindowState.Normal, "Secondary windows are fitted, never maximized"); details.Close(); return Task.CompletedTask;
    }
    // Creates the native window without showing it: that is when the size is fitted to the screen.
    static Rect Fit(Window window)
    {
        window.Width = 4000; window.Height = 4000; window.ShowInTaskbar = false; new WindowInteropHelper(window).EnsureHandle();
        var result = new Rect(window.Left, window.Top, window.Width, window.Height); window.Close(); return result;
    }
    static async Task SecondaryWindows()
    {
        using var model = new WorkspaceViewModel(new Fake()); model.Roots.Add(@"C:\example"); await model.ScanAsync(); model.SelectedRow = model.Rows[0]; var scan = model.Scan!;
        foreach (var create in new Func<Window>[]
        {
            () => new PopulationWindow(scan, scan.Root), () => new ComparisonWindow(scan, DateTimeOffset.Now, ReferenceLibrary.Load(null)), () => new ReferenceLibraryWindow(ReferenceLibrary.Load(null)),
            () => new DetailsWindow(model.Details), () => new ProfilesWindow(new ScanProfiles(), model.Roots, model.Exclusions), () => new RootsWindow(model.Roots, model.NormalizeRoots, model.Exclusions, () => new ScanProfiles())
        })
        {
            var window = create(); string name = window.GetType().Name; var area = SystemParameters.WorkArea; var bounds = Fit(window);
            Check(bounds.Width <= area.Width && bounds.Height <= area.Height && area.Contains(bounds), $"{name} opens inside the work area ({bounds.Width:F0}x{bounds.Height:F0} of {area.Width:F0}x{area.Height:F0})");
        }
    }
    static async Task<MainWindow> Open(WorkspaceViewModel model, double width = 1480, double height = 940, AppearancePreferences? preferences = null)
    {
        wanted = new Size(width, height);
        var window = new MainWindow(model, preferences) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -24000, Top = 0, ShowInTaskbar = false, ShowActivated = false }; window.Show();
        model.Roots.Add(@"C:\example"); await model.ScanAsync(); await Idle(); window.UpdateLayout(); if (Math.Abs(window.ActualWidth - width) > 1) throw new Exception($"The window is {window.ActualWidth} wide instead of {width}"); return window;
    }
    // Windows keeps a window not much larger than the screen, and these tests must not depend on the screen of the machine. The limit is
    // raised before WPF reads it (WM_GETMINMAXINFO, ptMaxTrackSize), also for a window that the application opens itself.
    static Size? wanted;
    static readonly SubclassProc raiseLimit = (window, message, wide, limits, _, _) => { if (message == 0x0024) { Marshal.WriteInt32(limits, 32, 20000); Marshal.WriteInt32(limits, 36, 20000); } return DefSubclassProc(window, message, wide, limits); };
    static void AnySize(object sender, RoutedEventArgs e)
    {
        if (wanted is not { } size || !ReferenceEquals(sender, e.OriginalSource)) return;
        var window = (MainWindow)sender; SetWindowSubclass(new WindowInteropHelper(window).Handle, raiseLimit, 1, 0); window.Width = size.Width - 1; window.Width = size.Width; window.Height = size.Height;
    }
    delegate nint SubclassProc(nint window, uint message, nint wide, nint limits, nuint id, nuint data);
    [DllImport("comctl32.dll")] static extern bool SetWindowSubclass(nint window, SubclassProc proc, nuint id, nuint data);
    [DllImport("comctl32.dll")] static extern nint DefSubclassProc(nint window, uint message, nint wide, nint limits);
    // The mouse on a splitter or on the edge of a column header, as WPF reports it to them.
    static async Task Drag(Thumb handle, double distance)
    {
        handle.RaiseEvent(new DragStartedEventArgs(0, 0)); handle.RaiseEvent(new DragDeltaEventArgs(distance, 0)); handle.RaiseEvent(new DragCompletedEventArgs(distance, 0, false)); await Idle(); Window.GetWindow(handle)?.UpdateLayout();
    }
    static async Task DragColumn(MainWindow window, string key, double distance)
    {
        var header = Descendants<DataGridColumnHeader>(window.ResultsGrid).Single(header => header.Column?.SortMemberPath == key);
        await Drag((Thumb)header.Template.FindName("PART_RightHeaderGripper", header), distance);
    }
    static double Column(MainWindow window, string key) => Math.Round(window.ResultsGrid.Columns.Single(column => column.SortMemberPath == key).ActualWidth);
    static double Details(MainWindow window) { window.UpdateLayout(); return Math.Round(window.DetailsCard.ActualWidth); }
    static double List(MainWindow window) { window.UpdateLayout(); return Math.Round(window.TableCard.ActualWidth); }
    static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) { var child = VisualTreeHelper.GetChild(root, i); if (child is T match) yield return match; foreach (var nested in Descendants<T>(child)) yield return nested; }
    }

    // Nearly everything the user does fits the page again. The width that was dragged must survive all of it.
    static async Task DetailsWidth()
    {
        using var model = new WorkspaceViewModel(new Fake()); var window = await Open(model); var missed = new List<string>();
        Check(Details(window) == 310, "The details start at their usual width"); await Drag(window.DetailSplitter, -150); Check(Details(window) == 460, "The splitter makes them wider");
        async Task After(string what, Func<Task> action) { await action(); await Idle(); if (Details(window) != 460) missed.Add($"{what}: {Details(window)}"); }
        await After("search", () => { window.SearchBox.Text = "folder"; return window.PendingView; }); await After("end of the search", () => { window.SearchBox.Text = ""; return window.PendingView; });
        await After("sorting", () => model.SortAsync("Name")); await After("one unit smaller", () => { window.Width -= 1; return Task.CompletedTask; });
        await After("opening a folder", () => model.EnterAsync(model.Rows.OfType<FolderEntry>().First(folder => folder.Children.Count > 0))); await After("going up", () => model.GoUpAsync());
        foreach (var presentation in new[] { FolderPresentation.Distribution, FolderPresentation.Treemap, FolderPresentation.Table }) await After(presentation.ToString(), () => model.SetFolderPresentationAsync(presentation));
        foreach (var view in new[] { WorkspaceView.Files, WorkspaceView.Review, WorkspaceView.Issues, WorkspaceView.Settings, WorkspaceView.Folders }) await After(view.ToString(), async () => { await window.NavigateAsync(view); if (view == WorkspaceView.Settings) { await Idle(); await window.NavigateAsync(WorkspaceView.Folders); } });
        await After("measuring again", () => model.RemeasureAsync()); await After("an error", () => { model.ShowError("Örnek hata"); return Task.CompletedTask; }); await After("the theme", () => { window.SetTheme(true); window.SetTheme(false); return Task.CompletedTask; });
        Check(missed.Count == 0, missed.Count == 0 ? "They keep it when the page is fitted again" : "The details lost their width after " + string.Join(", ", missed));
        window.Width = 1100; await Idle(); window.UpdateLayout(); Check(!window.DetailsCard.IsVisible && List(window) >= 800, "A narrow window hides them and gives the list all the room"); window.Width = 1480; await Idle(); Check(Details(window) == 460, "They come back as wide as they were");
        window.DetailSplitter.Focus(); window.DetailSplitter.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!, 0, Key.Right) { RoutedEvent = UIElement.KeyDownEvent }); await Idle(); double byKey = Details(window);
        await model.SortAsync("Size"); await Idle(); Check(byKey < 460 && Details(window) == byKey, $"A width set with the arrow keys is kept as well ({byKey})");
        window.Close();
    }

    // The list keeps the room that it has today in the narrowest window that shows the details beside it.
    static async Task DetailsLeaveRoom()
    {
        using var model = new WorkspaceViewModel(new Fake()); var window = await Open(model, 1900, 1000); await Drag(window.DetailSplitter, -500); double wide = Details(window); Check(wide == 810, $"In a wide window there is room for wide details ({wide})");
        foreach (var (name, width, height) in new[] { ("1920x1080 125%", 1536d, 816d), ("1920x1080 150%, maximized", 1280d, 672d), ("the narrowest window with details", 1220d, 680d) })
        {
            window.MinHeight = 600; window.Width = width; window.Height = height; await Idle(); Screenshot(window, "details-" + width); log.Add($"{name}: liste {List(window)}, panel {Details(window)}");
            Check(window.DetailsCard.IsVisible && List(window) >= 600 && Details(window) >= 240 && Within(window), $"They leave the list its room: {name}");
            await Drag(window.DetailSplitter, -400); Check(List(window) >= 600 && Within(window), $"The splitter stops there as well: {name}");
            await Drag(window.DetailSplitter, 900); Check(Details(window) >= 240 && Within(window), $"The details cannot be pushed out of the window: {name}"); await Drag(window.DetailSplitter, -900);
        }
        window.Width = 940; window.Height = 680; await Idle(); Check(!window.DetailsCard.IsVisible && window.CompactSelectionActions.IsVisible && List(window) >= 640 && Within(window), $"The smallest window has the list alone ({List(window)})");
        window.Close();
        using var second = new WorkspaceViewModel(new Fake()); var other = await Open(second, 1900, 1000); await Drag(other.DetailSplitter, -500); other.Width = 1280; await Idle(); double narrow = Details(other); other.Width = 1900; await Idle();
        Check(narrow < 810 && Details(other) == 810, $"A window that was only narrow for a while does not change what the user chose ({narrow})"); other.Close();

        static bool Within(MainWindow window) { window.UpdateLayout(); var area = (FrameworkElement)window.Content; return Bounds(window.TableCard, area).Right <= area.ActualWidth && (!window.DetailsCard.IsVisible || Bounds(window.DetailsCard, area).Right <= area.ActualWidth && Bounds(window.DetailsCard, area).Left >= Bounds(window.TableCard, area).Right); }
    }

    // Between two headers there is a line that shows where a column can be dragged. Measured in the pixels that are drawn, so that a line that
    // nobody can see does not count.
    static async Task HeaderLines()
    {
        using var model = new WorkspaceViewModel(new Fake()) { ReviewMinimum = 0 }; var window = await Open(model, 1536, 824); var scan = model.Scan!; var profiles = new ScanProfiles();
        string earlier = Path.Combine(output, "once.yereldisk"); FolderMeasurements.Capture(Small(1000), DateTimeOffset.Now.AddDays(-1)).Write(earlier, compressed: true);
        foreach (bool dark in new[] { false, true })
        {
            string theme = dark ? "dark" : "light"; window.SetTheme(dark);
            foreach (var (view, collection) in new[] { (WorkspaceView.Folders, 0), (WorkspaceView.Files, 0), (WorkspaceView.Review, 0), (WorkspaceView.Review, 1), (WorkspaceView.Issues, 0) })
            {
                await window.NavigateAsync(view); if (view == WorkspaceView.Review) { await model.SetReviewCollectionAsync(collection); window.ConfigureColumns(); }
                await Idle(); Lines(window.ResultsGrid, $"{view} {collection}, {theme}"); if (view == WorkspaceView.Folders) Screenshot(window, "header-" + theme);
            }
            await window.NavigateAsync(WorkspaceView.Folders); await Idle(); window.UpdateLayout(); var row = Descendants<DataGridRow>(window.ResultsGrid).First();
            foreach (var header in Headers(window.ResultsGrid))
            {
                var cell = Descendants<DataGridCell>(row).Single(cell => cell.Column == header.Column); double left = Bounds(header, window).Left, width = header.ActualWidth;
                if (Math.Abs(left - Bounds(cell, window).Left) > .5 || Math.Abs(width - cell.ActualWidth) > .5 || Math.Abs(Bounds(Descendants<TextBlock>(header).First(), window).Left - left - 14) > 1) throw new Exception($"The header {header.Column.SortMemberPath} is not above its column: {left} and {Bounds(cell, window).Left}, {width} and {cell.ActualWidth}");
            }
            Check(true, "Headers and their texts stay exactly above the columns, " + theme);
            foreach (var create in new Func<Window>[] { () => new ComparisonWindow(Small(5000), DateTimeOffset.Now, ReferenceLibrary.Load(null)), () => new PopulationWindow(scan, scan.Root), () => new ProfilesWindow(profiles, model.Roots, model.Exclusions) })
            {
                var other = create(); other.WindowStartupLocation = WindowStartupLocation.Manual; other.Left = -24000; other.Top = 0; other.ShowInTaskbar = false; other.ShowActivated = false; other.Show(); await Idle(); if (other is ComparisonWindow comparison) { await comparison.OpenReferenceAsync(earlier); await Idle(); if (!comparison.Changes.IsVisible) throw new Exception("No comparison: " + comparison.Feedback.Text); }
                foreach (var tab in Descendants<TabControl>(other).ToArray()) for (int i = 0; i < tab.Items.Count; i++) { tab.SelectedIndex = i; await Idle(); foreach (var grid in Descendants<DataGrid>(tab)) Lines(grid, $"{other.GetType().Name} {grid.Name}, {theme}"); }
                foreach (var grid in Descendants<DataGrid>(other).Where(grid => Descendants<TabControl>(other).All(tab => !tab.IsAncestorOf(grid)))) Lines(grid, $"{other.GetType().Name} {grid.Name}, {theme}");
                other.Close();
            }
        }
        window.SetTheme(false); await window.NavigateAsync(WorkspaceView.Files); await Idle(); window.UpdateLayout(); var last = Headers(window.ResultsGrid)[^1]; last.Column.Width = 80; foreach (var column in window.ResultsGrid.Columns) if (column.Width.IsStar) column.Width = 160;
        await Idle(); window.UpdateLayout(); Check(Bounds(last, window).Right < Bounds(window.ResultsGrid, window).Right - 40, "The columns end before the table does"); Lines(window.ResultsGrid, "a table with room behind the last column"); window.Close();
    }
    // A title that is cut off cannot be read, and there is no hint for it. All tables, both languages, the narrowest list and the smallest window.
    static async Task Titles()
    {
        // The same font is a few percent wider on another version of Windows. 
        const double Spare = 1.05; var missed = new List<string>(); using var model = new WorkspaceViewModel(new Many()) { ReviewMinimum = 0 }; var window = await Open(model, 1536, 824); var scan = model.Scan!;
        void Look(DataGrid grid, string where)
        {
            grid.UpdateLayout(); var said = new List<string>();
            foreach (var header in Headers(grid))
            {
                var title = Descendants<TextBlock>(header).Single(); title = new TextBlock { Text = title.Text, FontFamily = title.FontFamily, FontSize = title.FontSize, FontWeight = title.FontWeight }; title.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                double wants = title.DesiredSize.Width, room = header.ActualWidth - header.Padding.Left - header.Padding.Right; said.Add($"{title.Text} {wants:F0}/{room:F0}"); if (wants * Spare > room + .5) missed.Add($"{where}: {title.Text} needs {wants * Spare:F0} of {room:F0}");
            }
            log.Add($"{where}: {string.Join(", ", said)}; sütunlar {grid.Columns.Sum(column => column.ActualWidth):F0}, yer {Descendants<ScrollContentPresenter>(grid).First().ActualWidth:F0}");
        }
        foreach (string language in new[] { "tr", "en" })
        {
            if (language != L.Language) { window = window.SwitchLanguage(language)!; await Idle(); }
            foreach (var (name, width, height, drag) in new[] { ("dar liste", 1536d, 824d, -500d), ("en küçük pencere", 940d, 680d, 0d), ("sürüklenmiş", 2200d, 900d, 0d) })
            {
                window.Width = width; window.Height = height; await Idle(); if (drag != 0) await Drag(window.DetailSplitter, drag);
                foreach (var (view, collection) in new[] { (WorkspaceView.Folders, 0), (WorkspaceView.Files, 0), (WorkspaceView.Review, 0), (WorkspaceView.Review, 1), (WorkspaceView.Issues, 0) })
                {
                    await window.NavigateAsync(view); if (view == WorkspaceView.Review) await model.SetReviewCollectionAsync(collection); window.ConfigureColumns(); await Ready(model); window.UpdateLayout(); Look(window.ResultsGrid, $"{language}, {name}, {view} {collection}");
                    var viewer = Descendants<ScrollViewer>(window.ResultsGrid).First(); if (viewer.ComputedVerticalScrollBarVisibility != Visibility.Visible) throw new Exception($"Too few rows for a scroll bar: {view} {collection}");
                    if (drag != 0 && view is WorkspaceView.Folders or WorkspaceView.Files) await InEveryScale(window, language, view, missed);
                    // As narrow as they can be dragged, with the technical columns as well. The wide window shows all of them at once.
                    if (width < 2000) continue; model.TechnicalColumns = true; window.ConfigureColumns(); foreach (var column in window.ResultsGrid.Columns) column.Width = column.MinWidth; await Idle(); Look(window.ResultsGrid, $"{language}, {name}, {view} {collection}"); model.TechnicalColumns = false; window.ConfigureColumns();
                }
            }
            string earlier = Path.Combine(output, "titles.yereldisk"); FolderMeasurements.Capture(Small(1000), DateTimeOffset.Now.AddDays(-1)).Write(earlier, compressed: true);
            foreach (var create in new Func<Window>[] { () => new ComparisonWindow(Small(5000), DateTimeOffset.Now, ReferenceLibrary.Load(null)), () => new PopulationWindow(scan, scan.Root), () => new ProfilesWindow(new ScanProfiles(), model.Roots, model.Exclusions) })
            {
                var other = create(); other.WindowStartupLocation = WindowStartupLocation.Manual; other.Left = -24000; other.Top = 0; other.ShowInTaskbar = false; other.ShowActivated = false; other.Width = other.MinWidth; other.Height = other.MinHeight; other.Show(); await Idle(); if (other is ComparisonWindow comparison) await comparison.OpenReferenceAsync(earlier); await Idle();
                foreach (var tab in Descendants<TabControl>(other).ToArray()) for (int i = 0; i < tab.Items.Count; i++) { tab.SelectedIndex = i; await Idle(); foreach (var grid in Descendants<DataGrid>(tab)) Look(grid, $"{language}, {other.GetType().Name} {grid.Name}"); }
                foreach (var grid in Descendants<DataGrid>(other).Where(grid => Descendants<TabControl>(other).All(tab => !tab.IsAncestorOf(grid)))) Look(grid, $"{language}, {other.GetType().Name} {grid.Name}"); other.Close();
            }
        }
        window.Close(); L.Use("tr"); Check(missed.Count == 0, missed.Count == 0 ? "No title of a column is cut off in any table, in both languages, in the narrowest list and in the smallest windows" : string.Join(" | ", missed));
    }
    // The narrowest list, as Windows lays it out at 100%, 125% and 150%. The bar takes 17, 21 and 26 pixels there. A few units have to be
    // left over: a list whose columns just fit gets a second bar at the bottom as soon as something is rounded the other way.
    static async Task InEveryScale(MainWindow window, string language, WorkspaceView view, List<string> missed)
    {
        var scale = VisualTreeHelper.GetDpi(window); object bar = SystemParameters.VerticalScrollBarWidthKey; var resources = Application.Current.Resources;
        foreach (var (percent, pixels) in new[] { (100, 17d), (125, 21d), (150, 26d) })
        {
            VisualTreeHelper.SetRootDpi(window, new DpiScale(percent / 100d, percent / 100d)); resources[bar] = pixels * 100 / percent; window.ResultsGrid.InvalidateMeasure(); await Idle(); window.UpdateLayout();
            var viewer = Descendants<ScrollViewer>(window.ResultsGrid).First(); double least = window.ResultsGrid.Columns.Sum(column => column.MinWidth), spare = viewer.ViewportWidth - least; log.Add($"{language}, %{percent}, {view}: en az {least:F0}, yer {viewer.ViewportWidth:F1}, pay {spare:F1}");
            if (List(window) != 600 || viewer.ComputedHorizontalScrollBarVisibility == Visibility.Visible || spare < 8) missed.Add($"{language}, {percent}%, {view}: the columns need {least:F0} of {viewer.ViewportWidth:F0}{(viewer.ComputedHorizontalScrollBarVisibility == Visibility.Visible ? ", a horizontal bar is shown" : "")}");
        }
        resources.Remove(bar); VisualTreeHelper.SetRootDpi(window, scale); window.ResultsGrid.InvalidateMeasure(); await Idle(); window.UpdateLayout();
    }
    static ScanResult Small(long size)
    {
        var root = new FolderEntry(@"C:\example", null) { ObservedId = 1, LogicalBytes = size, FileCount = 1 }; root.Children.Add(new(root.Path + @"\inside", root) { ObservedId = 2, LogicalBytes = size, FileCount = 1 });
        return new(root) { Folders = 2, RootVolumeIds = new Dictionary<string, Guid> { [root.Path] = Guid.Parse("613836fd-3a80-4eda-a52e-73a321b21079") } };
    }
    // Every list is sorted by one of its columns. The narrowest columns are the test: the arrow must neither cover the title nor push it aside.
    static async Task SortArrows()
    {
        using var model = new WorkspaceViewModel(new Fake()) { ReviewMinimum = 0 }; var window = await Open(model, 1536, 824); await Drag(window.DetailSplitter, -400); Check(List(window) == 600, "The columns are as narrow as they can get");
        foreach (var (language, dark) in new[] { ("tr", false), ("en", true) })
        {
            if (language != L.Language) { window = window.SwitchLanguage(language)!; await Idle(); } window.SetTheme(dark); int tried = 0;
            foreach (var (view, collection) in new[] { (WorkspaceView.Folders, 0), (WorkspaceView.Files, 0), (WorkspaceView.Review, 0), (WorkspaceView.Review, 1), (WorkspaceView.Issues, 0) })
            {
                await window.NavigateAsync(view); if (view == WorkspaceView.Review) await model.SetReviewCollectionAsync(collection); window.ConfigureColumns(); await Idle();
                foreach (string key in window.ResultsGrid.Columns.Where(column => column.CanUserSort).Select(column => column.SortMemberPath).ToArray())
                    foreach (int time in new[] { 1, 2 })
                    {
                        // A click on the title, as the table reports it.
                        var sorted = Headers(window.ResultsGrid).Single(header => header.Column.SortMemberPath == key); typeof(DataGridColumnHeader).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(sorted, null); await Ready(model); window.UpdateLayout();
                        string where = $"{language}, {view} {collection}, {key}, {(model.SortDescending ? "descending" : "ascending")}"; if (model.SortKey != key) throw new Exception("Not sorted: " + where); tried++;
                        foreach (var header in Headers(window.ResultsGrid))
                        {
                            var arrow = Descendants<System.Windows.Shapes.Path>(header).SingleOrDefault(path => path.IsVisible); bool expected = header.Column.SortMemberPath == key;
                            if (arrow == null != !expected) throw new Exception($"{(expected ? "No arrow" : "An arrow too many")}: {where} at {header.Column.SortMemberPath}"); if (arrow == null) continue;
                            var place = Bounds(arrow, header); var title = Bounds(Descendants<TextBlock>(header).Single(), header); var free = title; free.Inflate(0, 1);
                            if (place.IntersectsWith(free) || place.Left < 4 || place.Right > header.ActualWidth - 4 || place.Top < 1 || place.Bottom > header.ActualHeight - 2) throw new Exception($"The arrow is at {place}, the title at {title} in {header.RenderSize}: {where}");
                            // The wide side of the arrow is at the bottom when the smallest or first entry is on top.
                            var shape = arrow.Data; bool up = !shape.FillContains(new Point(shape.Bounds.Left + 1, shape.Bounds.Top + .5)) && shape.FillContains(new Point(shape.Bounds.Left + 1.5, shape.Bounds.Bottom - .5)); if (up == model.SortDescending) throw new Exception("The arrow points the other way: " + where);
                            if (Contrast(((SolidColorBrush)arrow.Fill).Color, ((SolidColorBrush)header.Background).Color) < 3) throw new Exception("The arrow can hardly be seen: " + where);
                        }
                    }
                if (view == WorkspaceView.Folders) { await model.SortAsync("Allocated"); window.ConfigureColumns(); await Idle(); Screenshot(window, "sorted-" + language); }
            }
            Check(tried >= 30, $"Each sorted column of the five lists has one arrow, apart from its title and in the right direction ({language}, {(dark ? "dark" : "light")}, {tried} clicks)");
        }
        // New rows make WPF forget the direction of all columns.
        window.SetTheme(false); window = window.SwitchLanguage("tr")!; await window.NavigateAsync(WorkspaceView.Folders); await model.SortAsync("Name"); window.ConfigureColumns(); await Ready(model); var lost = new List<string>();
        async Task After(string what, Func<Task> action) { await action(); await Ready(model); window.UpdateLayout(); string seen = string.Join(",", Headers(window.ResultsGrid).Where(header => Descendants<System.Windows.Shapes.Path>(header).Any(path => path.IsVisible)).Select(header => header.Column.SortMemberPath)); if (seen != model.SortKey) lost.Add($"{what}: [{seen}] instead of {model.SortKey}"); }
        await After("opening the list", () => Task.CompletedTask); await After("entering a folder", () => model.EnterAsync(model.Rows.OfType<FolderEntry>().First(folder => folder.Children.Count > 0))); await After("going up", () => model.GoUpAsync());
        await After("searching", () => { window.SearchBox.Text = "folder-1"; return window.PendingView; }); await After("the end of the search", () => { window.SearchBox.Text = ""; return window.PendingView; }); await After("measuring again", () => model.RemeasureAsync());
        await After("another page", () => window.NavigateAsync(WorkspaceView.Files)); await After("coming back", () => window.NavigateAsync(WorkspaceView.Folders));
        Check(lost.Count == 0, lost.Count == 0 ? "The arrow stays when the rows are replaced" : "The arrow is gone after " + string.Join(", ", lost)); window.Close(); L.Use("tr");
    }
    static async Task Ready(WorkspaceViewModel model) { for (int i = 0; i < 200 && (model.IsRefreshing || model.IsBusy); i++) await Task.Delay(5); await Idle(); await Idle(); }
    static double Contrast(Color a, Color b)
    {
        static double Light(Color color) { static double Part(byte value) { double part = value / 255.0; return part <= .04045 ? part / 12.92 : Math.Pow((part + .055) / 1.055, 2.4); } return .2126 * Part(color.R) + .7152 * Part(color.G) + .0722 * Part(color.B); }
        double x = Light(a), y = Light(b); return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
    }
    static DataGridColumnHeader[] Headers(DataGrid grid) => Descendants<DataGridColumnHeader>(grid).Where(header => header.Column != null && header.IsVisible).OrderBy(header => header.DisplayIndex).ToArray();
    static void Lines(DataGrid grid, string where)
    {
        var window = Window.GetWindow(grid); window.UpdateLayout(); var area = (FrameworkElement)window.Content; var dpi = VisualTreeHelper.GetDpi(area); double scale = dpi.DpiScaleX;
        // The picture includes the margin of the content, which stays transparent; the positions inside the content do not.
        var margin = VisualTreeHelper.GetOffset(area); Rect Place(DataGridColumnHeader header) { var box = Bounds(header, area); box.Offset(margin); return box; }
        int width = (int)Math.Ceiling((margin.X + area.ActualWidth) * scale), height = (int)Math.Ceiling((margin.Y + area.ActualHeight) * scale); var bitmap = new RenderTargetBitmap(width, height, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32); bitmap.Render(area);
        var pixels = new byte[width * height * 4]; bitmap.CopyPixels(pixels, width * 4, 0); var headers = Headers(grid); if (headers.Length < 2) throw new Exception($"No headers: {where}");
        double Light(int x, int y) { double Part(int offset) { double value = pixels[(y * width + x) * 4 + offset] / 255.0; return value <= .04045 ? value / 12.92 : Math.Pow((value + .055) / 1.055, 2.4); } return .0722 * Part(0) + .7152 * Part(1) + .2126 * Part(2); }
        // How many of the pixel columns around an edge are lines: nearly half as high as the header and clearly different from it.
        int Count(DataGridColumnHeader header, double edge, double contrast)
        {
            var box = Place(header); int top = (int)Math.Ceiling((box.Top + 2) * scale), bottom = (int)Math.Floor((box.Bottom - 3) * scale), count = 0; double back = Light((int)((box.Left + 6) * scale), (top + bottom) / 2);
            for (int x = Math.Max(0, (int)Math.Floor((edge - 2.5) * scale)); x <= Math.Min(width - 1, (int)Math.Ceiling((edge + 2.5) * scale)); x++)
            {
                int run = 0, longest = 0; for (int y = top; y <= bottom; y++) { double light = Light(x, y), ratio = (Math.Max(light, back) + .05) / (Math.Min(light, back) + .05); run = pixels[(y * width + x) * 4 + 3] == 255 && ratio >= contrast ? run + 1 : 0; longest = Math.Max(longest, run); }
                if (longest >= (bottom - top) * .4) count++;
            }
            return count;
        }
        var edges = headers.Select(header => (Header: header, Place(header).Left, Place(header).Right)).ToArray(); string seen = string.Join(" ", edges.Select(edge => Count(edge.Header, edge.Right, 3)));
        Check(edges[..^1].All(edge => Count(edge.Header, edge.Right, 3) is 1 or 2), $"A thin line that can be seen is between all columns: {where} ({seen})");
        Check(Count(edges[0].Header, edges[0].Left, 1.5) == 0 && Count(edges[^1].Header, edges[^1].Right, 1.5) == 0, $"There is none before the first and behind the last column: {where}");
    }

    static string Columns(MainWindow window) { window.UpdateLayout(); return string.Join(", ", window.ResultsGrid.Columns.Select(column => $"{column.SortMemberPath} {column.ActualWidth:F0}")); }
    // A column that gets wider takes the room from its neighbours, so all widths have to come back as they were seen after the drag.
    static Task ColumnWidths() => KeepColumns(2400, 940, 0, "");
    // A maximized window at 125% on a 1920x1080 screen with wide details. The columns are hardly wider than their minimum there.
    static Task ColumnWidthsInUse() => KeepColumns(1536, 824, 400, ", 1536x824 with wide details");
    static async Task KeepColumns(double windowWidth, double windowHeight, double details, string size)
    {
        using var model = new WorkspaceViewModel(new Fake()); var window = await Open(model, windowWidth, windowHeight); if (details > 0) { await Drag(window.DetailSplitter, -details); Check(List(window) == 600 && Details(window) > 600, $"The list has as little room as it can get{size}"); } var seen = new Dictionary<string, string>(); var missed = new List<string>(); model.ReviewMinimum = 0;
        async Task Show(string list) { await window.NavigateAsync(Enum.Parse<WorkspaceView>(list.Split(' ')[0])); if (list.StartsWith("Review")) { await model.SetReviewCollectionAsync(list.EndsWith('1') ? 1 : 0); window.ConfigureColumns(); } await Idle(); window.UpdateLayout(); }
        void Same(string list, string when) { if (Columns(window) != seen[list]) missed.Add($"{list} {when}: {Columns(window)} instead of {seen[list]}"); }
        var drags = new (string List, string Column, double Distance)[] { ("Folders", "Size", 60), ("Folders", "Name", -150), ("Files", "Modified", 45), ("Files", "Size", -25), ("Review 0", "Name", 120), ("Review 0", "Size", 30), ("Review 1", "ReviewSignal", 0), ("Issues", "Path", 200) };
        foreach (var (list, column, distance) in drags)
        {
            await Show(list); if (window.ResultsGrid.Columns.All(one => one.SortMemberPath != column)) { seen[list] = Columns(window); continue; }
            // A column gets what the columns on its right can give, and no column gets narrower than its minimum.
            var all = window.ResultsGrid.Columns; var dragged = all.Single(one => one.SortMemberPath == column); double room = all.Where(one => one.DisplayIndex > dragged.DisplayIndex).Sum(one => one.ActualWidth - one.MinWidth), change = distance > 0 ? Math.Min(distance, room) : Math.Max(distance, dragged.MinWidth - dragged.ActualWidth), total = all.Sum(one => one.ActualWidth);
            string before = Columns(window); double width = Column(window, column); await DragColumn(window, column, distance); seen[list] = Columns(window); log.Add($"{list}, {column} {distance:+0;-0}: {before} -> {seen[list]}");
            if (details == 0 && change != distance) throw new Exception($"No room in the wide window: {list}, {column}"); Check(details == 0 ? Column(window, column) == width + distance : Math.Abs(Column(window, column) - width - change) <= 1, $"The edge of a header changes the width: {list}, {column}{size}{(change == distance ? "" : $" ({change:+0;-0;0} of {distance:+0;-0})")}");
            Check(Math.Abs(all.Sum(one => one.ActualWidth) - total) <= 1, $"The table keeps its width: {list}, {column}{size}");
        }
        foreach (string list in seen.Keys) { await Show(list); Same(list, "on coming back"); }
        await Show("Folders"); await model.SortAsync("Name"); await model.RemeasureAsync(); window.ConfigureColumns(); await Idle(); Same("Folders", "after measuring again");
        model.TechnicalColumns = true; window.ConfigureColumns(); await Idle(); window.UpdateLayout(); await DragColumn(window, "Streams", 25); double streams = Column(window, "Streams"); model.TechnicalColumns = false; window.ConfigureColumns(); await Idle();
        model.TechnicalColumns = true; window.ConfigureColumns(); await Idle(); window.UpdateLayout(); if (Column(window, "Streams") != streams) missed.Add($"Streams after it was hidden: {Column(window, "Streams")} instead of {streams}"); model.TechnicalColumns = false; window.ConfigureColumns(); await Idle(); seen["Folders"] = Columns(window);
        window.Width = 1000; await Idle(); window.UpdateLayout(); await Show("Files"); await Show("Folders"); window.Width = windowWidth; await Idle(); Same("Folders", "after the window was narrow");
        Check(missed.Count == 0, missed.Count == 0 ? "Every list keeps the widths that were seen after the last drag" + size : string.Join(" || ", missed)); window.Close();
    }

    // For this session only: the next window in the other language has them, the disk and the next start do not.
    static async Task SessionOnly()
    {
        string folder = Directory.CreateDirectory(Path.Combine(output, "own-fixtures")).FullName, store = Path.Combine(folder, "ayarlar.json"); var preferences = AppearancePreferences.Load(store);
        using var model = new WorkspaceViewModel(new Fake()); var window = await Open(model, preferences: preferences); await Drag(window.DetailSplitter, -100); await DragColumn(window, "Size", 60);
        string widths = Columns(window); var english = window.SwitchLanguage("en")!; await Idle(); english.UpdateLayout(); Check(Details(english) == 410 && Column(english, "Size") == 190 && Columns(english) == widths, "The window in the other language has the same widths");
        var back = english.SwitchLanguage("tr")!; await Idle(); back.UpdateLayout(); Check(Details(back) == 410 && Column(back, "Size") == 190, "And so has the one after it");
        string saved = File.ReadAllText(store); log.Add("Ayar dosyası: " + saved.ReplaceLineEndings(" ")); Check(Directory.GetFileSystemEntries(folder).SequenceEqual([store]) && !saved.Contains("410") && !saved.Contains("190") && !saved.Contains("idth"), "Nothing about them is written to the disk");
        typeof(MainWindow).GetMethod("ResetSettings", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(back, [back, new RoutedEventArgs()]); await Idle(); await Idle(); var reset = Application.Current.Windows.OfType<MainWindow>().Single(open => open.IsVisible && ReferenceEquals(open.Model, model)); reset.UpdateLayout();
        Check(Details(reset) == 310 && Column(reset, "Size") == 130, "Restoring the defaults restores the widths too"); reset.Close(); L.Use("tr");
        using var second = new WorkspaceViewModel(new Fake()); var next = await Open(second, preferences: AppearancePreferences.Load(store)); Check(Details(next) == 310 && Column(next, "Size") == 130, "A new start has the usual widths"); next.Close();
    }
    // A maximized window remembers the size it had before, and WPF shows one only if it may be activated. Each language has a window of its own, so the size has to move along.
    static async Task RestoredSize()
    {
        wanted = null; hidden = true; using var model = new WorkspaceViewModel(new Fake()); var window = new MainWindow(model) { ShowInTaskbar = false, ShowActivated = false };
        try
        {
            window.Show(); await Idle(); window.WindowState = WindowState.Normal; window.MinWidth = 400; window.MinHeight = 300; window.Left = 40; window.Top = 30; window.Width = 700; window.Height = 500; await Idle();
            var before = new Rect(window.Left, window.Top, window.ActualWidth, window.ActualHeight); window.WindowState = WindowState.Maximized; await Idle(); Check(window.ActualWidth > 700 && window.RestoreBounds == before, $"The window is maximized and knows its size ({window.RestoreBounds})");
            for (int i = 1; i <= 3; i++)
            {
                window.ShowActivated = true; window = window.SwitchLanguage(L.Language == "tr" ? "en" : "tr")!; await Idle(); if (window.WindowState != WindowState.Maximized) throw new Exception("The window in the other language is not maximized");
                window.WindowState = WindowState.Normal; await Idle(); var now = new Rect(window.Left, window.Top, window.ActualWidth, window.ActualHeight); bool same = Math.Abs(now.Left - before.Left) <= 1 && Math.Abs(now.Top - before.Top) <= 1 && Math.Abs(now.Width - before.Width) <= 1 && Math.Abs(now.Height - before.Height) <= 1;
                Check(same, $"After {i} language switch{(i > 1 ? "es" : "")} it is restored to its size{(same ? "" : $": {now} instead of {before}")}"); window.WindowState = WindowState.Maximized; await Idle();
            }
        }
        finally { hidden = false; window.Close(); L.Use("tr"); }
    }
    // A maximized window moves to a real screen. It is not drawn there (DWMWA_CLOAK), so the test does not cover the work of the user.
    static bool hidden;
    static void Hide(object sender, RoutedEventArgs e) { if (hidden && ReferenceEquals(sender, e.OriginalSource)) { int on = 1; _ = DwmSetWindowAttribute(new WindowInteropHelper((Window)sender).Handle, 13, ref on, 4); } }
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
    // Enough rows in every list for a vertical scroll bar.
    sealed class Many : IScanService
    {
        public string[] NormalizeRoots(IEnumerable<string> roots) => roots.ToArray();
        public async Task<ScanOutcome> ScanAsync(ScanRequest request, IProgress<ScanProgress>? progress, CancellationToken token)
        {
            var scan = (await new Fake().ScanAsync(request, progress, token)).Scan; scan.IssueCount = 41; for (int i = 0; i < 40; i++) { scan.Files.Add(new(scan.Root.Path + @"\film-" + i.ToString("00") + ".mkv", 800 - i, 800 - i, new DateTime(2026, 3, 4), false, "")); scan.Issues.Add(new(scan.Root.Path + @"\folder-" + i, "Örnek uyarı")); }
            return new(scan, Enumerable.Range(0, 20).Select(i => new ReviewCandidate(scan.Root.Path + @"\folder-" + i.ToString("00"), 3000 - i * 100, 3000 - i * 100, 1, "Örnek", "Örnek", "ORNEK", "Örnek", "Örnek", false)).ToList());
        }
    }
    sealed class Fake : IScanService
    {
        public string[] NormalizeRoots(IEnumerable<string> roots) => roots.ToArray();
        public Task<ScanOutcome> ScanAsync(ScanRequest request, IProgress<ScanProgress>? progress, CancellationToken token)
        {
            var root = new FolderEntry(@"C:\example", null) { LogicalBytes = 5000, FileCount = 50 };
            for (int i = 0; i < 30; i++) root.Children.Add(new(root.Path + @"\folder-" + i.ToString("00"), root) { LogicalBytes = 3000 - i * 100, FileCount = 1 });
            root.Children[0].Children.Add(new(root.Children[0].Path + @"\inside", root.Children[0]) { LogicalBytes = 1000, FileCount = 1 });
            var scan = new ScanResult(root) { Folders = 32, IssueCount = 1 }; scan.Files.Add(new(root.Path + @"\film.mkv", 900, 900, new DateTime(2026, 3, 4), false, "")); scan.Issues.Add(new(root.Path, "Örnek uyarı")); return Task.FromResult(new ScanOutcome(scan, []));
        }
    }
}
