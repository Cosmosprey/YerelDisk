using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Resources;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using YerelDisk;
using YerelDisk.Presentation;
using YerelDisk.Wpf;

// How the windows look in both themes: colours that can be read, title bars, sizes of the text and buttons that say why they are off.
internal static class AppearanceUiTests
{
    static readonly List<string> log = [];
    static string output = "";
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); log.Add("PASS " + label); }
    static async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); }

    [STAThread]
    static int Main(string[] args)
    {
        if (args is ["--unexpected", var kind]) return Fail(kind);
        output = Path.GetFullPath(args[0]); Directory.CreateDirectory(output); CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/YerelDisk;component/Theme.xaml") });
        var errors = new StringWriter(); PresentationTraceSources.DataBindingSource.Listeners.Add(new TextWriterTraceListener(errors)); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        app.Startup += async (_, _) =>
        {
            int failures = 0;
            foreach (Func<Task> test in new Func<Task>[] { MainButtons, TitleBars, TextSizes, LanguageButton, OneVersion, UnexpectedErrors })
            {
                if (args.Length > 1 && !args[1].Split(',').Contains(test.Method.Name)) continue;
                try { await test(); } catch (Exception ex) { failures++; log.Add("FAIL " + test.Method.Name + ": " + ex); }
            }
            PresentationTraceSources.DataBindingSource.Flush();
            if (errors.ToString().Length > 0) { failures++; log.Add("FAIL Binding errors: " + errors); }
            if (failures == 0) log.Add($"ALL CHECKS PASSED ({log.Count(line => line.StartsWith("PASS "))})");
            File.WriteAllLines(Path.Combine(output, "results.txt"), log); Console.WriteLine(log[^1]); app.Shutdown(failures == 0 ? 0 : 1);
        };
        return app.Run();
    }

    // The mouse is not moved: the properties that it would set are set directly, so that the triggers of the style answer as usual.
    static void Set(DependencyObject element, Type owner, string key, bool value)
        => element.SetValue((DependencyPropertyKey)owner.GetField(key, BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!, value);
    // The colours that reach the eye: a button that is half transparent mixes both with the card behind it.
    static double Contrast(Button button)
    {
        button.UpdateLayout(); var chrome = Descendants<Border>(button).First(); var text = Descendants<TextBlock>(button).First(); double opacity = 1;
        for (DependencyObject? up = text; up != null && up != VisualTreeHelper.GetParent(button); up = VisualTreeHelper.GetParent(up)) if (up is UIElement shown) opacity *= shown.Opacity;
        var behind = ((SolidColorBrush)Application.Current.Resources["Surface"]).Color; Color Mix(Color colour) => Color.FromRgb(Part(colour.R, behind.R), Part(colour.G, behind.G), Part(colour.B, behind.B)); byte Part(byte a, byte b) => (byte)Math.Round(a * opacity + b * (1 - opacity));
        double x = Light(Mix(((SolidColorBrush)chrome.Background).Color)), y = Light(Mix(((SolidColorBrush)text.Foreground).Color)); return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
        static double Light(Color colour) { static double Linear(byte value) { double part = value / 255.0; return part <= .04045 ? part / 12.92 : Math.Pow((part + .055) / 1.055, 2.4); } return .2126 * Linear(colour.R) + .7152 * Linear(colour.G) + .0722 * Linear(colour.B); }
    }
    static async Task MainButtons()
    {
        using var model = new WorkspaceViewModel(new Fake()); var window = await Scanned(model); var missed = new List<string>(); int measured = 0;
        var comparison = Shown(new ComparisonWindow(model.Scan!, DateTimeOffset.Now, ReferenceLibrary.Load(null))); var library = Shown(new ReferenceLibraryWindow(ReferenceLibrary.Load(null))); await Idle();
        var buttons = new[] { window.ScanButton, Descendants<Button>(comparison).Single(button => ReferenceEquals(button.Style, Application.Current.FindResource("Primary"))), library.CompareButton };
        foreach (bool dark in new[] { false, true })
        {
            window.SetTheme(dark); await Idle();
            foreach (var button in buttons)
            {
                var binding = button.GetBindingExpression(UIElement.IsEnabledProperty)?.ParentBinding; var seen = new List<string>(); var colours = new HashSet<Color>();
                foreach (var (state, enabled, over, pressed) in new[] { ("normal", true, false, false), ("under the mouse", true, true, false), ("pressed", true, true, true), ("off", false, false, false), ("off, under the mouse", false, true, false) })
                {
                    button.IsEnabled = enabled; Set(button, typeof(UIElement), "IsMouseOverPropertyKey", over); Set(button, typeof(ButtonBase), "IsPressedPropertyKey", pressed); double contrast = Contrast(button); measured++; seen.Add($"{state} {contrast:F1}");
                    if (state != "off, under the mouse" && !colours.Add(((SolidColorBrush)Descendants<Border>(button).First().Background).Color)) missed.Add($"{button.Content}, {(dark ? "dark" : "light")}: {state} looks like another state");
                    if (contrast < 4.5) missed.Add($"{button.Content}, {(dark ? "dark" : "light")}, {state}: {contrast:F2}");
                }
                log.Add($"{button.Content}, {(dark ? "koyu" : "açık")}: {string.Join(", ", seen)}"); Set(button, typeof(ButtonBase), "IsPressedPropertyKey", false); Set(button, typeof(UIElement), "IsMouseOverPropertyKey", false);
                button.ClearValue(UIElement.IsEnabledProperty); if (binding != null) button.SetBinding(UIElement.IsEnabledProperty, binding);
            }
        }
        comparison.Close(); library.Close(); window.SetTheme(false); window.Close();
        Check(missed.Count == 0 && measured == 30, missed.Count == 0 ? "The text of the main buttons has a contrast of at least 4.5 in both themes: normal, under the mouse, pressed and off" : string.Join(" | ", missed));
    }

    // Every window that the application can open, over the same small result.
    static Window[] Others(WorkspaceViewModel model) =>
    [
        new ComparisonWindow(model.Scan!, DateTimeOffset.Now, ReferenceLibrary.Load(null)), new PopulationWindow(model.Scan!, model.Scan!.Root), new ReferenceLibraryWindow(ReferenceLibrary.Load(null)),
        new DetailsWindow(model.Details), new ProfilesWindow(new ScanProfiles(), model.Roots, model.Exclusions), new RootsWindow(model.Roots, model.NormalizeRoots, model.Exclusions, () => new ScanProfiles())
    ];
    // Windows draws the title bar. What it was told can be asked for; a Windows without the setting answers with an error for both.
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);
    static bool? DarkTitle(Window window) => DwmGetWindowAttribute(new WindowInteropHelper(window).Handle, 20, out int value, 4) == 0 ? value != 0 : null;
    static async Task TitleBars()
    {
        using var model = new WorkspaceViewModel(new Fake()); var main = await Scanned(model); if (DarkTitle(main) == null) { Check(true, "This Windows has no dark title bars, and the windows open as before"); main.Close(); return; }
        var wrong = new List<string>(); void Look(string when, bool dark, params Window[] windows) { foreach (var window in windows) if (DarkTitle(window) != dark) wrong.Add($"{window.GetType().Name} {when}"); }
        Look("in the light theme", false, main); var light = Others(model).Select(Shown).ToArray(); await Idle(); Look("opened in the light theme", false, light);
        main.SetTheme(true); await Idle(); Look("after the change to dark", true, [main, .. light]); foreach (var window in light) window.Close();
        var dark = Others(model).Select(Shown).ToArray(); await Idle(); Look("opened in the dark theme", true, dark); main.SetTheme(false); await Idle(); Look("after the change to light", false, [main, .. dark]); foreach (var window in dark) window.Close();
        main.SetTheme(true); var english = main.SwitchLanguage("en")!; await Idle(); Look("in the other language", true, english); english.SetTheme(false); english.SwitchLanguage("tr")!.Close(); L.Use("tr");
        var saved = AppearancePreferences.None(); saved.SetDark(true); using var second = new WorkspaceViewModel(new Fake()); var start = Shown(new MainWindow(second, saved)); await Idle(); Look("at the start with a saved dark theme", true, start); start.SetTheme(false); start.Close();
        Check(wrong.Count == 0, wrong.Count == 0 ? "The title bar of all seven windows follows the theme: when they open, while they are open, in both languages and at the start" : "Another title bar than the theme: " + string.Join(", ", wrong));
    }
    static async Task TextSizes()
    {
        using var model = new WorkspaceViewModel(new Fake()); var main = await Scanned(model); var sizes = Others(model).Select(Shown).Append(main).Select(window => (Window: window, Name: window.GetType().Name, window.FontSize)).ToArray(); await Idle();
        var roots = sizes.Select(size => size.Window).OfType<RootsWindow>().Single(); double button = Descendants<TextBlock>(roots.AddPathButton).First().FontSize; foreach (var size in sizes) size.Window.Close();
        string other = string.Join(", ", sizes.Where(size => size.FontSize != 13).Select(size => $"{size.Name} {size.FontSize}")); Check(other.Length == 0 && button == 13, other.Length == 0 ? "All windows write in the same size" : "Another size than 13: " + other);
    }

    // The language changes only while nothing runs. A button that does nothing without a word looks broken.
    static async Task LanguageButton()
    {
        var service = new Fake(); var records = new SlowInventory(); using var model = new WorkspaceViewModel(service, records); var window = await Scanned(model); var button = window.LanguageButton; var wrong = new List<string>();
        const string usual = "Arayüz dilini değiştir (Türkçe / English)"; void Look(string when, bool enabled, string reason) { if (button.IsEnabled != enabled || button.ToolTip as string is not { } tip || !tip.Contains(reason) || (!enabled && !tip.Contains("değiştirebilirsiniz"))) wrong.Add($"{when}: {(button.IsEnabled ? "on" : "off")}, {button.ToolTip}"); }
        Look("before", true, usual); Check(ToolTipService.GetShowOnDisabled(button), "The hint is shown on a button that is off as well");
        service.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously); var running = model.ScanAsync(); await Idle(); Look("while scanning", false, "tarama"); service.Gate.SetResult(Fake.Example()); await running; await Idle(); Look("after the scan", true, usual);
        service.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously); running = model.RemeasureAsync(); await Idle(); Look("while measuring again", false, "tarama"); service.Gate.SetResult(Fake.Example()); await running; await Idle(); Look("after measuring again", true, usual);
        running = model.ExportAsync(Path.Combine(output, "dil.csv")); Look("while a report is saved", false, "rapor"); await running; await Idle(); Look("after the report", true, usual);
        running = model.Inventory.InspectAsync(); await Idle(); Look("while the application records are read", false, "uygulama kayıtları"); records.Gate.SetResult(new(DateTimeOffset.Now, DateTimeOffset.Now, [], [new("fixture", InventoryReadState.Complete, 0, 0, 0)])); await running; await Idle(); Look("after the records", true, usual);
        Check(wrong.Count == 0, wrong.Count == 0 ? "The language button is off while something runs, says what it is and that it can be used afterwards" : string.Join(" | ", wrong));
        service.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously); running = model.ScanAsync(); await Idle(); L.Use("en"); string english = model.LanguageHint; L.Use("tr"); service.Gate.SetResult(Fake.Example()); await running; Check(english.Contains("scan") && english.IndexOfAny([.. "çğışÇĞİŞ"]) < 0, "The reason is given in English, too"); window.Close();
    }
    sealed class SlowInventory : IInventoryProvider
    {
        internal TaskCompletionSource<InventorySnapshot> Gate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<InventorySnapshot> ReadAsync(CancellationToken token) => Gate.Task;
    }

    static T Shown<T>(T window) where T : Window
    { window.WindowStartupLocation = WindowStartupLocation.Manual; window.Left = -24000; window.Top = 0; window.ShowInTaskbar = false; window.ShowActivated = false; window.Show(); return window; }
    static readonly System.Text.RegularExpressions.Regex AssemblyIdentity = new(@"Version=[\d.]+"); // Written by the compiler.
    // The number is written in the project file only. A page that repeats it would keep the old one after the next release.
    static async Task OneVersion()
    {
        var product = typeof(MainWindow).Assembly; string version = product.GetName().Version!.ToString(3); using var model = new WorkspaceViewModel(new Fake()); var window = await Scanned(model);
        Check(window.Title == "YerelDisk " + version && ((TextBlock)window.VersionCard.Child).Text.EndsWith(" " + version), $"The title and the sidebar show the version of the program ({window.Title})"); window.Close();
        var repeated = new List<string>(); int pages = 0;
        using var resources = new ResourceReader(product.GetManifestResourceStream("YerelDisk.g.resources")!);
        foreach (System.Collections.DictionaryEntry page in resources) if (page.Value is Stream content) { using var bytes = new MemoryStream(); content.CopyTo(bytes); pages++; if (AssemblyIdentity.Replace(System.Text.Encoding.UTF8.GetString(bytes.ToArray()), "").Contains(version)) repeated.Add((string)page.Key); }
        Check(pages > 5 && repeated.Count == 0, $"No page repeats the number ({pages} pages; {string.Join(", ", repeated)})");
    }
    // The program ends after such an error, so each case runs in a process of its own and tells what a user would have seen.
    static async Task UnexpectedErrors()
    {
        async Task<(int Code, string[] Seen, string Error)> Run(string kind)
        {
            var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = System.Text.Encoding.UTF8 };
            foreach (string value in new[] { typeof(AppearanceUiTests).Assembly.Location, "--unexpected", kind }) start.ArgumentList.Add(value);
            using var process = Process.Start(start)!; var seen = process.StandardOutput.ReadToEndAsync(); var error = process.StandardError.ReadToEndAsync();
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(40)); try { await process.WaitForExitAsync(limit.Token); } catch (OperationCanceledException) { process.Kill(); throw new Exception(kind + " did not end"); }
            return (process.ExitCode, (await seen).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries), await error);
        }
        string[] usual = ["message 1, other windows 0, scan stopped True", "names the error True, path True, version True, explains True", "copied the whole text True, Hata metni kopyalandı."];
        var cases = new[] { ("click", "An error in a click"), ("task", "An error after waiting"), ("thread", "An error on another thread"), ("dialog", "An error in an open dialog"), ("again", "A second error behind the message"), ("startup", "An error while the program starts") }; var runs = await Task.WhenAll(cases.Select(one => Run(one.Item1)));
        foreach (var ((kind, label), run) in cases.Zip(runs))
            Check(run.Code == 1 && !run.Error.Contains("Unhandled exception") && (kind == "startup" ? run.Seen is ["message 1, other windows 0"] : run.Seen.SequenceEqual(usual)), $"{label} hides the windows, explains itself and ends the program ({run.Code}: {string.Join(" / ", run.Seen)}{(run.Error.Length > 200 ? run.Error[..200] : run.Error)})");
    }
    static int Fail(string kind)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8; CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("tr-TR"); Application app = null!; var service = new Fake(); const string path = @"C:\example\inside";
        static Exception Broken() => new InvalidOperationException("broken at " + path);
        UnexpectedError.Show = message =>
        {
            message.WindowStartupLocation = WindowStartupLocation.Manual; message.Left = -24000; message.ShowInTaskbar = message.ShowActivated = false;
            message.Loaded += async (_, _) =>
            {
                if (kind == "again") { _ = app.Dispatcher.BeginInvoke(() => throw Broken()); await Idle(); }
                string windows = $"message {app.Windows.OfType<ErrorWindow>().Count()}, other windows {app.Windows.Cast<Window>().Count(window => window.IsVisible && window is not ErrorWindow)}"; if (kind == "startup") { Console.WriteLine(windows); message.Close(); return; }
                string text = message.ErrorText.Text, copied = ""; message.Copy = value => copied = value; message.CopyButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Console.WriteLine($"{windows}, scan stopped {service.Token.IsCancellationRequested}");
                Console.WriteLine($"names the error {text.Contains(nameof(InvalidOperationException))}, path {text.Contains(path)}, version {text.Contains(typeof(MainWindow).Assembly.GetName().Version!.ToString(3))}, explains {Descendants<TextBlock>(message).Any(block => block.Text.StartsWith("YerelDisk kapanacak."))}");
                Console.WriteLine($"copied the whole text {copied == text}, {message.CopyState.Text}");
                message.Closed += (_, _) => app.Dispatcher.BeginInvoke(() => Console.WriteLine("went on")); message.CloseButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            };
            message.ShowDialog();
        };
        if (kind == "startup") { app = new App(); app.Startup += (_, _) => throw Broken(); return app.Run(); }
        L.Use("tr"); app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/YerelDisk;component/Theme.xaml") }); UnexpectedError.Attach(app);
        app.Startup += async (_, _) =>
        {
            var model = new WorkspaceViewModel(service); await Scanned(model); service.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously); _ = model.ScanAsync(); await Idle();
            if (kind == "dialog") { var dialog = new RootsWindow([], roots => roots.ToArray()) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -24000, ShowInTaskbar = false, ShowActivated = false }; dialog.Loaded += (_, _) => app.Dispatcher.BeginInvoke(() => throw Broken()); dialog.ShowDialog(); Console.WriteLine("went on"); }
            else if (kind == "thread") new Thread(() => throw Broken()).Start();
            else if (kind == "task") { await Task.Run(() => { }); throw Broken(); }
            else _ = app.Dispatcher.BeginInvoke(() => throw Broken());
        };
        return app.Run();
    }
    static async Task<MainWindow> Scanned(WorkspaceViewModel model) { var window = Shown(new MainWindow(model)); model.Roots.Add(@"C:\example"); await model.ScanAsync(); await Idle(); return window; }
    static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) { var child = VisualTreeHelper.GetChild(root, i); if (child is T match) yield return match; foreach (var nested in Descendants<T>(child)) yield return nested; }
    }
    sealed class Fake : IScanService
    {
        internal TaskCompletionSource<ScanOutcome>? Gate { get; set; }
        internal CancellationToken Token { get; private set; }
        internal static ScanOutcome Example()
        {
            var root = new FolderEntry(@"C:\example", null) { ObservedId = 1, LogicalBytes = 5000, FileCount = 2 }; root.Children.Add(new(root.Path + @"\inside", root) { ObservedId = 2, LogicalBytes = 5000, FileCount = 2 });
            var scan = new ScanResult(root) { Folders = 2, RootVolumeIds = new Dictionary<string, Guid> { [root.Path] = Guid.Parse("613836fd-3a80-4eda-a52e-73a321b21079") } }; scan.Files.Add(new(root.Path + @"\inside\film.mkv", 900, 900, new DateTime(2026, 3, 4), false, "")); return new(scan, []);
        }
        public string[] NormalizeRoots(IEnumerable<string> roots) => roots.ToArray();
        public Task<ScanOutcome> ScanAsync(ScanRequest request, IProgress<ScanProgress>? progress, CancellationToken token) { Token = token; return Gate?.Task ?? Task.FromResult(Example()); }
    }
}
