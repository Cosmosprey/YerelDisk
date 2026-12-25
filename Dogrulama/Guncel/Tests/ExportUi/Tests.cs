using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using YerelDisk;
using YerelDisk.Presentation;
using YerelDisk.Wpf;

// Saving the CSV report from the real main window: what the user learns about the result, and how an error is shown.
internal static class ExportUiTests
{
    static readonly List<string> log = [];
    static string fixtures = "";
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); log.Add("PASS " + label); }
    static async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); }

    [STAThread]
    static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
        string output = Path.GetFullPath(args[0]); fixtures = Directory.CreateDirectory(Path.Combine(output, "own-fixtures")).FullName;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/YerelDisk;component/Theme.xaml") });
        var errors = new StringWriter(); PresentationTraceSources.DataBindingSource.Listeners.Add(new TextWriterTraceListener(errors)); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        app.Startup += async (_, _) =>
        {
            int failures = 0;
            foreach (Func<View, Task> test in new Func<View, Task>[] { ErrorText, SavedReport, WhileSaving, ErrorThenSuccess, NoticeLifetime, CloseWhileSaving })
            {
                if (args.Length > 1 && !args[1].Split(',').Contains(test.Method.Name)) continue;
                try { L.Use("tr"); using var view = await View.Open(); await test(view); }
                catch (Exception ex) { failures++; log.Add("FAIL " + test.Method.Name + ": " + ex); }
            }
            L.Use("tr"); PresentationTraceSources.DataBindingSource.Flush();
            if (errors.ToString().Length > 0) { failures++; log.Add("FAIL Binding errors: " + errors); }
            if (failures == 0) log.Add($"ALL CHECKS PASSED ({log.Count(line => line.StartsWith("PASS "))})");
            File.WriteAllLines(Path.Combine(output, "results.txt"), log); Console.WriteLine(log[^1]); app.Shutdown(failures == 0 ? 0 : 1);
        };
        return app.Run();
    }

    // .NET reports these errors in English ("Access to the path is denied.") in every interface language.
    static async Task ErrorText(View v)
    {
        string target = Path.Combine(fixtures, "kilitli.csv"); File.WriteAllText(target, "eski");
        using (new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read)) await v.Window.ExportAsync(target);
        log.Add("Kilitli dosya: " + v.Model.Error);
        Check(v.Model.HasError && v.Model.Error.Contains("Dosyaya erişilemedi. Dosya başka bir programda açık") && !v.Model.Error.Contains("denied"), "A locked report file is explained in Turkish");
        Check(File.ReadAllText(target) == "eski" && !Directory.EnumerateFiles(fixtures, "*.tmp").Any(), "The locked file is unchanged and no temporary file is left");
        await v.Window.ExportAsync(Path.Combine(fixtures, "yok", "rapor.csv"));
        Check(v.Model.Error.Contains("Dosya veya klasör bulunamadı.") && !v.Model.Error.Contains("Could not"), "A missing folder is explained in Turkish");
        L.Use("en"); await v.Window.ExportAsync(Path.Combine(fixtures, "yok", "rapor.csv"));
        Check(v.Model.Error.Contains("The file or folder was not found."), "The English interface has the text of the catalog");
    }

    static async Task SavedReport(View v)
    {
        string target = Path.Combine(fixtures, "YerelDisk-rapor.csv"); var before = v.Texts();
        v.ExportButton.Focus(); await Idle(); await v.Window.ExportAsync(target); await Idle();
        string[] added = v.Texts().Except(before).ToArray(); log.Add("Yeni metinler: " + string.Join(" | ", added));
        Check(File.Exists(target) && added is [var notice] && notice.StartsWith("Rapor kaydedildi · ") && notice.EndsWith(" · YerelDisk-rapor.csv"), "A saved report is announced with the time and the file name");
        Check(v.Notice(added[0]).ToolTip is string tip && tip.EndsWith(target), "The full path is in the tooltip");
        Check(v.ExportButton.IsEnabled && v.ExportButton.IsKeyboardFocused, "The button can be used again and still has the focus");
        L.Use("en"); v.Model.LanguageChanged(); await Idle();
        Check(v.Texts().Any(text => text.StartsWith("Report saved · ")), "The notice follows the language");
    }

    // Everything until the first await runs at once, so the state while the file is being written can be seen without a race.
    static async Task WhileSaving(View v)
    {
        string first = Path.Combine(fixtures, "ilk.csv"), second = Path.Combine(fixtures, "ikinci.csv");
        var saving = v.Window.ExportAsync(first); v.Window.UpdateLayout();
        Check(!saving.IsCompleted && !v.ExportButton.IsEnabled && v.Texts().Contains("Rapor kaydediliyor…"), "The button is off while a report is being saved, and the window says so");
        await v.Window.ExportAsync(second); Check(!File.Exists(second), "A second report is not started meanwhile");
        await saving; await Idle(); Check(File.Exists(first) && v.ExportButton.IsEnabled && !v.Texts().Contains("Rapor kaydediliyor…"), "The button is on again after the report was saved");
    }

    static async Task ErrorThenSuccess(View v)
    {
        string target = Path.Combine(fixtures, "önce-kilitli.csv"); File.WriteAllText(target, "eski");
        using (new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read)) await v.Window.ExportAsync(target);
        await Idle(); Check(v.Model.Error.StartsWith("Rapor kaydedilemedi. Dosyaya erişilemedi.") && !v.Texts().Any(text => text.StartsWith("Rapor kaydedildi")), "The error says that the report was not saved");
        Check(v.ExportButton.IsEnabled, "The report can be tried again");
        await v.Window.ExportAsync(target); await Idle();
        Check(!v.Model.HasError && File.ReadAllText(target) != "eski" && v.Texts().Any(text => text.StartsWith("Rapor kaydedildi")), "A report that was saved removes the error of the earlier attempt");
        await v.Window.ExportAsync(Path.Combine(fixtures, "yok", "rapor.csv")); await Idle();
        Check(v.Model.HasError && !v.Texts().Any(text => text.StartsWith("Rapor kaydedildi")), "A failed report removes the notice of the earlier success");
    }

    static async Task NoticeLifetime(View v)
    {
        string status = v.Model.Status; await v.Window.ExportAsync(Path.Combine(fixtures, "durum.csv")); await Idle();
        Check(v.Model.Status == status && v.Texts().Contains(status), "The notice does not replace the status of the scan");
        await v.Model.RemeasureAsync(); await Idle(); Check(!v.Model.HasError && !v.Texts().Any(text => text.StartsWith("Rapor kaydedildi")), "A new measurement removes the notice of the old result");
        await v.Window.ExportAsync(Path.Combine(fixtures, "durum.csv")); await v.Model.ScanAsync(); await Idle(); Check(!v.Texts().Any(text => text.StartsWith("Rapor kaydedildi")), "So does a new scan");
    }

    // The file is finished but the window has not heard of it yet. Closing must wait for that instead of failing.
    static async Task CloseWhileSaving(View v)
    {
        string target = Path.Combine(fixtures, "kapanış.csv"); bool closed = false; v.Window.Closed += (_, _) => closed = true;
        var saving = v.Window.ExportAsync(target);
        var watch = Stopwatch.StartNew(); while (watch.ElapsedMilliseconds < 5000 && !File.Exists(target)) Thread.Sleep(20);
        Thread.Sleep(200); v.Window.Close(); Check(!closed, "Closing the window waits for the report");
        await saving; for (int i = 0; i < 100 && !closed; i++) await Task.Delay(20);
        Check(closed && File.Exists(target) && !Directory.EnumerateFiles(fixtures, "*.tmp").Any(), "The window closes by itself after the report was saved");
    }

    sealed class View : IDisposable
    {
        internal WorkspaceViewModel Model { get; } = new(new Fake());
        internal MainWindow Window { get; private set; } = null!;
        internal static async Task<View> Open(double width = 1400, double height = 800)
        {
            var v = new View(); v.Window = new MainWindow(v.Model) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -24000, Top = 0, Width = width, Height = height, ShowInTaskbar = false, ShowActivated = false };
            v.Window.Show();
            // Another window that is activated during the run must not take the keyboard focus away (WM_KILLFOCUS).
            ((HwndSource)PresentationSource.FromVisual(v.Window)!).AddHook((nint _, int message, nint _, nint _, ref bool handled) => { if (message == 0x0008) handled = true; return 0; });
            v.Model.Roots.Add(@"C:\rapor"); await v.Model.ScanAsync(); await Idle(); return v;
        }
        public void Dispose() { Window.Close(); Model.Dispose(); }
        internal Button ExportButton => Descendants<Button>(Window).Single(button => button.Content is "CSV kaydet" or "Save CSV");
        internal string[] Texts() { Window.UpdateLayout(); return Descendants<TextBlock>(Window).Where(text => text.IsVisible && text.Text.Length > 0).Select(text => text.Text).ToArray(); }
        internal TextBlock Notice(string text) => Descendants<TextBlock>(Window).Single(block => block.Text == text);
        internal static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) { var child = VisualTreeHelper.GetChild(root, i); if (child is T match) yield return match; foreach (var nested in Descendants<T>(child)) yield return nested; }
        }
    }
    sealed class Fake : IScanService
    {
        public string[] NormalizeRoots(IEnumerable<string> roots) => roots.ToArray();
        public Task<ScanOutcome> ScanAsync(ScanRequest request, IProgress<ScanProgress>? progress, CancellationToken token)
        {
            var root = new FolderEntry(@"C:\rapor", null) { LogicalBytes = 5000, FileCount = 50 };
            for (int i = 0; i < 30; i++) root.Children.Add(new(root.Path + @"\klasör-" + i.ToString("00"), root) { LogicalBytes = 3000 - i * 100, FileCount = 1 });
            var scan = new ScanResult(root) { Folders = 31, IssueCount = 1 }; scan.Issues.Add(new(root.Path, "Örnek uyarı")); return Task.FromResult(new ScanOutcome(scan, []));
        }
    }
}
