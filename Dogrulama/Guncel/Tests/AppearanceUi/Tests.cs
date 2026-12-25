using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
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
        output = Path.GetFullPath(args[0]); Directory.CreateDirectory(output); CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/YerelDisk;component/Theme.xaml") });
        var errors = new StringWriter(); PresentationTraceSources.DataBindingSource.Listeners.Add(new TextWriterTraceListener(errors)); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        app.Startup += async (_, _) =>
        {
            int failures = 0;
            foreach (Func<Task> test in new Func<Task>[] { MainButtons })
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

    static T Shown<T>(T window) where T : Window
    { window.WindowStartupLocation = WindowStartupLocation.Manual; window.Left = -24000; window.Top = 0; window.ShowInTaskbar = false; window.ShowActivated = false; window.Show(); return window; }
    static async Task<MainWindow> Scanned(WorkspaceViewModel model) { var window = Shown(new MainWindow(model)); model.Roots.Add(@"C:\example"); await model.ScanAsync(); await Idle(); return window; }
    static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) { var child = VisualTreeHelper.GetChild(root, i); if (child is T match) yield return match; foreach (var nested in Descendants<T>(child)) yield return nested; }
    }
    sealed class Fake : IScanService
    {
        internal TaskCompletionSource<ScanOutcome>? Gate { get; set; }
        internal static ScanOutcome Example()
        {
            var root = new FolderEntry(@"C:\example", null) { ObservedId = 1, LogicalBytes = 5000, FileCount = 2 }; root.Children.Add(new(root.Path + @"\inside", root) { ObservedId = 2, LogicalBytes = 5000, FileCount = 2 });
            var scan = new ScanResult(root) { Folders = 2, RootVolumeIds = new Dictionary<string, Guid> { [root.Path] = Guid.Parse("613836fd-3a80-4eda-a52e-73a321b21079") } }; scan.Files.Add(new(root.Path + @"\inside\film.mkv", 900, 900, new DateTime(2026, 3, 4), false, "")); return new(scan, []);
        }
        public string[] NormalizeRoots(IEnumerable<string> roots) => roots.ToArray();
        public Task<ScanOutcome> ScanAsync(ScanRequest request, IProgress<ScanProgress>? progress, CancellationToken token) => Gate?.Task ?? Task.FromResult(Example());
    }
}
