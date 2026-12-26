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
                owner = main; PendingPath(output); ListedFolders(output); Keys(output);
                if (failures.Count > 0) throw new Exception(string.Join(Environment.NewLine, failures));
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
    const string root = @"C:\example", omit = root + @"\omit";
    static readonly List<string> failures = [];
    static Window owner = null!;
    // Every case runs the real modal window.
    static void Case(string label, Func<RootsWindow, bool> steps, Func<RootsWindow, bool> expected, string[]? roots = null, Func<IEnumerable<string>, string[]>? normalize = null, string[]? excluded = null)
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
    static bool Accept(RootsWindow window, string text) { window.PathInput.Text = text; Click(window.AcceptButton); return true; }
    static bool Unchanged(RootsWindow window) => window.Paths.SequenceEqual([root]) && window.Exclusions.SequenceEqual([omit]);

    // A path that is typed but not added must not be dropped when the scope is accepted.
    static void PendingPath(string output)
    {
        string real = Directory.CreateDirectory(Path.Combine(output, "own-fixtures", "kapsam")).FullName, missing = Path.Combine(output, "own-fixtures", "yok"), inside = Directory.CreateDirectory(Path.Combine(real, "alt")).FullName;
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
    }

    // The keys that every dialog answers, sent the way the keyboard sends them: to the element that has the focus.
    static void Keys(string output)
    {
        // A key that comes again without having been released is a repetition for WPF.
        static void Press(RootsWindow w, UIElement? at, Key key, bool hold = false)
        {
            if (at != null) { at.Focus(); w.UpdateLayout(); } var source = PresentationSource.FromVisual(w)!; void Send(RoutedEvent what) => InputManager.Current.ProcessInput(new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = what });
            Send(Keyboard.PreviewKeyDownEvent); if (!hold) Send(Keyboard.PreviewKeyUpEvent);
        }
        static UIElement Item(ListBox list, string path) { list.SelectedItem = path; list.UpdateLayout(); return (UIElement)list.ItemContainerGenerator.ContainerFromItem(path); }
        bool Kept(RootsWindow w) => w.DialogResult != true && w.Paths.SequenceEqual([root]); string[] three = [@"D:\a", @"D:\b", @"D:\c"];

        Case("Enter in the path box adds the path and leaves the window open", w => { w.PathInput.Text = @"D:\Oyunlar"; Press(w, w.PathInput, Key.Enter); return w.IsVisible && w.PathInput.Text.Length == 0 && w.Paths.SequenceEqual([root, @"D:\Oyunlar"]); }, w => w.DialogResult != true);
        Case("Enter in the empty path box accepts the scope", w => { w.PathInput.Text = "  "; Press(w, w.PathInput, Key.Enter); return !w.IsVisible; }, w => w.DialogResult == true && w.Paths.SequenceEqual([root]) && w.Exclusions.SequenceEqual([omit]));
        Case("Add with one Enter and accept with the next", w => { w.PathInput.Text = @"D:\Oyunlar"; Press(w, w.PathInput, Key.Enter); Press(w, null, Key.Enter); return !w.IsVisible; }, w => w.DialogResult == true && w.Paths.SequenceEqual([root, @"D:\Oyunlar"]));
        Case("Enter that is held down adds the path but does not accept the scope", w => { w.PathInput.Text = @"D:\Oyunlar"; Press(w, w.PathInput, Key.Enter, hold: true); Press(w, null, Key.Enter, hold: true); Press(w, null, Key.Enter); return w.IsVisible && w.Paths.Length == 2; }, w => w.DialogResult != true);
        Case("Enter in the list accepts the scope as well", w => { Press(w, Item(w.IncludedList, root), Key.Enter); return !w.IsVisible; }, w => w.DialogResult == true);
        Case("A scope that is not valid stays open with Enter, too", w => { w.IncludedList.Items.Clear(); Press(w, w.PathInput, Key.Enter); return w.IsVisible && w.Note.Text.Contains("En az bir klasör"); }, w => w.DialogResult != true);

        Case("Delete takes the selected folder out of the list and stays there", w => { Press(w, Item(w.IncludedList, @"D:\b"), Key.Delete); return w.Paths.SequenceEqual([@"D:\a", @"D:\c"]) && w.IncludedList.IsKeyboardFocusWithin && Equals(w.IncludedList.SelectedItem, @"D:\c"); }, w => w.DialogResult != true, three, excluded: []);
        Case("So it can be pressed again, up to the last one", w => { Press(w, Item(w.IncludedList, @"D:\b"), Key.Delete); Press(w, null, Key.Delete); bool one = w.Paths.SequenceEqual([@"D:\a"]) && Equals(w.IncludedList.SelectedItem, @"D:\a"); Press(w, null, Key.Delete); Press(w, null, Key.Delete); return one && w.Paths.Length == 0 && w.IsVisible; }, w => w.DialogResult != true, three, excluded: []);
        Case("Delete also works in the list of excluded folders, and only there", w => { w.SelectExclusions(true); w.UpdateLayout(); Press(w, Item(w.ExcludedList, omit), Key.Delete); return w.Exclusions.Length == 0 && w.Paths.SequenceEqual([root]); }, w => w.DialogResult != true);
        Case("Delete in the path box is for the text, although a folder is selected", w => { w.IncludedList.SelectedItem = root; w.PathInput.Text = "abc"; w.PathInput.CaretIndex = 0; Press(w, w.PathInput, Key.Delete); return w.PathInput.Text == "bc" && w.Paths.SequenceEqual([root]); }, w => w.DialogResult != true);
        Case("It does nothing at the end of the text or in an empty box", w => { w.IncludedList.SelectedItem = root; Press(w, w.PathInput, Key.Delete); return w.Paths.SequenceEqual([root]); }, w => w.DialogResult != true);

        Case("There is a button to leave without a change", w => { w.AddFolders([@"D:\Oyunlar"]); w.UpdateLayout(); Screenshot((FrameworkElement)w.Content, Path.Combine(output, "scope-540-keys.png")); bool seen = w.CancelButton.IsVisible && Equals(w.CancelButton.Content, "İptal"); if (seen) Click(w.CancelButton); return seen && !w.IsVisible; }, w => w.DialogResult != true);
        Case("Escape does the same", w => { Press(w, w.PathInput, Key.Escape); return !w.IsVisible; }, Kept);
    }
    // The list shows what will be scanned. A folder that the scope would leave out does not get into it, or leaves it at once, and the window says so.
    static void ListedFolders(string output)
    {
        const string drive = @"C:\", covered = @"C:\ bu klasörü zaten kapsıyor. Yalnızca bu klasörü taramak için C:\ yolunu listeden çıkarın.";
        string real = Path.Combine(output, "own-fixtures", "kapsam"), inside = Path.Combine(real, "alt"), missing = Path.Combine(real, "yok");
        void Add(RootsWindow w, string text) { w.PathInput.Text = text; Click(w.AddPathButton); }
        void Enter(RootsWindow w, string text) { w.PathInput.Text = text; w.PathInput.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(w)!, 0, Key.Enter) { RoutedEvent = UIElement.KeyDownEvent }); }
        bool Refused(RootsWindow w, string text, string note, params string[] paths) => w.IsVisible && w.PathInput.Text == text && w.PathInput.IsKeyboardFocused && w.Note.Text == note && w.Paths.SequenceEqual(paths);
        bool Listed(RootsWindow w, params string[] paths) => w.IsVisible && w.PathInput.Text.Length == 0 && w.Paths.SequenceEqual(paths);
        bool Open(RootsWindow w) => w.DialogResult != true;

        Case("The button does not add a folder that a listed one covers", w => { Add(w, root); return Refused(w, root, covered, drive); }, Open, [drive]);
        Case("Neither does Enter", w => { Enter(w, root); return Refused(w, root, covered, drive); }, Open, [drive]);
        Case("Case and a trailing backslash do not matter", w => { Add(w, @"c:\EXAMPLE\alt\"); return Refused(w, @"c:\EXAMPLE\alt\", @"C:\Example\ bu klasörü zaten kapsıyor. Yalnızca bu klasörü taramak için C:\Example\ yolunu listeden çıkarın.", @"C:\Example\"); }, Open, [@"C:\Example\"]);
        Case("The same folder in another spelling is not listed twice", w => { Add(w, @"c:\EXAMPLE\"); return Listed(w, root); }, Open);
        Case("A folder that fits is added and removes the text about the last one", w => { Add(w, root); Add(w, @"D:\Oyunlar"); return Listed(w, drive, @"D:\Oyunlar") && !w.Note.Text.Contains("kapsıyor"); }, Open, [drive]);
        Case("So does removing the covering folder, and then the path can be added", w => { Add(w, root); w.IncludedList.SelectedItems.Add(drive); Click(w.RemoveButton); bool stale = w.Note.Text.Contains("kapsıyor"); Click(w.AddPathButton); return !stale && Listed(w, root); }, Open, [drive]);
        Case("A folder that covers listed ones replaces them and says how many", w => { Add(w, drive); w.UpdateLayout(); Screenshot((FrameworkElement)w.Content, Path.Combine(output, "scope-540-replaced.png")); return Listed(w, @"D:\Oyunlar", drive) && w.Note.Text == @"C:\ eklendi; kapsadığı 2 klasör listeden çıkarıldı."; }, Open, [root, @"D:\Oyunlar", @"C:\Users\"]);
        Case("Typed and accepted, it shows that before the window closes", w => { Accept(w, drive); bool told = Listed(w, drive) && w.Note.Text == @"C:\ eklendi; kapsadığı 1 klasör listeden çıkarıldı."; Click(w.AcceptButton); return told; }, w => w.DialogResult == true && w.Paths.SequenceEqual([drive]) && w.Exclusions.SequenceEqual([omit]));
        Case("Of several chosen folders the ones that fit are added and the others are named", w =>
        {
            w.AddFolders([@"D:\a", root + @"\x", @"D:\b", root + @"\y"]); w.UpdateLayout(); Screenshot((FrameworkElement)w.Content, Path.Combine(output, "scope-540-several.png")); log.Add("Birden çok: " + w.Note.Text);
            return Listed(w, root, @"D:\a", @"D:\b") && w.Note.Text == @"Eklenmedi: C:\example\x, C:\example\y. C:\example bunları zaten kapsıyor; yalnızca bunları taramak için C:\example yolunu listeden çıkarın.";
        }, Open);
        Case("A single chosen folder is refused with the same text as a typed one", w => { w.AddFolders([root]); return w.Note.Text == covered && Listed(w, drive); }, Open, [drive]);
        Case("Chosen folders may cover each other", w => { w.AddFolders([@"D:\a\b", @"D:\a", @"D:\a\c"]); return Listed(w, root, @"D:\a") && w.Note.Text.Contains(@"D:\a eklendi; kapsadığı 1 klasör") && w.Note.Text.Contains(@"Eklenmedi: D:\a\c."); }, Open);
        Case("A path that is not valid is added and refused later, as before", w => { Add(w, @"\\sunucu\paylaşım"); bool added = Listed(w, root, @"\\sunucu\paylaşım"); Click(w.AcceptButton); return added && w.IsVisible && w.Note.Text.Contains("Yalnızca yerel sürücüler destekleniyor"); }, Open);
        Case("A folder that does not exist is named as such, not as covered", w =>
        {
            Accept(w, missing); bool accepted = !w.IsVisible, named = w.Note.Text.StartsWith(missing) && w.PathInput.Text == missing && w.Paths.SequenceEqual([real]);
            Add(w, missing); return !accepted && named && Listed(w, real, missing);
        }, Open, [real], MultiScan.NormalizeRoots, []);
        Case("Nor does it replace the listed folders", w => { Add(w, missing); return Listed(w, missing + @"\alt", missing); }, Open, [missing + @"\alt"], MultiScan.NormalizeRoots, []);
        Case("The checks of the real scan refuse a covered folder that exists", w => { Add(w, inside); return w.PathInput.Text == inside && w.Note.Text.StartsWith(real + " bu klasörü zaten kapsıyor.") && w.Paths.SequenceEqual([real]); }, Open, [real], MultiScan.NormalizeRoots, []);

        const string windows = @"C:\Windows", within = "Bu klasör hariç tutulan C:\\Windows içinde; taramak için onu hariç tutulanlardan çıkarın.", itself = "Bu klasör hariç tutulanlarda; taramak için onu hariç tutulanlardan çıkarın.";
        Case("A folder inside an excluded one is not called covered", w => { Add(w, windows + @"\System32"); return Refused(w, windows + @"\System32", within, drive); }, Open, [drive], null, [windows]);
        Case("Neither is the excluded folder itself", w => { Add(w, @"c:\windows\"); return Refused(w, @"c:\windows\", itself, drive); }, Open, [drive], null, [windows]);
        Case("Accepting the scope gives the same reason", w => { Accept(w, windows + @"\System32"); bool inner = Refused(w, windows + @"\System32", within, drive); Accept(w, windows); return inner && Refused(w, windows, itself, drive); }, Open, [drive], null, [windows]);
        Case("Once it is no longer excluded, the covering folder is the reason", w => { Add(w, windows); w.SelectExclusions(true); w.ExcludedList.SelectedItems.Add(windows); Click(w.RemoveButton); w.SelectExclusions(false); Add(w, windows); return Refused(w, windows, covered, drive); }, Open, [drive], null, [windows]);
        Case("A name that only begins like the excluded one is not excluded", w => { Add(w, windows + "2"); return Refused(w, windows + "2", covered, drive); }, Open, [drive], null, [windows]);
        Case("Chosen folders name the excluded one as well", w => { w.AddFolders([windows + @"\System32", @"D:\a", windows, root]); log.Add("Hariç ve kapsanan: " + w.Note.Text); return Listed(w, drive, @"D:\a") && w.Note.Text.Contains(@"Eklenmedi: C:\Windows\System32, C:\Windows. Hariç tutulanlarda (C:\Windows); taramak için onu hariç tutulanlardan çıkarın.") && w.Note.Text.Contains(@"Eklenmedi: C:\example."); }, Open, [drive], null, [windows]);
        Case("An exclusion below another one is still added", w => { w.SelectExclusions(true); Add(w, omit + @"\nested"); return w.PathInput.Text.Length == 0 && w.Exclusions.SequenceEqual([omit, omit + @"\nested"]); }, Open);
        try
        {
            L.Use("en");
            Case("The English texts agree with the number", w => { Add(w, drive); bool one = w.Note.Text == @"C:\ was added; 1 folder that it covers was removed from the list."; w.IncludedList.Items.Clear(); w.AddFolders([root, windows, drive]); return one && w.Note.Text == @"C:\ was added; 2 folders that it covers were removed from the list."; }, Open);
            Case("The excluded folder is named in English too", w => { Add(w, windows + @"\System32"); bool inner = w.Note.Text == @"This folder is inside the excluded C:\Windows; to scan it, remove that from the excluded folders."; Add(w, windows); return inner && w.Note.Text == "This folder is excluded; to scan it, remove it from the excluded folders."; }, Open, [drive], null, [windows]);
        }
        finally { L.Use("tr"); }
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
