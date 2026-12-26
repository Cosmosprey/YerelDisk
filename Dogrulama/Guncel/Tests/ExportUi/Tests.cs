using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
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
            foreach (Func<View, Task> test in new Func<View, Task>[] { ErrorText, SavedReport, WhileSaving, ErrorThenSuccess, NoticeLifetime, CloseWhileSaving, ErrorBox, ErrorBoxByKeyboard, SmallWindow })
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

    // The error has to be told from the ordinary scope notice below it, also by somebody who does not see the colours.
    static async Task ErrorBox(View v)
    {
        await v.Window.ExportAsync(Path.Combine(fixtures, "yok", "rapor.csv"));
        foreach (bool dark in new[] { false, true })
        {
            v.Window.SetTheme(dark); await Idle(); string theme = dark ? "dark" : "light"; var box = v.ErrorBox; var notice = v.Window.ScopeNoticeCard;
            var texts = View.Descendants<TextBlock>(box).Where(text => text.IsVisible && text.Text != "Kapat").ToArray();
            Check(texts[0].Text == "Hata" && texts[0].FontWeight.ToOpenTypeWeight() >= 600 && texts[0].TranslatePoint(new Point(), box).X < texts[1].TranslatePoint(new Point(), box).X && View.Descendants<Button>(box).Single().Content is "Kapat", $"The box has a heading and a close button ({theme})");
            Check(notice.IsVisible && box.BorderThickness != notice.BorderThickness, $"Its shape differs from the scope notice, not only its colour ({theme})");
            Color surface = Of(box.Background); Color[] others = [Of(notice.Background), Of(Application.Current.Resources["Selection"]), Of(Application.Current.Resources["Surface"])];
            Check(others.All(other => Distance(surface, other) > 12), $"Its colour is neither that of the notice nor that of a selected row ({theme})");
            double heading = Contrast(Of(texts[0].Foreground), surface), message = Contrast(Of(texts.Single(text => text.Text == v.Model.Error).Foreground), surface);
            log.Add($"Karşıtlık ({theme}): başlık {heading:N1}, metin {message:N1}, kenar {Contrast(Of(box.BorderBrush), surface):N1}");
            Check(heading >= 4.5 && message >= 4.5 && Contrast(Of(box.BorderBrush), surface) >= 3, $"Heading, message and edge are readable ({theme})");
        }
        View.Descendants<Button>(v.ErrorBox).Single().RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await Idle();
        Check(!v.Model.HasError && !v.Texts().Contains("Hata") && v.Window.ScopeNoticeCard.IsVisible, "The button closes the error and nothing else");
    }
    static Color Of(object brush) => ((SolidColorBrush)brush).Color;
    static double Distance(Color a, Color b) => Math.Sqrt(Math.Pow(a.R - b.R, 2) + Math.Pow(a.G - b.G, 2) + Math.Pow(a.B - b.B, 2));
    static double Contrast(Color a, Color b)
    {
        static double Light(Color c) { double Part(byte v) { double s = v / 255.0; return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); } return 0.2126 * Part(c.R) + 0.7152 * Part(c.G) + 0.0722 * Part(c.B); }
        double x = Light(a) + 0.05, y = Light(b) + 0.05; return x > y ? x / y : y / x;
    }

    static async Task ErrorBoxByKeyboard(View v)
    {
        await v.Window.ExportAsync(Path.Combine(fixtures, "yok", "rapor.csv")); await Idle();
        var close = View.Descendants<Button>(v.ErrorBox).Single(); Keyboard.Focus(close); await Idle();
        Check(close.IsKeyboardFocused && AutomationProperties.GetName(close) == "Hatayı kapat", "The close button can be reached with the keyboard and says what it closes");
        close.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await Idle();
        Check(!v.Model.HasError && Keyboard.FocusedElement is Control { IsVisible: true, IsEnabled: true } next && next is not Window, "The focus goes on to the next control instead of getting lost");
    }

    // The smallest window with a long error, the scope notice and the metrics above the list.
    static async Task SmallWindow(View v)
    {
        // Both languages and themes are tried before the scenario fails: another machine may have several texts that are too long.
        var missed = new List<string>();
        void Expect(bool ok, string label) { if (ok) Check(true, label); else { missed.Add(label); log.Add("KALDI " + label); } }
        string target = Path.Combine(fixtures, "küçük.csv"); File.WriteAllText(target, "eski"); v.Window.Close();
        foreach (string language in new[] { "tr", "en" })
        {
            L.Use(language); using var small = await View.Open(940, 680);
            double before = small.Rows();
            using (new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read)) await small.Window.ExportAsync(target);
            foreach (bool dark in new[] { false, true })
            {
                small.Window.SetTheme(dark); await Idle(); small.Window.UpdateLayout(); string label = $"{language}, {(dark ? "dark" : "light")}";
                var content = (FrameworkElement)small.Window.Content; var box = small.ErrorBox; var close = View.Descendants<Button>(box).Single();
                Rect Place(FrameworkElement element) => element.TransformToAncestor(content).TransformBounds(new Rect(element.RenderSize));
                var message = View.Descendants<TextBlock>(box).Single(text => text.Text == small.Model.Error); double lines = message.ActualHeight / 17.3;
                log.Add($"{small.Window.ActualWidth:N0}x{small.Window.ActualHeight:N0} {label}: hatadan önce {before:N1}, hata varken {small.Rows():N1} satır; kutu {box.ActualHeight:N0} px, metin {lines:N1} satır");
                Screenshot(small.Window, $"error-940-{language}-{(dark ? "dark" : "light")}");
                Expect(Place(box).Contains(Place(message)) && Place(box).Contains(Place(close)) && !Place(message).IntersectsWith(Place(close)) && Place(box).Right <= content.ActualWidth, $"Message and close button fit into the box ({label})");
                Expect(small.Rows() >= 2, $"The list keeps two rows below the error ({label})");
            }
            var error = View.Descendants<TextBlock>(small.ErrorBox).Single(text => text.Text == small.Model.Error);
            Expect(HasRoom(error, "hata") & HasRoom(small.Window.ScopeNoticeText, "kapsam bildirimi"), $"A wider font does not take another line from the list ({language})");
            await small.Window.ExportAsync(Path.Combine(fixtures, "küçük-tamam.csv")); await Idle(); var notice = small.Window.ReportNoticeText;
            Expect(notice.IsVisible && notice.ActualWidth > 100 && notice.TranslatePoint(new Point(notice.ActualWidth, 0), (UIElement)small.Window.Content).X <= ((FrameworkElement)small.Window.Content).ActualWidth && small.Rows() == before, $"The notice of the saved report fits beside the status ({language})");
            Screenshot(small.Window, $"saved-940-{language}");
        }
        if (missed.Count > 0) throw new Exception(string.Join(" | ", missed));
    }
    // The same font is up to a few percent wider on another version of Windows. A text that just fits into its lines here needs one more there.
    static bool HasRoom(TextBlock text, string name)
    {
        double Height(double spare)
        {
            var alone = new TextBlock { Text = text.Text, TextWrapping = TextWrapping.Wrap, FontFamily = text.FontFamily, FontSize = text.FontSize, FontWeight = text.FontWeight };
            alone.Measure(new Size(text.ActualWidth / spare, double.PositiveInfinity)); return alone.DesiredSize.Height;
        }
        double now = Height(1); int percent = 0; while (percent < 40 && Height(1.01 + percent / 100.0) <= now + 0.5) percent++;
        log.Add($"{name}: {now:N1} px, %5 dar alanda {Height(1.05):N1} px, pay %{percent}, {text.Text.Length} karakter: {text.Text}");
        return Height(1.05) <= now + 0.5;
    }
    static void Screenshot(Window window, string name)
    {
        var area = (FrameworkElement)window.Content; var dpi = VisualTreeHelper.GetDpi(area);
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(area.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(area.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        var visual = new DrawingVisual(); using (var context = visual.RenderOpen()) { var all = new Rect(0, 0, area.ActualWidth, area.ActualHeight); context.DrawRectangle(window.Background, null, all); context.DrawRectangle(new VisualBrush(area) { Stretch = Stretch.Fill }, null, all); }
        bitmap.Render(visual); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap)); using var stream = File.Create(Path.Combine(fixtures, "..", name + ".png")); png.Save(stream);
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
        internal Border ErrorBox { get { DependencyObject at = Descendants<TextBlock>(Window).First(text => text.IsVisible && text.Text == Model.Error); while (at is not Border) at = VisualTreeHelper.GetParent(at); return (Border)at; } }
        internal double Rows() { Window.UpdateLayout(); return (Window.ResultsGrid.ActualHeight - Window.ResultsGrid.ColumnHeaderHeight) / Window.ResultsGrid.RowHeight; }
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
