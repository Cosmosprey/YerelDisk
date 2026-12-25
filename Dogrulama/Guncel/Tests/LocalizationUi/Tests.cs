using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using YerelDisk;
using YerelDisk.Presentation;
using YerelDisk.Wpf;

// Claude 1.31.0 (language pilot): the TR / EN switch replaces the window but keeps the model, the session-only
// lists and a clean event subscription; the main window, the column headers and the scope dialog follow the language.
internal static class UiTests
{
    static readonly List<string> log = [];
    static void Check(bool ok, string name) { if (!ok) throw new Exception(name); log.Add("PASS " + name); }

    [STAThread] static int Main(string[] args)
    {
        string output = Path.GetFullPath(args[0]); Directory.CreateDirectory(output); fixtureRoot = Path.Combine(output, "own-fixtures"); Directory.CreateDirectory(fixtureRoot); systemLanguage = L.Detect(); // before any L.Use: the Windows display language
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/YerelDisk;component/Theme.xaml") });
        app.Startup += async (_, _) =>
        {
            try
            {
                await Run(app);
                log.Add($"ALL CHECKS PASSED ({log.Count(s => s.StartsWith("PASS ", StringComparison.Ordinal))})");
                File.WriteAllLines(Path.Combine(output, "results.txt"), log); Console.WriteLine(log[^1]); app.Shutdown(0);
            }
            catch (Exception ex) { log.Add("FAIL " + ex); File.WriteAllLines(Path.Combine(output, "results.txt"), log); Console.WriteLine(ex); app.Shutdown(1); }
            finally { L.Use("tr"); }
        };
        return app.Run();
    }

