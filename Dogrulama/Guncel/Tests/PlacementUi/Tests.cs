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
        app.Startup += async (_, _) =>
        {
            int failures = 0;
            foreach (Func<Task> test in new Func<Task>[] { Sidebar, SmallScreen, SecondaryWindows, DetailsWidth, DetailsLeaveRoom, ColumnWidths, SessionOnly })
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

    static string Columns(MainWindow window) { window.UpdateLayout(); return string.Join(", ", window.ResultsGrid.Columns.Select(column => $"{column.SortMemberPath} {column.ActualWidth:F0}")); }
    // A column that gets wider takes the room from its neighbours, so all widths have to come back as they were seen after the drag.
    static async Task ColumnWidths()
    {
        using var model = new WorkspaceViewModel(new Fake()); var window = await Open(model, 2400); var seen = new Dictionary<string, string>(); var missed = new List<string>(); model.ReviewMinimum = 0;
        async Task Show(string list) { await window.NavigateAsync(Enum.Parse<WorkspaceView>(list.Split(' ')[0])); if (list.StartsWith("Review")) { await model.SetReviewCollectionAsync(list.EndsWith('1') ? 1 : 0); window.ConfigureColumns(); } await Idle(); window.UpdateLayout(); }
        void Same(string list, string when) { if (Columns(window) != seen[list]) missed.Add($"{list} {when}: {Columns(window)} instead of {seen[list]}"); }
        var drags = new (string List, string Column, double Distance)[] { ("Folders", "Size", 60), ("Folders", "Name", -150), ("Files", "Modified", 45), ("Files", "Size", -25), ("Review 0", "Name", 120), ("Review 0", "Size", 30), ("Review 1", "ReviewSignal", 0), ("Issues", "Path", 200) };
        foreach (var (list, column, distance) in drags)
        {
            await Show(list); if (window.ResultsGrid.Columns.All(one => one.SortMemberPath != column)) { seen[list] = Columns(window); continue; }
            string before = Columns(window); double width = Column(window, column); await DragColumn(window, column, distance); seen[list] = Columns(window); log.Add($"{list}, {column} {distance:+0;-0}: {before} -> {seen[list]}");
            Check(Column(window, column) == width + distance, $"The edge of a header changes the width: {list}, {column}");
        }
        foreach (string list in seen.Keys) { await Show(list); Same(list, "on coming back"); }
        await Show("Folders"); await model.SortAsync("Name"); await model.RemeasureAsync(); window.ConfigureColumns(); await Idle(); Same("Folders", "after measuring again");
        model.TechnicalColumns = true; window.ConfigureColumns(); await Idle(); window.UpdateLayout(); await DragColumn(window, "Streams", 25); double streams = Column(window, "Streams"); model.TechnicalColumns = false; window.ConfigureColumns(); await Idle();
        model.TechnicalColumns = true; window.ConfigureColumns(); await Idle(); window.UpdateLayout(); if (Column(window, "Streams") != streams) missed.Add($"Streams after it was hidden: {Column(window, "Streams")} instead of {streams}"); model.TechnicalColumns = false; window.ConfigureColumns(); await Idle(); seen["Folders"] = Columns(window);
        window.Width = 1000; await Idle(); window.UpdateLayout(); await Show("Files"); await Show("Folders"); window.Width = 2400; await Idle(); Same("Folders", "after the window was narrow");
        Check(missed.Count == 0, missed.Count == 0 ? "Every list keeps the widths that were seen after the last drag" : string.Join(" || ", missed)); window.Close();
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
