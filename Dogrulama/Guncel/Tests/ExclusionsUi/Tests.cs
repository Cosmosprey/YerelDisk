using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using YerelDisk;
using YerelDisk.Presentation;
using YerelDisk.Wpf;

internal static class ExclusionUiTests
{
    static readonly List<string> log = [];
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); log.Add("PASS " + label); }
    static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    static void Screenshot(FrameworkElement area, string path)
    {
        var dpi = VisualTreeHelper.GetDpi(area); var bitmap = new RenderTargetBitmap((int)Math.Ceiling(area.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(area.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        var visual = new DrawingVisual(); using (var context = visual.RenderOpen()) { context.DrawRectangle((Brush)area.FindResource("Canvas"), null, new Rect(0, 0, area.ActualWidth, area.ActualHeight)); context.DrawRectangle(new VisualBrush(area) { Stretch = Stretch.Fill }, null, new Rect(0, 0, area.ActualWidth, area.ActualHeight)); } bitmap.Render(visual); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using var stream = File.Create(path); encoder.Save(stream);
    }
    [STAThread] static int Main(string[] args)
    {
        string output = Path.GetFullPath(args[0]); Directory.CreateDirectory(output);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/YerelDisk;component/Theme.xaml") });
        var errors = new StringWriter(); PresentationTraceSources.DataBindingSource.Listeners.Add(new TextWriterTraceListener(errors)); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        app.Startup += async (_, _) => {
            using var model = new WorkspaceViewModel(new FakeService()); var main = new MainWindow(model) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -24000, Top = -24000, ShowInTaskbar = false };
            var dialog = new RootsWindow([@"C:\example"], MultiScan.NormalizeRootPaths, [@"C:\example\omit"]) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -24000, Top = -24000, ShowInTaskbar = false };
            try
            {
                main.Show(); dialog.Show();
                foreach (bool dark in new[] { false, true }) foreach (double width in new[] { 540d, 760d })
                {
                    main.SetTheme(dark); dialog.Width = width; dialog.Height = width == 540 ? 480 : 600;
                    foreach (bool excluded in new[] { false, true })
                    {
                        dialog.SelectExclusions(excluded); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); dialog.UpdateLayout();
                        string label = $"scope-{width}-{(dark ? "dark" : "light")}-{(excluded ? "excluded" : "included")}";
                        var area = (FrameworkElement)dialog.Content;
                        Point bottom = dialog.AcceptButton.TranslatePoint(new Point(dialog.AcceptButton.ActualWidth, dialog.AcceptButton.ActualHeight), area);
                        Check(bottom.Y <= area.ActualHeight + 1 && bottom.X <= area.ActualWidth + 1 && dialog.AcceptButton.ActualHeight >= 30, "Scope acceptance remains visible: " + label);
                        var list = excluded ? dialog.ExcludedList : dialog.IncludedList;
                        Check(list.Visibility == Visibility.Visible && list.ActualHeight >= 35 && dialog.PathInput.ActualWidth >= 120, "Active list and path editor have usable space: " + label);
                        Screenshot(area, Path.Combine(output, label + ".png"));
                    }
                }
                dialog.SelectExclusions(true); dialog.PathInput.Text = @"C:\example\second"; Click(dialog.AddPathButton);
                Check(dialog.Exclusions.Contains(@"C:\example\second") && dialog.Paths.SequenceEqual([@"C:\example"]), "Manual path goes only to selected exclusion list");
                dialog.PathInput.Text = @"C:\EXAMPLE\SECOND"; Click(dialog.AddPathButton);
                Check(dialog.Exclusions.Length == 2 && dialog.ExcludedTab.Content.ToString()!.Contains("2"), "Duplicate manual entry is ignored and count remains correct");
                dialog.ExcludedList.SelectedItems.Add(@"C:\example\second"); Click(dialog.RemoveButton);
                Check(dialog.Exclusions.SequenceEqual([@"C:\example\omit"]), "Remove operates only on selected list");
                dialog.ExcludedList.Items.Add(@"C:\example\omit\nested");
                Check(dialog.ValidateScope() && dialog.Exclusions.SequenceEqual([@"C:\example\omit"]), "Scope acceptance canonicalizes nested exclusions");
                dialog.ExcludedList.Items.Add(@"D:\outside");
                Check(!dialog.ValidateScope() && dialog.Note.Text.Contains("altında") && dialog.Paths.Length == 1 && dialog.Exclusions.Length == 2, "Invalid scope shows actionable error without losing either list");
                dialog.ExcludedList.Items.Remove(@"D:\outside"); dialog.IncludedList.Items.Clear();
                Check(!dialog.ValidateScope() && dialog.Exclusions.Length == 1, "Empty roots cannot silently apply stale exclusions");
                dialog.Close();
                PendingPath(main, output);
                model.Roots.Add(@"C:\example"); model.Exclusions.Add(@"C:\example\omit"); await model.ScanAsync();
                Check(model.RootsLabel.Contains("1 hariç") && model.Summary!.Coverage.Contains("hariç tutuldu"), "Pending scope and finished summary are visibly distinct");
                main.Width = 940; main.Height = 680; await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); main.UpdateLayout();
                Check(main.ScopeNoticeCard.Visibility == Visibility.Visible, "Intentional exclusions keep a notice even with zero access warnings");
                Screenshot((FrameworkElement)main.Content, Path.Combine(output, "result-940-dark.png"));
                model.SelectedRow = model.Rows.OfType<FolderEntry>().First();
                Check(model.Details.FullText.Contains(@"C:\example\omit"), "Selected result full detail preserves scan exclusion paths");
                PresentationTraceSources.DataBindingSource.Flush(); Check(errors.ToString().Length == 0, "No WPF binding errors");
                log.Add($"ALL CHECKS PASSED ({log.Count(line => line.StartsWith("PASS "))})"); File.WriteAllLines(Path.Combine(output, "results.txt"), log); Console.WriteLine(log[^1]); main.Close(); app.Shutdown(0);
            }
            catch(Exception ex) { log.Add("FAIL " + ex); File.WriteAllLines(Path.Combine(output, "results.txt"), log); Console.WriteLine(ex); dialog.Close(); main.Close(); app.Shutdown(1); }
        };
        return app.Run();
    }
    // A path that is typed but not added must not be dropped when the scope is accepted. Every case runs the real modal window.
    static void PendingPath(Window owner, string output)
    {
        const string root = @"C:\example", omit = root + @"\omit";
        var failures = new List<string>();
        string real = Directory.CreateDirectory(Path.Combine(output, "own-fixtures", "kapsam")).FullName, missing = Path.Combine(output, "own-fixtures", "yok"), inside = Directory.CreateDirectory(Path.Combine(real, "alt")).FullName;
        void Case(string label, Func<RootsWindow, bool> steps, Func<RootsWindow, bool> expected, string[]? roots = null, Func<IEnumerable<string>, string[]>? normalize = null, string[]? excluded = null)
        {
            var window = new RootsWindow(roots ?? [root], normalize ?? MultiScan.NormalizeRootPaths, excluded ?? [omit]) { Owner = owner, WindowStartupLocation = WindowStartupLocation.Manual, Left = -24000, Top = -24000, Width = 540, Height = 480, ShowInTaskbar = false, ShowActivated = false };
            // Another window that is activated during the run must not take the keyboard focus away (WM_KILLFOCUS).
            window.SourceInitialized += (_, _) => ((HwndSource)PresentationSource.FromVisual(window)!).AddHook((nint _, int message, nint _, nint _, ref bool handled) => { if (message == 0x0008) handled = true; return 0; });
            bool before = false; Exception? error = null;
            // Close also after a failed step, otherwise the modal window would keep the test waiting.
            window.ContentRendered += (_, _) => { try { before = steps(window); } catch (Exception ex) { error = ex; } finally { if (window.IsVisible) window.Close(); } };
            window.ShowDialog();
            if (error != null || !before || !expected(window)) failures.Add(label + (error == null ? "" : ": " + error.Message)); else log.Add("PASS " + label);
        }
        bool Accept(RootsWindow window, string text) { window.PathInput.Text = text; Click(window.AcceptButton); return true; }
        bool Unchanged(RootsWindow window) => window.Paths.SequenceEqual([root]) && window.Exclusions.SequenceEqual([omit]);

        Case("A path left in the box joins the folders to scan", w => Accept(w, @" ""D:\Oyunlar"" "), w => w.DialogResult == true && w.Paths.SequenceEqual([root, @"D:\Oyunlar"]) && w.Exclusions.SequenceEqual([omit]));
        Case("It is enough when no folder was added before", w => { w.ExcludedList.Items.Clear(); return Accept(w, @"D:\Oyunlar"); }, w => w.DialogResult == true && w.Paths.SequenceEqual([@"D:\Oyunlar"]), []);
        Case("With the excluded folders open it joins those", w => { w.SelectExclusions(true); return Accept(w, root + @"\second"); }, w => w.DialogResult == true && w.Paths.SequenceEqual([root]) && w.Exclusions.SequenceEqual([omit, root + @"\second"]));
        Case("The tab that is open when the scope is accepted decides", w => { w.PathInput.Text = root + @"\second"; w.SelectExclusions(true); Click(w.AcceptButton); return true; }, w => w.DialogResult == true && w.Paths.SequenceEqual([root]) && w.Exclusions.Length == 2);
        Case("An invalid path keeps the window open, says why and stays in the box", w =>
        {
            Accept(w, @"\\sunucu\paylaşım"); w.UpdateLayout(); Screenshot((FrameworkElement)w.Content, Path.Combine(output, "scope-540-invalid-path.png"));
            return w.IsVisible && w.Note.Text.Contains("Yalnızca yerel sürücüler destekleniyor") && w.PathInput.Text == @"\\sunucu\paylaşım" && w.PathInput.IsKeyboardFocused && Unchanged(w);
        }, w => w.DialogResult != true);
        Case("After a correction the same click accepts the scope", w => { Accept(w, @"\\sunucu\paylaşım"); return Accept(w, @"D:\Oyunlar"); }, w => w.DialogResult == true && w.Paths.SequenceEqual([root, @"D:\Oyunlar"]));
        Case("The checks of the real scan refuse a folder that does not exist", w => { Accept(w, missing); log.Add("Klasör yok: " + w.Note.Text); return w.IsVisible && w.Note.Text.StartsWith(missing) && w.PathInput.Text == missing && w.Paths.SequenceEqual([real]); }, w => w.DialogResult != true, [real], MultiScan.NormalizeRoots, []);
        Case("An exclusion outside the selected folders keeps the window open as well", w => { w.SelectExclusions(true); Accept(w, @"D:\outside"); return w.IsVisible && w.Note.Text.Contains(@"altında olmalı: D:\outside") && w.PathInput.Text == @"D:\outside" && Unchanged(w); }, w => w.DialogResult != true);
        Case("An empty box changes nothing", w => Accept(w, "  "), w => w.DialogResult == true && Unchanged(w));

        // A folder below another selected one is left out of the scope. Without a word it looks as if the path had not been accepted.
        const string below = root + @"\Araçlar\YerelDisk", drive = @"C:\ bu klasörü zaten kapsıyor. Yalnızca bu klasörü taramak için C:\ yolunu listeden çıkarın.";
        Case("A path that a selected folder covers keeps the window open, says why and stays in the box", w =>
        {
            Accept(w, below); w.UpdateLayout(); Screenshot((FrameworkElement)w.Content, Path.Combine(output, "scope-540-covered-path.png")); log.Add("Kapsanan yol: " + w.Note.Text);
            return w.IsVisible && w.Note.Text == drive && w.PathInput.Text == below && w.PathInput.IsKeyboardFocused && w.Paths.SequenceEqual([@"C:\"]) && w.Exclusions.SequenceEqual([omit]);
        }, w => w.DialogResult != true && w.Paths.SequenceEqual([@"C:\"]), [@"C:\"]);
        Case("The lists are left exactly as they were, not only their meaning", w => { Accept(w, below); return w.IsVisible && w.Paths.SequenceEqual([@"c:/example/", @"D:\Oyunlar\"]); }, w => w.DialogResult != true, [@"c:/example/", @"D:\Oyunlar\"]);
        Case("After the box is emptied the scope is accepted as it was", w => { Accept(w, below); return w.IsVisible && Accept(w, ""); }, w => w.DialogResult == true && Unchanged(w));
        Case("After the covering folder is removed, as the text says, only the typed one is scanned", w =>
        {
            Accept(w, below); if (!w.IsVisible) return false;
            w.IncludedList.SelectedItems.Add(root); Click(w.RemoveButton); Click(w.AcceptButton); return true;
        }, w => w.DialogResult == true && w.Paths.SequenceEqual([below]), null, null, []);
        Case("The checks of the real scan say the same", w => { Accept(w, inside); return w.IsVisible && w.Note.Text.StartsWith(real + " bu klasörü zaten kapsıyor.") && w.PathInput.Text == inside && w.Paths.SequenceEqual([real]); }, w => w.DialogResult != true, [real], MultiScan.NormalizeRoots, []);
        Case("A path that is already in the list is accepted without a word", w => Accept(w, @"C:\EXAMPLE"), w => w.DialogResult == true && Unchanged(w));
        Case("So is the same path in another spelling", w => Accept(w, @"C:/example/"), w => w.DialogResult == true && Unchanged(w));
        Case("A folder whose name only begins like a selected one is not covered", w => Accept(w, root + "2"), w => w.DialogResult == true && w.Paths.SequenceEqual([root, root + "2"]));
        Case("Below an excluded folder nothing is lost, so an exclusion is accepted as before", w => { w.SelectExclusions(true); return Accept(w, omit + @"\nested"); }, w => w.DialogResult == true && Unchanged(w));
        try { L.Use("en"); Case("The English interface has a text of its own", w => { Accept(w, below); return w.IsVisible && w.Note.Text == @"C:\ already covers this folder. To scan only this folder, remove C:\ from the list."; }, w => w.DialogResult != true, [@"C:\"]); }
        finally { L.Use("tr"); }
        if (failures.Count > 0) throw new Exception(string.Join(Environment.NewLine, failures));
    }
    sealed class FakeService : IScanService
    {
        public string[] NormalizeRoots(IEnumerable<string> paths) => paths.ToArray();
        public Task<ScanOutcome> ScanAsync(ScanRequest request, IProgress<ScanProgress>? progress, CancellationToken token)
        {
            var root = new FolderEntry(@"C:\example", null) { LogicalBytes = 1024, AllocatedBytes = 4096, FileCount = 1 };
            root.Children.Add(new(@"C:\example\kept", root) { LogicalBytes = 1024, AllocatedBytes = 4096, FileCount = 1 });
            var scan = new ScanResult(root) { Folders = 2 }; ScanExclusions.Create(request.Roots, request.Exclusions).ApplyTo(scan);
            return Task.FromResult(new ScanOutcome(scan, []));
        }
    }
}
