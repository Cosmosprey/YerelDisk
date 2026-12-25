using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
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
        app.Startup += async (_, _) =>
        {
            int failures = 0;
            foreach (Func<Task> test in new Func<Task>[] { Sidebar, SmallScreen, SecondaryWindows })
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
    sealed class Fake : IScanService
    {
        public string[] NormalizeRoots(IEnumerable<string> roots) => roots.ToArray();
        public Task<ScanOutcome> ScanAsync(ScanRequest request, IProgress<ScanProgress>? progress, CancellationToken token)
        {
            var root = new FolderEntry(@"C:\example", null) { LogicalBytes = 5000, FileCount = 50 };
            for (int i = 0; i < 30; i++) root.Children.Add(new(root.Path + @"\folder-" + i.ToString("00"), root) { LogicalBytes = 3000 - i * 100, FileCount = 1 });
            var scan = new ScanResult(root) { Folders = 31, IssueCount = 1 }; scan.Issues.Add(new(root.Path, "Örnek uyarı")); return Task.FromResult(new ScanOutcome(scan, []));
        }
    }
}
