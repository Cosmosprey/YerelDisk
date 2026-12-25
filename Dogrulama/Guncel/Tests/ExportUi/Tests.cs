using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Interop;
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
            foreach (Func<View, Task> test in new Func<View, Task>[] { ErrorText })
            {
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
