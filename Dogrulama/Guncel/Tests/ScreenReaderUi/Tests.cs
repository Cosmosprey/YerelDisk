using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using YerelDisk;
using YerelDisk.Presentation;
using YerelDisk.Wpf;

// What a screen reader is told. The names come from the automation peers, the objects that Windows asks, and not from the attached
// property: a control can have the property and still be unreachable, or have a name without it.
internal static class ScreenReaderUiTests
{
    static readonly List<string> log = [];
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); log.Add("PASS " + label); }
    static async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); }

    [STAThread]
    static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
        string output = Path.GetFullPath(args[0]); Directory.CreateDirectory(output);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/YerelDisk;component/Theme.xaml") });
        var errors = new StringWriter(); PresentationTraceSources.DataBindingSource.Listeners.Add(new TextWriterTraceListener(errors)); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        app.Startup += async (_, _) =>
        {
            int failures = 0;
            foreach (Func<Task> test in new Func<Task>[] { FolderRows, EveryView, ScrolledRows, ButtonsAndBoxes, EverythingFocusable, LanguageSwitch })
            {
                if (args.Length > 1 && !args[1].Split(',').Contains(test.Method.Name)) continue;
                try { L.Use("tr"); await test(); }
                catch (Exception ex) { failures++; log.Add("FAIL " + test.Method.Name + ": " + ex); }
            }
            L.Use("tr"); PresentationTraceSources.DataBindingSource.Flush();
            if (errors.ToString().Length > 0) { failures++; log.Add("FAIL Binding errors: " + errors); }
            if (failures == 0) log.Add($"ALL CHECKS PASSED ({log.Count(line => line.StartsWith("PASS "))})");
            File.WriteAllLines(Path.Combine(output, "results.txt"), log); Console.WriteLine(log[^1]); app.Shutdown(failures == 0 ? 0 : 1);
        };
        return app.Run();
    }
    static MainWindow Open(WorkspaceViewModel model, double width = 1480, double height = 940)
    {
        var window = new MainWindow(model) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -24000, Top = 0, Width = width, Height = height, ShowInTaskbar = false, ShowActivated = false };
        window.Show(); return window;
    }
    static AutomationPeer Peer(UIElement element) => UIElementAutomationPeer.CreatePeerForElement(element) ?? throw new Exception($"Nothing is told about a {element.GetType().Name}");
    static string Name(UIElement element) => Peer(element).GetName();
    // Rows and cells as Windows sees them. Without a client the peers keep their first children, so they are asked again after every change.
    static (string Row, string[] Cells, object Item)[] Rows(DataGrid grid)
    {
        grid.UpdateLayout(); var peer = Peer(grid); peer.ResetChildrenCache();
        return [.. (peer.GetChildren() ?? []).OfType<DataGridItemAutomationPeer>().Where(row => grid.ItemContainerGenerator.ContainerFromItem(row.Item) != null)
            .Select(row => { row.ResetChildrenCache(); return (row.GetName(), row.GetChildren().OfType<DataGridCellItemAutomationPeer>().Select(cell => cell.GetName()).ToArray(), row.Item); })];
    }
    // Neither empty nor the name of a type, a record or a symbol.
    static bool Readable(string name) => name.Any(char.IsLetterOrDigit) && !name.Contains("YerelDisk.") && !name.Contains(" { ") && !name.Contains("System.") && !"▤▥◇△↕⚙↑×→◫".Any(name.Contains);

    static async Task FolderRows()
    {
        using var model = new WorkspaceViewModel(new Fake()); var window = await Scanned(model);
        var rows = Rows(window.ResultsGrid); foreach (var row in rows) log.Add(row.Row + " | " + string.Join(" | ", row.Cells));
        Check(rows.Select(row => row.Row).SequenceEqual(["Oyunlar. Boyut: 8,00 GiB", "Belgeler. Boyut: 5,00 GiB · kısmi. Uyarı: 3", "Eski. Boyut: 2,00 GiB · son ölçüm", "Kapalı. Boyut bilinmiyor"]), "A folder row says its name, its size with the doubt about it, and its warnings");
        Check(rows.All(row => row.Cells[0] == row.Row), "The first cell, where the arrow keys arrive, says the same");
        Check(rows[1].Cells.Skip(1).SequenceEqual(["5,00 GiB · kısmi", "5,00 GiB", "1.234", "3", "Kısmi ölçüm"]) && rows[3].Cells.Skip(1).SequenceEqual(["Boyut bilinmiyor", "Ölçülemedi", "Bilinmiyor", "0", "Boyut bilinmiyor"]), "Every other cell says its own text");
        window.Close();
    }

    // Whatever a cell shows has to be in its name, also in the cells that are drawn from several texts.
    static async Task EveryView()
    {
        using var model = new WorkspaceViewModel(new Fake(), new Fake()); var window = await Scanned(model); var missed = new List<string>();
        foreach (bool technical in new[] { false, true })
        {
            model.TechnicalColumns = technical;
            foreach (var (view, list) in new[] { (WorkspaceView.Folders, 0), (WorkspaceView.Files, 0), (WorkspaceView.Review, 0), (WorkspaceView.Review, 1), (WorkspaceView.Issues, 0) })
            {
                await window.NavigateAsync(view); if (view == WorkspaceView.Review) { model.ReviewMinimum = 0; await model.SetReviewCollectionAsync(list); await model.Inventory.InspectAsync(); }
                window.ConfigureColumns(); await Idle(); var rows = Rows(window.ResultsGrid); string where = $"{view} {list}{(technical ? ", all columns" : "")}"; int shown = 0;
                log.Add($"{where}: {rows[0].Row} | {string.Join(" | ", rows[0].Cells)}");
                foreach (var row in rows)
                {
                    if (!Readable(row.Row)) missed.Add($"{where}, row: {row.Row}");
                    var cells = Descendants<DataGridCell>(window.ResultsGrid.ItemContainerGenerator.ContainerFromItem(row.Item)).ToArray();
                    foreach (var cell in cells)
                    {
                        string name = Name(cell); if (name.Length == 0 || !row.Cells.Contains(name) || !Readable(name)) missed.Add($"{where}, cell {cell.Column.SortMemberPath}: {name}");
                        foreach (string text in Descendants<TextBlock>(cell).Where(text => text.IsVisible && text.Text.Length > 0).Select(text => text.Text)) { shown++; if (!name.Contains(text)) missed.Add($"{where}, cell {cell.Column.SortMemberPath} shows but does not say: {text}"); }
                    }
                }
                if (rows.Length == 0 || shown == 0) missed.Add(where + ": nothing to read");
            }
        }
        Check(missed.Count == 0, missed.Count == 0 ? "Rows and cells of every list say what they show" : string.Join(" || ", missed.Distinct().Take(12)));
        await window.NavigateAsync(WorkspaceView.Review); await model.SetReviewCollectionAsync(0); window.ConfigureColumns(); await Idle();
        var candidate = Rows(window.ResultsGrid).Single(row => row.Row.StartsWith("Package Cache")); log.Add("Aday: " + candidate.Row);
        Check(candidate.Row.StartsWith("Package Cache. Uygulama kurulum paketleri. Boyut: 1,00 GiB. Elle silmeyin"), "A candidate says its purpose and whether it must be left alone");
        await model.SetReviewCollectionAsync(1); window.ConfigureColumns(); await Idle(); var area = Rows(window.ResultsGrid)[0]; log.Add("Alan: " + area.Row + " | " + area.Cells[2]);
        Check(area.Row == @"Oyunlar. Üst konum: C:\demo. Boyut: 8,00 GiB. Yol kaydı: Örnek Uygulama" && area.Cells[0] == area.Row && !area.Cells[2].Contains(".."), "Another large area says where it is and which application is registered there");
        model.Inventory.Forget(); await Idle(); Check(Rows(window.ResultsGrid)[0].Row.EndsWith("8,00 GiB"), "Dropped registrations are not read any more");
        await window.NavigateAsync(WorkspaceView.Issues); await Idle();
        Check(Rows(window.ResultsGrid)[0].Row == @"C:\demo\Kapalı. Erişim engellendi", "A warning says the place and the reason");
        window.Close();
    }

    // The table reuses its rows while it scrolls.
    static async Task ScrolledRows()
    {
        using var model = new WorkspaceViewModel(new Fake()); var window = await Scanned(model); await window.NavigateAsync(WorkspaceView.Files); await Idle();
        foreach (int at in new[] { 150, 20, 199 })
        {
            var item = model.Rows[at]; window.ResultsGrid.ScrollIntoView(item); await Idle(); var rows = Rows(window.ResultsGrid);
            Check(rows.Any(row => ReferenceEquals(row.Item, item)) && rows.All(row => row.Row.StartsWith(((FileEntry)row.Item).Name + ". Boyut: ") && row.Cells[0] == row.Row), $"After scrolling to row {at} every row says its own file");
        }
        window.Close();
    }

    static async Task ButtonsAndBoxes()
    {
        using var model = new WorkspaceViewModel(new Fake()); var window = await Scanned(model);
        T Find<T>(Func<T, bool> which) where T : DependencyObject => Descendants<T>(window).Single(which);
        Check(Name(Find<Button>(button => button.Content is "↑")) == "Üst klasöre dön" && Name(Find<Button>(button => button.Content is "×")) == "Aramayı temizle", "The buttons that show only a symbol say what they do");
        Check(new UIElement[] { window.FoldersNav, window.FilesNav, window.ReviewNav, window.IssuesNav, window.SettingsNav, window.ComparisonButton }.Select(Name).SequenceEqual(["Klasörler", "Büyük dosyalar", "İnceleme adayları", "Uyarılar", "Ayarlar", "Tarama farkı"]), "The pages are named without the symbol in front of them");
        await window.NavigateAsync(WorkspaceView.Review); model.ReviewMinimum = 0; await model.RefreshAsync(); model.SelectedRow = model.Rows[0];
        foreach (double width in new[] { 1480d, 940d })
        {
            window.Width = width; await Idle(); window.UpdateLayout();
            var note = Find<ComboBox>(box => box.IsVisible && box.SelectedItem is FeedbackChoice); Check(Name(note) == "Oturumluk kişisel aday notu", $"The box for the personal note has a name ({width})");
            foreach (var box in Descendants<ComboBox>(window).Where(box => box.IsVisible).ToArray())
            {
                box.IsDropDownOpen = true; await Idle(); var peer = Peer(box); peer.ResetChildrenCache(); string[] choices = [.. (peer.GetChildren() ?? []).OfType<ListBoxItemAutomationPeer>().Select(choice => choice.GetName())]; box.IsDropDownOpen = false; await Idle();
                log.Add(Name(box) + ": " + string.Join(" / ", choices));
                Check(choices.Length == box.Items.Count && choices.SequenceEqual(box.Items.Cast<object>().Select(item => item is Choice choice ? choice.Label : ((FeedbackChoice)item).Label)), $"Its choices are read as they are shown: {Name(box)} ({width})");
            }
        }
        window.Close();
    }

    // Everything that takes the keyboard focus, in every page and window.
    static async Task EverythingFocusable()
    {
        using var model = new WorkspaceViewModel(new Fake()); var window = await Scanned(model); var missed = new List<string>(); int seen = 0;
        void Look(string where, Visual root)
        {
            foreach (var element in Descendants<UIElement>(root).Where(element => element.Focusable && element.IsVisible))
            {
                seen++; string kind = $"{where}: {element.GetType().Name} {(element as FrameworkElement)?.Name}"; var peer = UIElementAutomationPeer.CreatePeerForElement(element);
                if (peer == null) missed.Add(kind + " is not told at all"); else if (!Readable(peer.GetName())) missed.Add($"{kind} is called '{peer.GetName()}'");
            }
        }
        foreach (double width in new[] { 1480d, 940d })
        {
            window.Width = width;
            foreach (var view in new[] { WorkspaceView.Files, WorkspaceView.Review, WorkspaceView.Issues, WorkspaceView.Settings, WorkspaceView.Folders }) { await window.NavigateAsync(view); model.SelectedRow = model.Rows.FirstOrDefault(); await Idle(); window.UpdateLayout(); Look($"{view} {width}", window); }
            foreach (var presentation in new[] { FolderPresentation.Distribution, FolderPresentation.Treemap, FolderPresentation.Table }) { await model.SetFolderPresentationAsync(presentation); await Idle(); window.UpdateLayout(); Look($"{presentation} {width}", window); }
        }
        var profiles = new ScanProfiles(); profiles.Save("Oyun", [@"C:\demo"], []);
        var population = new PopulationWindow(model.Scan!, model.Scan!.Root); var references = new ReferenceLibraryWindow(ReferenceLibrary.Load(null)); var scope = new RootsWindow([@"C:\demo"], MultiScan.NormalizeRootPaths, [@"C:\demo\Eski"]);
        foreach (var other in new Window[] { scope, new ProfilesWindow(profiles, [@"C:\demo"], []), new DetailsWindow(model.Details), new ComparisonWindow(model.Scan!, DateTimeOffset.Now, ReferenceLibrary.Load(null)), references, population })
        {
            other.WindowStartupLocation = WindowStartupLocation.Manual; other.Left = -24000; other.Top = 0; other.ShowInTaskbar = false; other.ShowActivated = false; other.Show(); await Idle();
            if (ReferenceEquals(other, scope)) { Check(Name(scope.IncludedList) == "Taranacak klasörler", "The list of folders to scan has a name"); scope.SelectExclusions(true); await Idle(); Check(Name(scope.ExcludedList) == "Hariç tutulan klasörler", "So does the list of excluded folders"); }
            if (ReferenceEquals(other, references)) references.References.ItemsSource = new[] { new RecentReference(@"C:\demo\ilk.ydm", new DateTimeOffset(2026, 3, 4, 5, 6, 0, TimeSpan.FromHours(3)), 2048) };
            if (ReferenceEquals(other, population)) { for (int i = 0; i < 100 && !population.AnalysisTabs.IsEnabled && population.TypesGrid.ItemsSource == null; i++) { await Task.Delay(20); await Idle(); } population.AnalysisTabs.IsEnabled = true; population.TypesGrid.ItemsSource = new[] { new PopulationTypeRow(".log", 1234, 4096, 0.5) }; population.AreasGrid.ItemsSource = new[] { new PopulationAreaRow(@"C:\demo\Oyunlar", null, 12, 4096, false, 0.5) }; }
            await Idle(); other.UpdateLayout(); Look(other.GetType().Name, other);
            foreach (var tab in Descendants<TabControl>(other).SelectMany(tabs => tabs.Items.Cast<TabItem>()).ToArray()) { tab.IsSelected = true; await Idle(); other.UpdateLayout(); Look(other.GetType().Name + " " + tab.Header, other); }
            foreach (var grid in Descendants<DataGrid>(other).Where(grid => grid.IsVisible)) foreach (var row in Rows(grid)) { log.Add($"{grid.Name}: {row.Row}"); if (!Readable(row.Row) || !row.Row.Contains(row.Cells[0])) missed.Add($"{grid.Name}, row: {row.Row}"); }
            if (ReferenceEquals(other, population)) { population.AnalysisTabs.SelectedIndex = 0; await Idle(); foreach (var row in Rows(population.TypesGrid)) { log.Add("TypesGrid: " + row.Row); if (!Readable(row.Row) || !row.Row.Contains(row.Cells[0])) missed.Add("TypesGrid, row: " + row.Row); } }
            other.Close();
        }
        Check(missed.Count == 0, missed.Count == 0 ? $"Everything that can take the keyboard has a name" : string.Join(" || ", missed.Distinct()));
        log.Add($"Bakılan öğe: {seen}"); window.Close();
    }

    static async Task LanguageSwitch()
    {
        using var model = new WorkspaceViewModel(new Fake()); var turkish = await Scanned(model);
        var english = turkish.SwitchLanguage("en")!; await Idle(); var rows = Rows(english.ResultsGrid); log.Add(string.Join(" | ", rows.Select(row => row.Row)));
        Check(rows.Select(row => row.Row).SequenceEqual(["Oyunlar. Size: 8.00 GiB", "Belgeler. Size: 5.00 GiB · partial. Warnings: 3", "Eski. Size: 2.00 GiB · latest measurement", "Kapalı. Size unknown"]) && rows.All(row => row.Cells[0] == row.Row), "After the switch the rows speak English");
        Check(Descendants<Button>(english).Where(button => button.Content is "↑" or "×").Select(Name).SequenceEqual(["Go to the parent folder", "Clear search"]) && Name(english.FoldersNav) == "Folders" && Name(english.SettingsNav) == "Settings", "So do the buttons and the pages");
        await english.NavigateAsync(WorkspaceView.Review); model.ReviewMinimum = 0; await model.RefreshAsync(); await Idle();
        Check(Rows(english.ResultsGrid).All(row => row.Row.Contains("Size: ") && !row.Row.Contains("Boyut")) && L.MissingKeys.Count == 0, "Every text has an English one: " + string.Join(", ", L.MissingKeys.Take(3)));
        var scope = new RootsWindow([@"C:\demo"], MultiScan.NormalizeRootPaths); Check(Name(scope.IncludedList) == "Folders to scan" && Name(scope.ExcludedList) == "Excluded folders", "The lists of the scope window follow as well");
        var back = english.SwitchLanguage("tr")!; await back.NavigateAsync(WorkspaceView.Folders); await Idle(); Check(Rows(back.ResultsGrid)[0].Row == "Oyunlar. Boyut: 8,00 GiB" && Name(back.FoldersNav) == "Klasörler", "Back in Turkish the names are Turkish again");
        back.Close();
    }
    static async Task<MainWindow> Scanned(WorkspaceViewModel model) { var window = Open(model); model.Roots.Add(@"C:\demo"); await model.ScanAsync(); await Idle(); window.UpdateLayout(); return window; }
    static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) { var child = VisualTreeHelper.GetChild(root, i); if (child is T match) yield return match; foreach (var nested in Descendants<T>(child)) yield return nested; }
    }

    sealed class Fake : IScanService, IInventoryProvider
    {
        const long Gib = 1L << 30;
        public Task<InventorySnapshot> ReadAsync(CancellationToken token) => Task.FromResult(new InventorySnapshot(DateTimeOffset.Now, DateTimeOffset.Now, [new("Örnek Uygulama", "", "1", @"C:\demo\Oyunlar", "fixture")], [new("fixture", InventoryReadState.Complete, 1, 0, 0)]));
        public string[] NormalizeRoots(IEnumerable<string> roots) => roots.ToArray();
        public Task<ScanOutcome> ScanAsync(ScanRequest request, IProgress<ScanProgress>? progress, CancellationToken token)
        {
            var root = new FolderEntry(@"C:\demo", null) { LogicalBytes = 20 * Gib, AllocatedBytes = 20 * Gib, FileCount = 5000, IssueCount = 3 };
            FolderEntry Add(string name, long size, MeasurementState state = MeasurementState.Measured, int issues = 0) { var folder = new FolderEntry(root.Path + "\\" + name, root) { LogicalBytes = size, AllocatedBytes = size, FileCount = 1234, IssueCount = issues, Measurement = state }; root.Children.Add(folder); return folder; }
            Add("Belgeler", 5 * Gib, MeasurementState.Partial, 3); Add("Oyunlar", 8 * Gib); Add("Kapalı", 0, MeasurementState.Unknown); Add("Eski", 2 * Gib, MeasurementState.Previous);
            var scan = new ScanResult(root) { Folders = 5, IssueCount = 3 };
            scan.Files.Add(new(@"C:\demo\Oyunlar\film.mkv", 4 * Gib, 4 * Gib, new DateTime(2026, 3, 4, 5, 6, 0), false, "")); scan.Files.Add(new(@"C:\demo\Belgeler\açık.db", Gib, null, new DateTime(2026, 3, 4, 5, 6, 0), false, "", Unverified: true));
            for (int i = 0; i < 198; i++) scan.Files.Add(new($@"C:\demo\Oyunlar\parça-{i:000}.pak", Gib - i, Gib, new DateTime(2026, 3, 4, 5, 6, 0), false, ""));
            scan.Issues.Add(new(@"C:\demo\Kapalı", "Erişim engellendi"));
            return Task.FromResult(new ScanOutcome(scan, [new(@"C:\demo\Package Cache", Gib, Gib, 8, "Kurulum verileri", "Bilinen konum", "PACKAGE-CACHE", "Bilinen konum.", "Elle silmeyin.", false, ReviewKind.Protected), new(@"C:\demo\.gradle\caches", 2 * Gib, 2 * Gib, 4, "Önbellek", "Bilinen konum", "GRADLE-CACHES", "Bilinen konum.", "Kullanımı doğrulayın.", true, ReviewKind.Cache)]));
        }
    }
}
