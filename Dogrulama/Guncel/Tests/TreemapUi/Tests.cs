using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using YerelDisk;
using YerelDisk.Presentation;
using YerelDisk.Wpf;

// Gemini 1.32.0: UI verification for TreemapView across themes, window sizes, mouse/keyboard interaction and TR/EN switching.
internal static class TreemapUiTests
{
    static readonly List<string> log = [];
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); log.Add("PASS " + label); }
    static async Task Idle() => await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);

    [STAThread]
    static int Main(string[] args)
    {
        string output = Path.GetFullPath(args[0]); Directory.CreateDirectory(output);
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/YerelDisk;component/Theme.xaml") });
        var errors = new StringWriter();
        PresentationTraceSources.DataBindingSource.Listeners.Add(new TextWriterTraceListener(errors));
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        app.Startup += async (_, _) =>
        {
            try
            {
                await Run(app, errors);
                log.Add($"ALL CHECKS PASSED ({log.Count})");
                File.WriteAllLines(Path.Combine(output, "results.txt"), log); Console.WriteLine(log[^1]); app.Shutdown(0);
            }
            catch (Exception ex) { log.Add("FAIL " + ex); File.WriteAllLines(Path.Combine(output, "results.txt"), log); Console.WriteLine(ex); app.Shutdown(1); }
            finally { L.Use("tr"); }
        };
        return app.Run();
    }

    static async Task Run(Application app, StringWriter errors)
    {
        var fake = new FakeService();
        using var model = new WorkspaceViewModel(fake);
        var window = new MainWindow(model) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -24000, Top = 0, ShowInTaskbar = false, ShowActivated = false };
        app.MainWindow = window;
        window.Show();
        model.Roots.Add(fake.Root.Path);
        await model.ScanAsync();
        await Idle();

        // Switch via real TreemapModeButton click
        window.TreemapModeButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        await Idle(); window.UpdateLayout();
        Check(model.IsTreemap && window.TreemapChart.IsVisible && !window.ResultsGrid.IsVisible && !window.DistributionChart.IsVisible,
            "Clicking TreemapModeButton opens TreemapChart and hides table and bar view");

        // Themes and sizes
        foreach (bool dark in new[] { false, true })
        {
            foreach (var (w, h) in new[] { (940d, 680d), (1480d, 940d) })
            {
                window.SetTheme(dark); window.Width = w; window.Height = h;
                await Idle(); window.UpdateLayout();
                var tiles = window.TreemapChart.MapCanvas.Children.OfType<Border>().ToList();
                Check(tiles.Count >= 3 && window.TreemapChart.CurrentTiles.Count >= 3
                    && window.TreemapChart.MapCanvas.ActualHeight >= 180
                    && tiles.All(b => b.ActualWidth >= 1 && b.ActualHeight >= 1 && b.ToolTip is string tip && tip.Length > 0),
                    $"Treemap renders non-empty tiles with tooltips and usable height ({(dark ? "dark" : "light")} {w}x{h}, tiles={tiles.Count}, h={window.TreemapChart.MapCanvas.ActualHeight:F0})");
            }
        }
        window.SetTheme(false); window.Width = 1480; window.Height = 940; await Idle(); window.UpdateLayout();

        // Single click selects folder tile and thickens border
        var appsTile = window.TreemapChart.MapCanvas.Children.OfType<Border>()
            .Single(b => b.Tag is TreemapTile { Segment.Folder: var f } && ReferenceEquals(f, fake.Apps));
        appsTile.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
        await Idle();
        Check(ReferenceEquals(model.SelectedRow, fake.Apps) && appsTile.BorderThickness.Left == 2,
            "Clicking a folder tile selects it in the model and highlights its border");

        // Non-navigable (Previous) tile selects but cannot be entered via Enter
        var prevTile = window.TreemapChart.MapCanvas.Children.OfType<Border>()
            .Single(b => b.Tag is TreemapTile { Segment.Folder: var f } && ReferenceEquals(f, fake.Previous));
        prevTile.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(prevTile)!, Environment.TickCount, Key.Enter) { RoutedEvent = UIElement.PreviewKeyDownEvent });
        await Idle();
        Check(model.FolderPath == fake.Root.Path, "Enter on a Previous-measurement tile does not navigate into it");

        // Enter on navigable tile enters subfolder and renders child tiles
        appsTile.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(appsTile)!, Environment.TickCount, Key.Enter) { RoutedEvent = UIElement.PreviewKeyDownEvent });
        for (int i = 0; i < 40 && (model.FolderPath != fake.Apps.Path || model.IsRefreshing || window.TreemapChart.CurrentTiles.Count == 0); i++) { await Task.Delay(25); await Idle(); }
        window.UpdateLayout();
        Check(model.IsTreemap && model.FolderPath == fake.Apps.Path
            && window.TreemapChart.CurrentTiles.Any(t => ReferenceEquals(t.Segment.Folder, fake.Nested)),
            "Enter on a navigable folder tile drills into the subfolder while staying in Treemap mode");

        // GoUp returns to root
        await model.GoUpAsync(); await Idle(); window.UpdateLayout();
        Check(model.IsTreemap && model.FolderPath == fake.Root.Path && window.TreemapChart.CurrentTiles.Count >= 3,
            "Going up restores the parent folder treemap");

        // Unchanged model update reuses existing Border elements without tearing down focus
        var firstBorderBefore = window.TreemapChart.MapCanvas.Children.OfType<Border>().First();
        window.TreemapChart.UpdateModel(model.Treemap, model.SelectedRow);
        Check(ReferenceEquals(firstBorderBefore, window.TreemapChart.MapCanvas.Children.OfType<Border>().First()),
            "No-op UpdateModel preserves existing tile Border controls without tearing down focus");

        await ScreenReader(model, window, fake);
        DrawnAreas(window, model);

        // TR -> EN -> TR language switch while in Treemap mode (NO manual RefreshAsync needed!)
        Check(model.LogicalSize.Contains(','), "Turkish metric size uses comma decimal separator before switch");
        var english = window.SwitchLanguage("en")!;
        await Idle(); english.UpdateLayout();
        var enTexts = CollectTexts(english.TreemapChart).ToList();
        Check(L.Language == "en" && english.TreemapModeButton.Content is "Treemap"
            && english.TreemapChart.IsVisible && english.TreemapChart.CurrentTiles.Count >= 3
            && enTexts.All(t => t.IndexOfAny("çğıöşüÇĞİÖŞÜ".ToCharArray()) < 0),
            "English mode translates Treemap button, header, caption, notice and tile tooltips immediately on switch");
        Check(model.LogicalSize.Contains('.') && model.Summary != null && model.Summary.Heading.StartsWith("Scan summary", StringComparison.Ordinal),
            "Language switch immediately rebuilds live Summary and metric number formatting in English");

        Check(Tiles(english).Select(tile => tile.GetName()).Contains("Old · 1.95 KiB · latest measurement · 20.0%"), "A screen reader hears the tiles in English after the switch");

        var back = english.SwitchLanguage("tr")!;
        await Idle(); back.UpdateLayout();
        Check(L.Language == "tr" && back.TreemapModeButton.Content is "Kutu haritası" && back.TreemapChart.IsVisible,
            "Switching back to Turkish restores Kutu haritası label and active treemap view");

        // Back to Table
        back.TableModeButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        await Idle();
        Check(model.ShowTable && back.ResultsGrid.IsVisible && !back.TreemapChart.IsVisible,
            "Clicking TableModeButton returns to the folder table");

        PresentationTraceSources.DataBindingSource.Flush();
        Check(errors.ToString().Length == 0, "No WPF binding errors across Treemap themes, sizes, navigation and language switches");
        back.Close();
    }

    // What is really drawn, also for folders with an unknown size: it stays within the gap between the tiles.
    static void DrawnAreas(MainWindow window, WorkspaceViewModel model)
    {
        var chart = window.TreemapChart; var random = new Random(20261225); int drawn = 0, unseen = 0; double narrower = 0, wider = 0, worst = 0;
        for (int tree = 0; tree < 60; tree++)
        {
            var folder = new FolderEntry(@"C:\random", null);
            for (int i = random.Next(1, 60); i > 0; i--) { long bytes = (long)Math.Pow(10, random.NextDouble() * 9); folder.LogicalBytes += bytes; folder.Children.Add(new(folder.Path + @"\folder-" + i, folder) { LogicalBytes = bytes, Measurement = random.Next(4) == 0 ? MeasurementState.Unknown : MeasurementState.Measured }); }
            var map = TreemapModel.Create(new(folder), folder, folder.Children.ToArray<object>(), false, CancellationToken.None); chart.UpdateModel(map, null); chart.UpdateLayout();
            double width = chart.MapCanvas.ActualWidth, height = chart.MapCanvas.ActualHeight; var borders = chart.MapCanvas.Children.OfType<Border>().ToDictionary(border => (TreemapTile)border.Tag);
            foreach (var tile in chart.CurrentTiles)
            {
                double share = tile.Segment.Share!.Value; worst = Math.Max(worst, Math.Abs(tile.Rect.Area / (width * height) - share)); if (ReferenceEquals(tile.Segment, map.Unseen)) unseen++;
                if (!borders.TryGetValue(tile, out var border)) { if (tile.Rect.Width >= .5 && tile.Rect.Height >= .5) throw new Exception($"Not drawn: {tile}"); continue; }
                drawn++; foreach (double less in new[] { tile.Rect.Width - border.Width, tile.Rect.Height - border.Height }) { narrower = Math.Max(narrower, less); wider = Math.Max(wider, -less); }
            }
        }
        Check(drawn > 500 && unseen > 30 && worst < 1e-6 && narrower <= 3 + 1e-6 && wider <= .5 + 1e-6, $"In 60 random folders the tiles cover their percentages; each is drawn at most 3 units smaller for the gap ({narrower:F1}) and at most half a unit larger to stay visible ({wider:F2})");
        chart.UpdateModel(model.Treemap, model.SelectedRow); chart.UpdateLayout();
    }

    // The tiles as Windows finds them from the window. A name on an element that Windows does not see helps nobody.
    static List<AutomationPeer> Tiles(Window window)
    {
        var found = new List<AutomationPeer>(); window.UpdateLayout(); Walk(UIElementAutomationPeer.CreatePeerForElement(window)); return found;
        void Walk(AutomationPeer peer)
        {
            if (peer is UIElementAutomationPeer { Owner: FrameworkElement { Tag: TreemapTile } }) found.Add(peer);
            peer.ResetChildrenCache(); foreach (var child in peer.GetChildren() ?? []) Walk(child);
        }
    }
    static async Task ScreenReader(WorkspaceViewModel model, MainWindow window, FakeService fake)
    {
        model.SelectedRow = null; await Idle(); var tiles = Tiles(window); log.AddRange(tiles.Select(tile => $"{tile.GetAutomationControlType()}: {tile.GetName()}"));
        Check(tiles.Take(3).Select(tile => tile.GetName()).SequenceEqual(["Apps · 5,86 KiB · %60,0", "Old · 1,95 KiB · son ölçüm · %20,0", "Media · 1,46 KiB · %15,0"]), "A screen reader reaches the folder tiles and hears name, size with the doubt about it, and share");
        Check(tiles.Count == 4 && tiles[3].GetName().StartsWith("Bu klasördeki dosyalar") && tiles[3].GetPattern(PatternInterface.SelectionItem) == null, "The tile for the files of the folder is told as well, but not as something to select");
        Check(tiles.All(tile => tile.GetChildren() is null or []), "The texts inside a tile are not told a second time");
        AutomationPeer Map() => tiles[0].GetParent(); ISelectionItemProvider Item(int index) => (ISelectionItemProvider)tiles[index].GetPattern(PatternInterface.SelectionItem); bool[] Selected() => [.. Enumerable.Range(0, 3).Select(index => Item(index).IsSelected)];
        Check(Map().GetAutomationControlType() == AutomationControlType.List && Map().GetName() == "Klasörlerin kutu haritası" && Map().GetPattern(PatternInterface.Selection) is ISelectionProvider { CanSelectMultiple: false } map && map.GetSelection().Length == 0, "The map is a list with a name and no selection yet");
        Border Element(int index) => (Border)((UIElementAutomationPeer)tiles[index]).Owner;
        async Task Press(int index, Key key) { Element(index).RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!, Environment.TickCount, key) { RoutedEvent = UIElement.PreviewKeyDownEvent }); await Idle(); }
        Keyboard.Focus(Element(1)); await Idle(); Check(!Selected().Any(selected => selected) && tiles[1].IsKeyboardFocusable() && !tiles[3].IsKeyboardFocusable(), "Focusing a tile does not select it");
        await Press(2, Key.Space); Check(Selected().SequenceEqual([false, false, true]) && ((ISelectionProvider)Map().GetPattern(PatternInterface.Selection)).GetSelection().Length == 1, "Space selects a tile, and that is told");
        window.SetTheme(true); await Idle(); tiles = Tiles(window); Check(Selected().SequenceEqual([false, false, true]), "Tiles that are drawn again keep it"); window.SetTheme(false); await Idle(); tiles = Tiles(window);
        Item(1).Select(); await Idle(); Check(ReferenceEquals(model.SelectedRow, fake.Previous) && Selected().SequenceEqual([false, true, false]) && Element(1).BorderThickness.Left == 2, "Selecting from the screen reader does the same as Space");
        Check(tiles[1].GetPattern(PatternInterface.Invoke) == null, "A folder that cannot be opened does not offer it");
        ((IInvokeProvider)tiles[0].GetPattern(PatternInterface.Invoke)).Invoke();
        for (int i = 0; i < 40 && (model.FolderPath != fake.Apps.Path || model.IsRefreshing); i++) { await Task.Delay(25); await Idle(); }
        Check(model.FolderPath == fake.Apps.Path && model.IsTreemap && Tiles(window)[0].GetName().StartsWith("Nested · "), "Opening from the screen reader does the same as Enter");
        await model.GoUpAsync(); await Idle();
    }

    static IEnumerable<string> CollectTexts(DependencyObject root)
    {
        var stack = new Stack<DependencyObject>(); stack.Push(root);
        while (stack.Count > 0)
        {
            var cur = stack.Pop();
            if (cur is TextBlock tb && tb.Text.Length > 0) yield return tb.Text;
            if (cur is FrameworkElement { ToolTip: string tip }) yield return tip;
            if (AutomationProperties.GetName(cur) is { Length: > 0 } name) yield return name;
            if (cur is Visual)
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(cur); i++) stack.Push(VisualTreeHelper.GetChild(cur, i));
        }
    }

    sealed class FakeService : IScanService
    {
        internal FolderEntry Root { get; } = new(@"C:\Treemap-Ui", null) { LogicalBytes = 10_000, AllocatedBytes = 10_000, FileCount = 12 };
        internal FolderEntry Apps { get; }
        internal FolderEntry Nested { get; }
        internal FolderEntry Previous { get; }
        readonly ScanOutcome outcome;
        public FakeService()
        {
            Apps = new(@"C:\Treemap-Ui\Apps", Root) { LogicalBytes = 6000, AllocatedBytes = 6000, FileCount = 5 };
            Nested = new(@"C:\Treemap-Ui\Apps\Nested", Apps) { LogicalBytes = 4500, AllocatedBytes = 4500, FileCount = 3 };
            Apps.Children.Add(Nested);
            Previous = new(@"C:\Treemap-Ui\Old", Root) { LogicalBytes = 2000, AllocatedBytes = 2000, FileCount = 2, Measurement = MeasurementState.Previous };
            var media = new FolderEntry(@"C:\Treemap-Ui\Media", Root) { LogicalBytes = 1500, AllocatedBytes = 1500, FileCount = 3 };
            Root.Children.AddRange([Apps, Previous, media]);
            outcome = new(new ScanResult(Root) { Folders = 5, Elapsed = TimeSpan.FromSeconds(1) }, []);
        }
        public string[] NormalizeRoots(IEnumerable<string> paths) => paths.ToArray();
        public Task<ScanOutcome> ScanAsync(ScanRequest request, IProgress<ScanProgress>? progress, CancellationToken token) => Task.FromResult(outcome);
    }
}