    static string fixtureRoot = "", systemLanguage = "tr";
    static MainWindow Open(Application app, WorkspaceViewModel model)
    {
        var window = new MainWindow(model) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -24000, Top = 0, ShowInTaskbar = false, ShowActivated = false };
        app.MainWindow = window; window.Show(); return window;
    }
    static async Task Idle() => await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
    static object? Field(object owner, string name) => owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(owner);
    static int Listeners(WorkspaceViewModel model, out bool onlyThis, MainWindow expected)
    {
        var handlers = ((Delegate?)typeof(WorkspaceViewModel).GetField("PropertyChanged", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(model))?.GetInvocationList() ?? [];
        var windows = handlers.Where(d => d.Target is MainWindow).ToList();
        onlyThis = windows.Count == 1 && ReferenceEquals(windows[0].Target, expected);
        return windows.Count;
    }
    static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T match) yield return match;
            foreach (var item in Descendants<T>(child)) yield return item;
        }
    }
    // All user-visible strings of a window: text blocks, content, headers, tool tips, accessible names, titles, grid headers.
    static IEnumerable<string> Texts(DependencyObject root, bool visual)
    {
        var pending = new Stack<DependencyObject>(); pending.Push(root);
        while (pending.Count > 0)
        {
            var current = pending.Pop();
            if (current is Window w && w.Title is { Length: > 0 } title) yield return title;
            if (current is TextBlock t && t.Text.Length > 0) yield return t.Text;
            if (current is ContentControl { Content: string content }) yield return content;
            if (current is HeaderedContentControl { Header: string header }) yield return header;
            if (current is FrameworkElement { ToolTip: string tip }) yield return tip;
            if (current is DataGrid grid) foreach (var column in grid.Columns) if (column.Header is string h) yield return h;
            if (current is ComboBox box) foreach (var item in box.Items) { if (item is string s) yield return s; else if (item is Choice choice) yield return choice.Label; else if (item is FeedbackChoice note) yield return note.Label; }
            if (AutomationProperties.GetName(current) is { Length: > 0 } name) yield return name;
            if (visual && current is Visual or System.Windows.Media.Media3D.Visual3D)
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(current); i++) pending.Push(VisualTreeHelper.GetChild(current, i));
            foreach (object child in LogicalTreeHelper.GetChildren(current)) if (child is DependencyObject d) pending.Push(d);
        }
    }
    static readonly System.Text.RegularExpressions.Regex TurkishWords = new(
        @"\b(dosya|boyut|tarama|konum|bilinmiyor|deneysel|kayit|secim|olcum|uyari|yok|veya|icin|ile|alan|liste|klasor|hata|elle|silme|silmeyin|hedefli|yenileme|bekleme|saniye|sayfa|grafik|verileri|tekrar|indirilebilir|kontrol|nedir|neyi|bilmiyoruz|evet|sistem|kurulum|verisi|oturumda|kayda|eklendi|kaydedildi|inceleme|notu)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    static IEnumerable<string> Leaks(IEnumerable<string> texts)
        // Only exemption: the language-name tool tip itself. Templates and style setters get a binding from the Loc extension, so they follow the language too.
        => texts.Distinct().Where(t => t != "Change the interface language (Türkçe / English)"
            && (t.IndexOfAny("çğıöşüÇĞİÖŞÜ".ToCharArray()) >= 0 || TurkishWords.IsMatch(t))).Select(t => t.Length > 160 ? t[..160] : t);
    static void SidebarFits(MainWindow window, string label)
    {
        var language = window.LanguageButton.TransformToAncestor(window).Transform(new Point(0, 0));
        var settings = window.SettingsNav.TransformToAncestor(window).Transform(new Point(0, 0));
        Check(language.Y >= settings.Y + window.SettingsNav.ActualHeight && language.Y + window.LanguageButton.ActualHeight <= window.ActualHeight,
            $"Sidebar keeps the language button below the navigation and inside the window: {label}");
    }

    static async Task Run(Application app)
    {
        var fake = new FakeService(); using var model = new WorkspaceViewModel(fake);
        var window = Open(app, model);
        model.Roots.Add(@"C:\example"); await model.ScanAsync(); window.ConfigureColumns(); await Idle();
        string[] turkishHeaders = window.ResultsGrid.Columns.Select(c => c.Header?.ToString() ?? "").ToArray();
        Check(window.ChooseButton.Content is "Klasörleri seç" && window.ScanButton.Content is "Yeni tam tarama" && window.FoldersNav.Content is "▤   Klasörler"
            && turkishHeaders.Take(6).SequenceEqual(["Klasör", "Boyut", "Ayrılan alan¹", "Dosya", "Uyarı", "Ölçüm"]), "Turkish window and column headers read exactly as before");
        foreach (var size in new[] { (940d, 680d), (1480d, 940d) })
        {
            window.Width = size.Item1; window.Height = size.Item2; await Idle(); window.UpdateLayout();
            SidebarFits(window, $"tr {size.Item1}x{size.Item2}");
        }

        // Session-only lists live in the window; they must survive the language switch.
        var libraryBefore = ReferenceLibrary.Load(null); var profilesBefore = new Lazy<ScanProfiles>(() => new ScanProfiles());
        typeof(MainWindow).GetField("referenceLibrary", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, libraryBefore);
        typeof(MainWindow).GetField("scanProfiles", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, profilesBefore);
        profilesBefore.Value.Save("Session", [@"C:\example"], []);
        model.SelectedRow = model.Rows[0];
        object selectedBefore = model.SelectedRow!;

        var switched = window.SwitchLanguage("en");
        await Idle();
        Check(switched != null && L.Language == "en" && !ReferenceEquals(switched, window) && ReferenceEquals(app.MainWindow, switched), "The language switch opens a new main window");
        var english = switched!;
        Check(ReferenceEquals(english.Model, model) && !model.IsDisposed && model.Scan != null && model.Rows.Count > 0 && ReferenceEquals(model.SelectedRow, selectedBefore),
            "The same model keeps its scan result, rows and selection");
        Check(!window.IsVisible && !window.IsLoaded, "The old window is closed");
        Check(Listeners(model, out bool onlyNew, english) == 1 && onlyNew, "Only the new window listens to the model; the old subscription is gone");
        Check(ReferenceEquals(Field(english, "referenceLibrary"), libraryBefore) && ReferenceEquals(Field(english, "scanProfiles"), profilesBefore)
            && ((Lazy<ScanProfiles>)Field(english, "scanProfiles")!).Value.Profiles.Count == 1, "Session-only reference and profile lists move to the new window");
        Check(english.ChooseButton.Content is "Choose folders" && english.ScanButton.Content is "New full scan" && english.RemeasureButton.Content is "Remeasure all"
            && english.FoldersNav.Content is "▤   Folders" && english.SettingsNav.Content is "⚙   Settings" && AutomationProperties.GetName(english.LanguageButton) == "Interface language",
            "The English window shows English buttons, navigation and accessible names");
        Check(english.ResultsGrid.Columns.Select(c => c.Header?.ToString() ?? "").Take(6).SequenceEqual(["Folder", "Size", "Allocated space¹", "Files", "Warnings", "Measurement"]),
            "English column headers, with the file-count column disambiguated");
        Check(Descendants<TextBlock>(english).Any(t => t.Text == "Where is the space used?") && model.Title == "Where is the space used?", "Computed model texts are rebuilt in English");
        foreach (var size in new[] { (940d, 680d), (1480d, 940d) })
        {
            english.Width = size.Item1; english.Height = size.Item2; await Idle(); english.UpdateLayout();
            SidebarFits(english, $"en {size.Item1}x{size.Item2}");
        }

        // The scope dialog follows the language too.
        var dialog = new RootsWindow(model.Roots, model.NormalizeRoots, model.Exclusions, () => new ScanProfiles());
        Check(dialog.Title == "Scan scope" && dialog.AcceptButton.Content is "Use this scope" && dialog.ProfilesButton.Content is "Profiles…"
            && dialog.IncludedTab.Content is "To scan · 1" && dialog.ExcludedTab.Content is "Excluded · 0", "The scope dialog is English");
        // Every view of the main window and every dialog: no Turkish letter and no common Turkish word may remain in English mode.
        var leaks = new List<string>();
        // A window created and scanned while English is active: texts stored before a switch keep the language they were written in (documented), so the scan here starts in English.
        using var leakModel = new WorkspaceViewModel(new FakeService());
        var leakWindow = Open(app, leakModel);
        leakModel.Roots.Add(@"C:\example"); await leakModel.ScanAsync(); leakWindow.ConfigureColumns(); await Idle();
        foreach (var view in new[] { WorkspaceView.Files, WorkspaceView.Review, WorkspaceView.Issues, WorkspaceView.Settings, WorkspaceView.Folders })
        {
            await leakWindow.NavigateAsync(view); await Idle(); leakWindow.UpdateLayout();
            leaks.AddRange(Leaks(Texts(leakWindow, true)).Select(t => view + ": " + t));
        }
        leakWindow.UpdateLayout();
        var secondary = new Window[]
        {
            new DetailsWindow(model.Details), dialog, new ComparisonWindow(model.Scan!, DateTimeOffset.Now, ReferenceLibrary.Load(null)),
            new PopulationWindow(model.Scan!, model.Scan!.Root), new ProfilesWindow(new ScanProfiles(), model.Roots, model.Exclusions),
            new ReferenceLibraryWindow(ReferenceLibrary.Load(null))
        };
        foreach (var window2 in secondary) leaks.AddRange(Leaks(Texts(window2, false)).Select(t => window2.GetType().Name + ": " + t));
        Check(leaks.Count == 0, leaks.Count == 0 ? "No Turkish text remains in the English main window views and dialogs"
            : "Turkish text left in English mode (" + leaks.Count + "): " + string.Join(" | ", leaks.Distinct().Take(8)));
        Check(L.MissingKeys.Count == 0, "No key was looked up without an English entry: " + string.Join(", ", L.MissingKeys.Take(3)));

        // Busy: the switch must refuse, never half-apply.
        var gated = new FakeService { Gate = new TaskCompletionSource<ScanOutcome>() }; using var busyModel = new WorkspaceViewModel(gated);
        var busyWindow = Open(app, busyModel); busyModel.Roots.Add(@"C:\example");
        var running = busyModel.ScanAsync(); await Idle();
        Check(busyWindow.SwitchLanguage("tr") == null && L.Language == "en" && !busyModel.IsDisposed, "A running scan blocks the language switch and leaves the language unchanged");
        gated.Gate.SetResult(FakeService.Example()); await running; await Idle();
        Check(busyWindow.SwitchLanguage("en") == null, "Asking for the language already in use does nothing");
        busyWindow.Close();

        var turkish = english.SwitchLanguage("tr"); await Idle();
        Check(turkish != null && L.Language == "tr" && turkish.ChooseButton.Content is "Klasörleri seç" && turkish.ResultsGrid.Columns[0].Header is "Klasör"
            && CultureInfo.CurrentCulture.Name == "tr-TR" && Listeners(model, out bool onlyTurkish, turkish!) == 1 && onlyTurkish, "Switching back restores Turkish and again leaves one listener");
        turkish!.Close();
        await ReviewFlow(app);
        await PreferenceFlow(app);
        await ResetNumbers(app);
    }

    // The review candidate, the personal-note ComboBox, the seven choice lists and the CSV through a TR -> EN -> TR round trip.
    static IEnumerable<T> Logical<T>(DependencyObject root) where T : DependencyObject
    {
        foreach (object child in LogicalTreeHelper.GetChildren(root))
            if (child is DependencyObject d) { if (d is T item) yield return item; foreach (var nested in Logical<T>(d)) yield return nested; }
    }
    static string[] RowTexts(object row) => new[] { "Name", "Path", "Size", "Allocated", "Count", "Streams", "Modified", "Hint", "Kind", "Evidence", "ReviewPurpose", "ReviewSignal", "ReviewContext", "ReviewEffect", "ReviewStep", "ReviewTooltip", "Measurement", "Reason" }
        .Select(key => RowValues.Text(row, key)).ToArray();
    static async Task<(MainWindow Window, ReviewCandidate Candidate)> OpenReview(Application app, WorkspaceViewModel model)
    {
        var window = Open(app, model);
        model.Roots.Add(@"C:\Windows.old"); await model.ScanAsync(); model.ReviewMinimum = 0;
        await window.NavigateAsync(WorkspaceView.Review); await Idle();
        var candidate = model.Rows.OfType<ReviewCandidate>().First(c => c.RuleId == "WINDOWS-OLD");
        model.SelectedRow = candidate; await Idle(); window.UpdateLayout();
        return (window, candidate);
    }
    static async Task ReviewFlow(Application app)
    {
        Check(L.Language == "tr", "Review flow starts in Turkish");
        using var model = new WorkspaceViewModel(new ReviewService(), new FakeInventory());
        var (window, candidate) = await OpenReview(app, model);
        Check(candidate.Kind == ReviewKind.Protected && candidate.Evidence is { DataRisks: not FileDataRisk.None } && candidate.Category == "Sistem verisi · elle silmeyin",
            "Fixture: a protected Windows.old candidate with file-type clues and the translated category");
        model.Feedback = "Tutacağım";
        Check(model.FeedbackChoices.Select(c => c.Label).SequenceEqual(["Değerlendirilmedi", "Faydalı aday", "Yanlış eşleşme", "Tutacağım"]) && model.LimitChoices[0].Label == "10.000 dosya"
            && model.MinimumChoices[1].Label == "En az 10 MiB" && model.Feedback == "Tutacağım" && model.Details.FullText.Contains("Kişisel notun: Tutacağım", StringComparison.Ordinal),
            "Turkish choice labels, stored note and details read as before");
        var english = window.SwitchLanguage("en")!; await Idle(); english.UpdateLayout();
        Check(ReferenceEquals(model.SelectedRow, candidate) && model.Feedback == "Tutacağım", "The selected candidate and its personal note survive the switch");
        var boxes = Logical<ComboBox>(english).ToList();
        var noteBox = boxes.Where(b => b.ItemsSource is FeedbackChoice[]).ToList();
        Check(noteBox.Count == 2 && noteBox.All(b => b.SelectedValue is "Tutacağım" && b.SelectedItem is FeedbackChoice { Label: "Keep" })
            && noteBox[0].Items.Cast<FeedbackChoice>().Select(c => c.Label).First() == "Not assessed", "The personal-note ComboBoxes show the stored note in English instead of emptying or freezing");
        var labels = boxes.SelectMany(b => b.Items.Cast<object>().Select(i => i is Choice c ? c.Label : i is FeedbackChoice f ? f.Label : i.ToString() ?? "")).ToList();
        Check(boxes.Count >= 7 && labels.Count >= 25 && !Leaks(labels).Any() && model.LimitChoices[0].Label == "10,000 files" && model.MinimumChoices[1].Label == "At least 10 MiB"
            && model.WorkerChoices[0].Label.StartsWith("Automatic", StringComparison.Ordinal) && model.RefreshCacheChoices[0].Label.StartsWith("Off", StringComparison.Ordinal)
            && model.KindChoices[3].Label == "Do not delete manually" && model.ReviewCollectionChoices.Length == 2,
            "Every choice list (workers, limits, minimum size, kind, collection, refresh cache, notes) is English after the switch: " + string.Join(" | ", Leaks(labels).Take(4)));
        Check(model.Details.FullText.Contains("Your personal note: Keep", StringComparison.Ordinal) && !model.Details.FullText.Contains("Tutacağım", StringComparison.Ordinal), "The selection details name the personal note in English");
        var back = english.SwitchLanguage("tr")!; await Idle(); back.UpdateLayout();
        var turkishNote = Logical<ComboBox>(back).Where(b => b.ItemsSource is FeedbackChoice[]).ToList();
        Check(turkishNote.Count == 2 && turkishNote.All(b => b.SelectedValue is "Tutacağım" && b.SelectedItem is FeedbackChoice { Label: "Tutacağım" }) && model.LimitChoices[0].Label == "10.000 dosya"
            && model.KindChoices[3].Label == "Elle silmeyin", "Switching back restores the Turkish choice lists and keeps the note");
        back.Close();

        // English-first model: every text of the review and issue views, the details, the guidance and the CSV.
        L.Use("en");
        try
        {
            using var leakModel = new WorkspaceViewModel(new ReviewService(), new FakeInventory());
            var (leakWindow, item) = await OpenReview(app, leakModel);
            await leakModel.Inventory.InspectAsync(); leakModel.Inventory.ExportHints = true; leakModel.Feedback = "Faydalı aday"; await Idle();
            var texts = new List<string>(Texts(leakWindow, true));
            texts.AddRange(new[] { leakModel.Details.Summary, leakModel.Details.FullText, leakModel.Details.PlainText, ReviewGuidance.Details(item), ReviewGuidance.Inspection(item), ReviewGuidance.FirstStep(item) });
            texts.AddRange(leakModel.Details.Sections.SelectMany(s => new[] { s.Heading, s.Text })); texts.AddRange(RowTexts(item)); texts.AddRange(new[] { leakModel.Inventory.Status, leakModel.Inventory.Coverage, leakModel.Inventory.RowSummary(item) });
            var reviewCsv = new StringWriter(); ReportSnapshot.Capture(leakModel).Write(reviewCsv);
            texts.AddRange(reviewCsv.ToString().Split('\n'));
            await leakWindow.NavigateAsync(WorkspaceView.Issues); await Idle();
            Check(leakModel.Rows.OfType<ScanIssue>().Any(), "Fixture: the scan keeps an issue row");
            leakModel.SelectedRow = leakModel.Rows.OfType<ScanIssue>().First(); await Idle(); leakWindow.UpdateLayout();
            texts.AddRange(Texts(leakWindow, true)); texts.AddRange(new[] { leakModel.Details.Summary, leakModel.Details.FullText, leakModel.Title, leakModel.Subtitle });
            var issuesCsv = new StringWriter(); ReportSnapshot.Capture(leakModel).Write(issuesCsv); texts.AddRange(issuesCsv.ToString().Split('\n'));
            await leakWindow.NavigateAsync(WorkspaceView.Folders); await Idle();
            var foldersCsv = new StringWriter(); ReportSnapshot.Capture(leakModel).Write(foldersCsv); texts.AddRange(foldersCsv.ToString().Split('\n'));
            var leaks = Leaks(texts).ToList();
            Check(leaks.Count == 0, leaks.Count == 0 ? "No Turkish text in the English review candidate, issue, guidance, details and CSV outputs" : "Turkish text left in English review outputs (" + leaks.Count + "): " + string.Join(" | ", leaks.Take(8)));
            Check(reviewCsv.ToString().Contains("Useful candidate", StringComparison.Ordinal) && !reviewCsv.ToString().Contains("Faydalı aday", StringComparison.Ordinal) && L.MissingKeys.Count == 0,
                "The English CSV writes the personal note in English and no key was missing: " + string.Join(", ", L.MissingKeys.Take(3)));
            leakWindow.Close();
        }
        finally { L.Use("tr"); }
    }

    // Language + theme preference: only a user change writes (to a temporary file here, never to %LocalAppData%), a restart reads it back,
    // "Varsayılanlara dön" clears it, and nothing in the file but the two values.
    // Like a click: an own call of the dispatcher, without the culture that this test itself carries along.
    static async Task Click(Action action) { using (ExecutionContext.SuppressFlow()) _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Input, action); await Idle(); await Idle(); }
    // "Restore defaults" can also change the language. What is drawn afterwards has to use its numbers, too.
    static async Task ResetNumbers(Application app)
    {
        string system = L.Detect(), other = system == "tr" ? "en" : "tr"; using var model = new WorkspaceViewModel(new FakeService()); MainWindow window = null!;
        await Click(() => { L.Use(other); window = new MainWindow(model) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -24000, Top = 0, ShowInTaskbar = false, ShowActivated = false }; app.MainWindow = window; window.Show(); model.Roots.Add(@"C:\example"); _ = model.ScanAsync(); });
        await WaitUntil(() => model.Scan != null && !model.IsBusy && !model.IsRefreshing); string culture = "";
        await Click(() => typeof(MainWindow).GetMethod("ResetSettings", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, [window, new RoutedEventArgs()]));
        await WaitUntil(() => L.Language == system && !model.IsRefreshing && ((MainWindow)app.MainWindow).IsVisible);
        await Click(() => { culture = CultureInfo.CurrentCulture.Name; ((MainWindow)app.MainWindow).ConfigureColumns(); });
        window = (MainWindow)app.MainWindow; window.UpdateLayout(); var row = model.Rows.OfType<FolderEntry>().First(folder => folder.LogicalBytes >= 1024);
        var cell = window.ResultsGrid.Columns.Single(column => column.SortMemberPath == "Size").GetCellContent(row) as TextBlock; string expected; { var before = CultureInfo.CurrentCulture; CultureInfo.CurrentCulture = L.Culture; expected = PresentationText.Size(row.LogicalBytes); CultureInfo.CurrentCulture = before; }
        Check(L.Language == system && culture == L.Culture.Name && cell?.Text == expected, $"After Restore defaults changed the language, rows are written with its numbers ({cell?.Text}, {expected}, {culture})"); window.Close();
        await Click(() => L.Use("tr")); L.Use("tr");
    }
    static async Task WaitUntil(Func<bool> condition) { for (int i = 0; i < 100 && !condition(); i++) await Task.Delay(50); }
    static System.Windows.Media.Color Canvas() => ((System.Windows.Media.SolidColorBrush)Application.Current.Resources["Canvas"]).Color;
    static async Task PreferenceFlow(Application app)
    {
        string real = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "YerelDisk-ayarlar.json");
        bool realExisted = File.Exists(real); var realStamp = realExisted ? File.GetLastWriteTimeUtc(real) : default;
        string store = Path.Combine(fixtureRoot, "ayarlar.json"); File.Delete(store);
        MethodInfo Handler(string name) => typeof(MainWindow).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
        static string Text(string path) => File.Exists(path) ? File.ReadAllText(path) : "";

        // Start in the Windows language; the user then switches to the OTHER one, so the reset has a real way back to make.
        string other = systemLanguage == "tr" ? "en" : "tr"; string otherButton = other == "en" ? "Choose folders" : "Klasörleri seç";
        L.Use(systemLanguage);
        using var model = new WorkspaceViewModel(new FakeService());
        var preferences = AppearancePreferences.Load(store);
        var window = new MainWindow(model, preferences) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -24000, Top = 0, ShowInTaskbar = false, ShowActivated = false };
        app.MainWindow = window; window.Show(); await Idle();
        Check(!File.Exists(store) && Canvas() == System.Windows.Media.Color.FromRgb(0xF3, 0xF5, 0xFA), "Opening the window writes nothing and shows the light theme");

        Handler("ToggleTheme").Invoke(window, [window, new RoutedEventArgs()]); await Idle();
        Check(Canvas() == System.Windows.Media.Color.FromRgb(0x10, 0x18, 0x27) && Text(store).Contains("\"Theme\":\"dark\"") && Text(store).Contains("\"Language\":null"), "Choosing the dark theme saves it, without a language");
        Handler("ToggleLanguage").Invoke(window, [window, new RoutedEventArgs()]); await Idle();
        var english = (MainWindow)app.MainWindow;
        Check(L.Language == other && Equals(english.ChooseButton.Content, otherButton) && Text(store).Contains("\"Language\":\"" + other + "\"") && Text(store).Contains("\"Theme\":\"dark\"") && Canvas() == System.Windows.Media.Color.FromRgb(0x10, 0x18, 0x27),
            "Choosing the other language saves it next to the theme, and the new window keeps the dark theme");
        Check(!Text(store).Contains('\\') && !Text(store).Contains("example") && Text(store).Length < 200, "The file holds no path or scan data");

        // A switch the program makes itself (remember: false) is not a user choice.
        var back = english.SwitchLanguage(systemLanguage, remember: false); await Idle();
        Check(back != null && Text(store).Contains("\"Language\":\"" + other + "\""), "A switch without a user choice does not change the saved language");
        back!.SwitchLanguage(other); await Idle(); english = (MainWindow)app.MainWindow;

        // Restart: language first, then the window; nothing is written while starting.
        string beforeRestart = Text(store); english.Close();
        L.Use(systemLanguage);
        var restored = AppearancePreferences.Load(store); L.Use(restored.Language ?? L.Detect());
        using var model2 = new WorkspaceViewModel(new FakeService());
        var second = new MainWindow(model2, restored) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -24000, Top = 0, ShowInTaskbar = false, ShowActivated = false };
        app.MainWindow = second; second.Show(); await Idle();
        Check(L.Language == other && Equals(second.ChooseButton.Content, otherButton) && Canvas() == System.Windows.Media.Color.FromRgb(0x10, 0x18, 0x27) && Text(store) == beforeRestart,
            "A restart opens in the saved language and theme and writes nothing");

        // "Varsayılanlara dön": defaults for language (Windows) and theme, and the file is gone.
        Handler("ResetSettings").Invoke(second, [second, new RoutedEventArgs()]);
        await WaitUntil(() => !File.Exists(store) && Canvas() == System.Windows.Media.Color.FromRgb(0xF3, 0xF5, 0xFA) && L.Language == systemLanguage); await Idle();
        Check(!File.Exists(store) && L.Language == systemLanguage && L.Detect() == systemLanguage && Canvas() == System.Windows.Media.Color.FromRgb(0xF3, 0xF5, 0xFA) && restored.Language == null && !restored.Dark,
            "Resetting the settings returns the language to the Windows language (not just to the current one) and the theme to light and removes the preference file");

        // The real per-user file was never touched by this test.
        Check(File.Exists(real) == realExisted && (!realExisted || File.GetLastWriteTimeUtc(real) == realStamp), "The real %LocalAppData% preference file was not touched");
        ((MainWindow)app.MainWindow).Close(); L.Use("tr");
        Application.Current.Resources["Canvas"] = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xF3, 0xF5, 0xFA));
    }
    // A fixed installed-application record that overlaps the review fixture; the real registry is never read.
    sealed class FakeInventory : IInventoryProvider
    {
        public Task<InventorySnapshot> ReadAsync(CancellationToken token) => Task.FromResult(new InventorySnapshot(DateTimeOffset.Now, DateTimeOffset.Now,
            [new InventoryApplication("Example", "Publisher", "1.0", @"C:\Windows.old", "HKLM 64")], [new InventorySourceStatus("fixture", InventoryReadState.Partial, 1, 1, 1)]));
    }

    sealed class ReviewService : IScanService
    {
        public string[] NormalizeRoots(IEnumerable<string> paths) => paths.ToArray();
        public Task<ScanOutcome> ScanAsync(ScanRequest request, IProgress<ScanProgress>? progress, CancellationToken token)
        {
            const string home = @"C:\Evidence-Test\User"; const string path = @"C:\Windows.old";
            var root = new FolderEntry(path, null) { LogicalBytes = 8196, AllocatedBytes = 8192, FileCount = 5 };
            var scan = new ScanResult(root) { RetainedFileLimit = 1, Folders = 1, Elapsed = TimeSpan.FromSeconds(1) };
            scan.Files.Add(new(Path.Combine(path, "big.bin"), 8192, 8192, DateTime.MinValue, false, ""));
            scan.FileCandidates = new[] { "small-mail.pst", "virtual.vhdx", "model.gguf", "diagnostic.dmp" }.Select(name => (root, new FileObservation(name, 1, 4096, DateTime.MinValue, 1, 0, false, 0, 0, false, "")));
            scan.ObservedEvidence = ObservedFileEvidence.Capture([scan]); scan.FileCandidates = null;
            scan.Issues.Add(new(Path.Combine(path, "link"), L.T("Klasör bağlantısı / bulut yer tutucusu; izlenmedi."))); scan.IssueCount = 1;
            return Task.FromResult(new ScanOutcome(scan, new ReviewRules(home, Path.Combine(home, "local"), Path.Combine(home, "data"), @"C:\Windows").Analyze(scan)));
        }
    }
    sealed class FakeService : IScanService
    {
        internal TaskCompletionSource<ScanOutcome>? Gate { get; init; }
        internal static ScanOutcome Example()
        {
            var root = new FolderEntry(@"C:\example", null) { LogicalBytes = 1024, AllocatedBytes = 8192, FileCount = 2 };
            root.Children.Add(new(@"C:\example\largest", root) { LogicalBytes = 1024, AllocatedBytes = 4096, FileCount = 1 });
            root.Children.Add(new(@"C:\example\zero", root));
            return new(new(root) { Folders = 3, Elapsed = TimeSpan.FromSeconds(1) }, []);
        }
        public string[] NormalizeRoots(IEnumerable<string> paths) => paths.ToArray();
        public Task<ScanOutcome> ScanAsync(ScanRequest request, IProgress<ScanProgress>? progress, CancellationToken token) => Gate?.Task ?? Task.FromResult(Example());
    }
}
