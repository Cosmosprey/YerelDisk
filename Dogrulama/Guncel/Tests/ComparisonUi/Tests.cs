using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using YerelDisk;
using YerelDisk.Presentation;
using YerelDisk.Wpf;

internal static class Tests
{
    static readonly List<string> log = [];
    const string Root = @"C:\comparison";
    const string Child = Root + @"\changes";
    const string Grandchild = Child + @"\nested";
    static void Check(bool passed, string name)
    {
        if (!passed) throw new InvalidOperationException(name);
        log.Add("PASS " + name);
    }

    [STAThread] static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
        string output = Path.GetFullPath(args[0]);
        Directory.CreateDirectory(output);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/YerelDisk;component/Theme.xaml") });
        using var errors = new StringWriter();
        PresentationTraceSources.DataBindingSource.Listeners.Add(new TextWriterTraceListener(errors));
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        app.Startup += async (_, _) =>
        {
            var fake = new FakeService();
            using var model = new WorkspaceViewModel(fake);
            var main = new MainWindow(model) { Left = -24000, Top = 0, ShowInTaskbar = false, ShowActivated = false };
            app.MainWindow = main;
            main.Show();
            try
            {
                Check(!main.ComparisonButton.IsEnabled, "Comparison requires a scan");
                model.Roots.Add(Root);
                await model.ScanAsync();
                Check(main.ComparisonButton.IsEnabled && model.MeasurementCompletedAt != default, "Completed scan enables entry and records a timestamp");
                string filename = Path.Combine(output, "reference.yereldisk.json");
                FolderMeasurements.Capture(Example(100), model.MeasurementCompletedAt.AddDays(-1)).Write(filename);
                var library = new ReferenceLibrary(Path.Combine(output, "referanslar.json"));
                var dialog = new ComparisonWindow(fake.Outcome.Scan, model.MeasurementCompletedAt, library)
                {
                    Owner = main, WindowStartupLocation = WindowStartupLocation.Manual,
                    Left = -24000, Top = 0, ShowInTaskbar = false, ShowActivated = false
                };
                dialog.Show();
                Check(dialog.Changes.Visibility == Visibility.Collapsed && dialog.Feedback.Text.Contains("İlk kullanımda"), "Empty view explains first use");
                string compact = Path.Combine(output, "saved.yereldisk");
                await dialog.SaveReferenceAsync(compact);
                Check(dialog.Feedback.Text.Contains("Referans kaydedildi") && File.ReadAllBytes(compact).AsSpan(0, 8).SequenceEqual("YDKREF01"u8),
                    "Save action creates the compact reference");
                Check(library.Recent is [{ Path: var savedPath, FileBytes: var savedBytes }] && savedPath == compact
                    && savedBytes == new FileInfo(compact).Length, "Save action records the exact size of the saved file");
                await dialog.OpenReferenceAsync(compact);
                Check(dialog.Changes.Items.Count == 0 && dialog.Feedback.Text.Contains("boyut farkı bulunmadı"),
                    "Saved compact reference opens through the same comparison action");
                await dialog.OpenReferenceAsync(filename);
                Check(dialog.Changes.Items.Count == 3 && dialog.Dates.Text.Contains("Referans"), "Reference opens and displays ranked changes and dates");
                Check(library.Recent.Count == 2 && library.Recent[0].Path == filename
                    && library.Recent[0].FileBytes == new FileInfo(filename).Length, "Successful comparison promotes the reference without duplicating entries");
                var recent = new ReferenceLibraryWindow(library)
                {
                    Owner = dialog, WindowStartupLocation = WindowStartupLocation.Manual,
                    Left = -24000, Top = 0, ShowActivated = false
                };
                Check(recent.References.Items.Count == 2 && recent.CompareButton.IsEnabled, "Recent reference list starts with an actionable selection");
                recent.UpdateFolder(output);
                Check(recent.FolderLabel.Text.Contains(output) && library.PickerDirectory() == output, "Folder selection is shown and used for dialogs");
                recent.References.SelectedIndex = 1;
                recent.RemoveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(recent.References.Items.Count == 1 && File.Exists(compact), "Remove action only takes the reference off the list");
                _ = recent.Dispatcher.InvokeAsync(() => recent.CompareButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
                Check(recent.ShowDialog() == true && recent.SelectedPath == filename, "Compare action returns the selected path");
                foreach (bool dark in new[] { false, true })
                {
                    main.SetTheme(dark);
                    dialog.Width = dark ? 670 : 1050;
                    dialog.Height = dark ? 500 : 680;
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    dialog.UpdateLayout();
                    double twoRows = dialog.Changes.ColumnHeaderHeight + 2 * dialog.Changes.RowHeight;
                    Check(dialog.Changes.ActualHeight >= twoRows && dialog.Navigation.ActualWidth > 0,
                        $"Usable grid in {(dark ? "compact dark" : "wide light")} ({dialog.Changes.ActualHeight:N0} px)");
                    // Claude 1.21.1: implicit Window styles skip derived windows; the dialog sets its own theme brushes.
                    var themed = new ReferenceLibraryWindow(library)
                    {
                        Owner = dialog, WindowStartupLocation = WindowStartupLocation.Manual, Left = -24000, Top = 0, ShowActivated = false
                    };
                    themed.Show();
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    static System.Windows.Media.Color Of(object brush) => ((System.Windows.Media.SolidColorBrush)brush).Color;
                    Check(Of(themed.Background) == Of(Application.Current.Resources["Canvas"])
                        && Of(themed.FolderLabel.Foreground) == Of(Application.Current.Resources["Ink"])
                        && Of(themed.LibraryFeedback.Foreground) == Of(Application.Current.Resources["Ink"]) && themed.FontSize == 13,
                        $"Recent references window follows the {(dark ? "dark" : "light")} theme");
                    themed.Close();
                }
                dialog.RootsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await WaitFor(() => dialog.Location.Text == "Seçili kökler");
                Check(dialog.Changes.Items is [{ }] && dialog.Changes.Items[0] is FolderChange { Path: Root }, "Root navigation shows selected scope");
                dialog.Changes.SelectedIndex = 0;
                Check(dialog.EnterButton.IsEnabled, "Selection enables drilling down");
                dialog.EnterButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await WaitFor(() => dialog.Location.Text == Root);
                Check(dialog.Changes.Items[0] is FolderChange { Path: Child, Difference: 800 }, "Drill-down exposes the matching child delta");
                dialog.UpButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await WaitFor(() => dialog.Location.Text == "Seçili kökler");
                Check(!dialog.UpButton.IsEnabled, "Up returns to selected roots");
                string legacy = Path.Combine(output, "legacy.yereldisk.json");
                (FolderMeasurements.Capture(Example(100), model.MeasurementCompletedAt.AddDays(-1))
                    with { Format = 1, RootVolumes = null }).Write(legacy);
                await dialog.OpenReferenceAsync(legacy);
                Check(dialog.Changes.Items.Count == 3 && dialog.Dates.Text.Contains("Disk kimliği doğrulanamadı"),
                    "Legacy reference opens with an explicit volume warning");
                string differentVolume = Path.Combine(output, "different-volume.yereldisk.json");
                (FolderMeasurements.Capture(Example(100), model.MeasurementCompletedAt.AddDays(-1))
                    with { RootVolumes = [new(Root, Guid.NewGuid())] }).Write(differentVolume);
                await dialog.OpenReferenceAsync(differentVolume);
                Check(dialog.Changes.Items.Count == 3 && dialog.Feedback.Text.Contains("Sürücü birimi değişmiş")
                    && dialog.Dates.Text.Contains("Disk kimliği doğrulanamadı"), "Volume mismatch is rejected and the previous warning stays visible");
                string corrupt = Path.Combine(output, "corrupt.yereldisk.json");
                File.WriteAllText(corrupt, "{");
                await dialog.OpenReferenceAsync(corrupt);
                Check(dialog.Feedback.Text.Contains("okunamadı") && dialog.Changes.Items.Count == 3, "Malformed reference leaves previous results visible");
                Check(library.Recent.All(item => item.Path != corrupt && item.Path != differentVolume), "Failed comparisons do not enter the history");
                // Claude 1.20.1: Windows file errors, gzip damage and busy closing show Turkish guidance.
                string locked = Path.Combine(output, "locked.yereldisk");
                File.Copy(compact, locked, true);
                byte[] lockedBytes = File.ReadAllBytes(locked);
                using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.Read))
                    await dialog.SaveReferenceAsync(locked);
                Check(dialog.Feedback.Text.StartsWith("Dosyaya erişilemedi") && File.ReadAllBytes(locked).SequenceEqual(lockedBytes)
                    && dialog.Changes.Items.Count == 3, "Locked save target is kept and explained in Turkish");
                byte[] gzip = File.ReadAllBytes(compact)[40..];
                gzip[^8] ^= 0x55;
                string rehashed = Path.Combine(output, "rehashed-crc.yereldisk");
                File.WriteAllBytes(rehashed, [.. "YDKREF01"u8, .. System.Security.Cryptography.SHA256.HashData(gzip), .. gzip]);
                await dialog.OpenReferenceAsync(rehashed);
                Check(dialog.Feedback.Text.Contains("bozuk veya eksik") && dialog.Changes.Items.Count == 3,
                    "Gzip damage behind a valid checksum uses the Turkish container message");
                var pending = dialog.OpenReferenceAsync(compact);
                dialog.Close();
                Check(dialog.IsVisible && dialog.Feedback.Text.Contains("İşlem sürüyor"), "Closing while busy explains why the window stays open");
                await pending;
                dialog.Close();
                await InspectionChecks(main, model, fake, filename, output);
                await Run(main, output, EnterOpensTheFocusedRow, EnterOnALeaf, OtherButtons, UpReturnsToTheRow, ButtonsKeepTheFocus, FocusElsewhere,
                    GroupsAreAnnounced, OnlyGroups, OpeningAGroup, ReturningToAGroup, InspectingAGroup, GroupsAreSpoken, SmallWindow, LibraryWarnings);
                fake.Outcome.Scan.Cancelled = true;
                await model.ScanAsync();
                Check(!main.ComparisonButton.IsEnabled, "Cancelled scan disables entry again");
                PresentationTraceSources.DataBindingSource.Flush();
                Check(errors.ToString().Length == 0, "No WPF binding errors");
                log.Add($"ALL CHECKS PASSED ({log.Count(line => line.StartsWith("PASS "))})");
                app.Shutdown(0);
            }
            catch (Exception ex) { log.Add("FAIL " + ex); app.Shutdown(1); }
            finally { File.WriteAllLines(Path.Combine(output, "results.txt"), log); }
        };
        return app.Run();
    }

    static async Task WaitFor(Func<bool> ready)
    {
        for (int i = 0; i < 200 && !ready(); i++) await Task.Delay(10);
        if (!ready()) throw new TimeoutException("Comparison navigation did not finish.");
    }

    static async Task InspectionChecks(MainWindow main, WorkspaceViewModel model, FakeService fake, string reference, string output)
    {
        var scan = fake.Outcome.Scan;
        var leaf = scan.Root.Children[0].Children[0];
        Check(ReferenceEquals(ComparisonInspection.Resolve(scan, new(Grandchild, 100, 900, false)), leaf),
            "Inspection resolves a leaf even when there are no comparison children");
        Check(ComparisonInspection.Resolve(scan, new(Root + @"\removed", 100, 0, false)) == null,
            "Removed folders cannot be mistaken for an existing zero-byte folder");
        Check(ComparisonInspection.Resolve(scan, new(Grandchild, 100, null, false)) == null,
            "Unverified current values cannot enable inspection");
        Check(ComparisonInspection.FindMeasuredFolder(scan, Grandchild.ToUpperInvariant()) == null
            && ComparisonInspection.FindMeasuredFolder(scan, Root + @"\changes-other\nested") == null,
            "Inspection preserves exact path spelling and component boundaries");
        var zero = new FolderEntry(Root + @"\empty", scan.Root);
        scan.Root.Children.Add(zero);
        Check(ReferenceEquals(ComparisonInspection.Resolve(scan, new(zero.Path, 10, 0, false)), zero),
            "Existing measured zero-byte folders remain actionable");
        scan.Root.Children.Remove(zero);
        scan.UnverifiedPaths.Add(Child);
        Check(ComparisonInspection.FindMeasuredFolder(scan, Grandchild) == null, "Unverified ancestor blocks inspection");
        scan.UnverifiedPaths.Clear();
        scan.ExcludedPaths = [Child];
        Check(ComparisonInspection.FindMeasuredFolder(scan, Grandchild) == null, "Excluded paths cannot be inspected");
        scan.ExcludedPaths = [];
        leaf.Measurement = MeasurementState.Previous;
        Check(ComparisonInspection.FindMeasuredFolder(scan, Grandchild) == null, "Previous measurements cannot be inspected");
        leaf.Measurement = MeasurementState.Measured;
        scan.Root.Children[0].Measurement = MeasurementState.Unknown;
        Check(ComparisonInspection.FindMeasuredFolder(scan, Grandchild) == null, "Unknown ancestor blocks a nominally measured descendant");
        scan.Root.Children[0].Measurement = MeasurementState.Partial;
        Check(ReferenceEquals(ComparisonInspection.FindMeasuredFolder(scan, Grandchild), leaf), "Measured descendants of a partial parent remain reachable");
        scan.Root.Children[0].Measurement = MeasurementState.Measured;
        var second = new FolderEntry(@"D:\second", null);
        var combined = new ScanResult(new("Seçilen klasörler (2)", null));
        combined.Root.Children.AddRange([scan.Root, second]); combined.RootPaths.Clear(); combined.RootPaths.AddRange([Root, second.Path]);
        Check(ReferenceEquals(ComparisonInspection.FindMeasuredFolder(combined, second.Path), second), "Multiple selected roots resolve without treating the synthetic root as a disk path");

        var dialog = new ComparisonWindow(scan, model.MeasurementCompletedAt, new ReferenceLibrary(Path.Combine(output, "inspection-library.json")))
        { Owner = main, WindowStartupLocation = WindowStartupLocation.Manual, Left = -24000, Top = 0, ShowInTaskbar = false, ShowActivated = false };
        dialog.Show();
        await dialog.OpenReferenceAsync(reference);
        Check(!dialog.InspectButton.IsEnabled && dialog.InspectionHint.Text.Contains("bir fark satırı"), "Inspection starts disabled with a visible selection hint");
        var rows = new FolderChange[] { new(Root + @"\removed", 100, 0, false), new(Child, 100, null, true), new(Grandchild, 100, 900, false) };
        dialog.Changes.ItemsSource = rows;
        dialog.Changes.SelectedItem = rows[0];
        Check(!dialog.InspectButton.IsEnabled && dialog.InspectionHint.Text.Contains("son ölçümde yok"), "Removed row explains why inspection is unavailable");
        dialog.Changes.SelectedItem = rows[1];
        Check(!dialog.InspectButton.IsEnabled && dialog.InspectionHint.Text.Contains("doğrulanamadı"), "Unverified row explains why inspection is unavailable");
        dialog.Changes.SelectedItem = rows[2];
        Check(dialog.InspectButton.IsEnabled && !dialog.EnterButton.IsEnabled, "Leaf inspection is independent from comparison drill-down");
        foreach (bool dark in new[] { false, true })
        {
            main.SetTheme(dark); dialog.Width = dark ? 670 : 1050; dialog.Height = dark ? 500 : 680;
            dialog.Changes.ScrollIntoView(dialog.Changes.SelectedItem);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); dialog.UpdateLayout();
            var content = (FrameworkElement)dialog.Content;
            Rect bounds = dialog.InspectButton.TransformToAncestor(content).TransformBounds(new Rect(dialog.InspectButton.RenderSize));
            Check(dialog.Changes.ActualHeight >= dialog.Changes.ColumnHeaderHeight + 2 * dialog.Changes.RowHeight
                && bounds.Left >= 0 && bounds.Right <= content.ActualWidth && bounds.Bottom <= content.ActualHeight,
                $"Inspection button and two result rows fit in {(dark ? "compact dark" : "wide light")}");
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)content.ActualWidth, (int)content.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            var drawing = new System.Windows.Media.DrawingVisual();
            using (var context = drawing.RenderOpen())
            {
                context.DrawRectangle(dialog.Background, null, new Rect(content.RenderSize));
                context.DrawRectangle(new System.Windows.Media.VisualBrush(content), null, new Rect(content.RenderSize));
            }
            bitmap.Render(drawing);
            var png = new System.Windows.Media.Imaging.PngBitmapEncoder(); png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            using var image = File.Create(Path.Combine(output, dark ? "inspection-compact-dark.png" : "inspection-wide-light.png")); png.Save(image);
        }
        dialog.InspectButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(!dialog.IsVisible && dialog.InspectionPath == Grandchild, "Inspection button closes comparison and returns the exact selected path");
        await main.NavigateAsync(WorkspaceView.Files);
        model.Search = "filter-that-must-not-hide-the-target";
        var oldQuery = model.RefreshAsync(true);
        await main.InspectComparisonFolderAsync(scan, dialog.InspectionPath!);
        await oldQuery;
        Check(model.View == WorkspaceView.Folders && model.FolderPath == Grandchild && main.FoldersNav.IsChecked == true,
            "Inspection switches the real main view and navigation to the selected folder");
        Check(model.Search.Length == 0 && model.SortKey == "Size" && model.SortDescending && model.ShowTable && !model.IsRefreshing,
            "Inspection clears old filters, uses size order and supersedes a pending query");
        Check(!await model.InspectComparisonFolderAsync(new ScanResult(scan.Root), Root) && model.FolderPath == Grandchild,
            "A different scan object cannot navigate the current workspace");
        Check(!await model.InspectComparisonFolderAsync(scan, Root + @"\removed") && model.FolderPath == Grandchild,
            "Unavailable targets leave the current main folder unchanged");
        await main.InspectComparisonFolderAsync(scan, Root);
        Check(model.FolderPath == Root && model.Rows.Any(row => ReferenceEquals(row, scan.Root.Children[0])), "Selected roots open their actual child list");
    }

    // Every scenario gets its own window, so that one failure does not hide the others.
    static async Task Run(Window owner, string output, params Func<View, Task>[] scenarios)
    {
        var failures = new List<string>();
        foreach (var scenario in scenarios)
        {
            using var view = new View(owner, Path.Combine(output, scenario.Method.Name));
            try { await scenario(view); }
            catch (Exception ex) { failures.Add(scenario.Method.Name + ": " + ex.Message); }
        }
        if (failures.Count > 0) throw new InvalidOperationException(string.Join(Environment.NewLine, failures));
    }

    static async Task EnterOpensTheFocusedRow(View v)
    {
        await v.Open(Tree(1), Tree(5));
        await v.Click(v.Window.RootsButton, "Seçili kökler");
        await v.FocusRow(Root, select: true);
        await v.Press(Key.Enter, Root);
        Check(v.Focused == Root + @"\k-00" && v.Selected == null, "Enter in the comparison moves the focus to the first subfolder without selecting it");
        await v.Press(Key.Enter, Root + @"\k-00");
        Check(v.Focused == Root + @"\k-00\a" && v.Selected == null, "A second Enter opens the focused first row");
        await v.Click(v.Window.UpButton, Root);
        v.Select(Root + @"\k-02");
        await v.FocusRow(Root + @"\k-07", select: false);
        Check(v.Selected == Root + @"\k-02" && v.Focused == Root + @"\k-07", "Focus and selection can be on different rows");
        await v.Press(Key.Enter, Root + @"\k-07");
        Check(v.Focused == Root + @"\k-07\a", "Enter opens the focused row, not the selected one");
    }

    // Enter on a row without subfolders must not move on to the next row: a second Enter would open that one.
    // WPF reports a double-click of every button. Only the left one opens something.
    static async Task OtherButtons(View v)
    {
        await v.Open(Tree(1), Tree(2)); string before = v.Window.Location.Text, folder = v.Rows[0]; await v.FocusRow(folder, select: true);
        async Task DoubleClick(MouseButton button) { v.Grid.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, button) { RoutedEvent = Control.MouseDoubleClickEvent, Source = v.Container(folder) }); await v.Settle(); }
        await DoubleClick(MouseButton.Right); await DoubleClick(MouseButton.Middle); Check(v.Window.Location.Text == before, "Only the left button opens a folder with a double-click");
        await DoubleClick(MouseButton.Left); await v.Settle(folder); Check(v.Window.Location.Text == folder, "The left one still does");
    }
    static async Task EnterOnALeaf(View v)
    {
        await v.Open(Tree(1), Tree(5));
        await v.Enter(Root);
        await v.FocusRow(Root + @"\k-05", select: true);
        await v.Press(Key.Enter); await v.Press(Key.Enter); await v.Settle();
        Check(v.Window.Location.Text == Root && v.Selected == Root + @"\k-05" && v.Focused == Root + @"\k-05",
            "Enter on a folder without subfolders stays on its row");
    }

    static async Task UpReturnsToTheRow(View v)
    {
        await v.Open(Tree(1), Tree(5));
        await v.Enter(Root);
        await v.FocusRow(Root + @"\k-33", select: true);
        await v.Press(Key.Enter, Root + @"\k-33");
        await v.Click(v.Window.UpButton, Root);
        Check(v.Selected == Root + @"\k-33" && v.Focused == Root + @"\k-33", "Up selects and focuses the folder that was left");
        await v.Press(Key.Down);
        Check(v.Selected == Root + @"\k-34", "Arrow keys continue from the folder that was left");
        await v.Click(v.Window.UpButton, "Seçili kökler");
        Check(v.Selected == Root && v.Focused == Root, "Up from a selected root returns to its row");
    }

    static async Task ButtonsKeepTheFocus(View v)
    {
        await v.Open(Tree(1), Tree(5));
        await v.Click(v.Window.RootsButton, "Seçili kökler");
        Check(v.Window.RootsButton.IsKeyboardFocused && v.Selected == null, "The button that lists the roots keeps the focus");
        v.Select(Root);
        await v.Click(v.Window.EnterButton, Root);
        Check(v.Focused == Root + @"\k-00" && v.Selected == null, "The button that opens a folder moves the focus into the list");
        const string largest = "Tüm seçili alanlardaki en büyük farklar";
        await v.Click(v.LargestButton, largest);
        await v.FocusRow(Root + @"\k-39", select: true);
        Check(!v.InView(Root), "The largest differences are scrolled down");
        await v.Click(v.LargestButton, largest);
        Check(v.LargestButton.IsKeyboardFocused && v.InView(Root), "Their button starts the list at the top again and keeps the focus");
    }

    static async Task FocusElsewhere(View v)
    {
        await v.Open(Tree(1), Tree(5));
        await v.Enter(Root);
        await v.FocusRow(Root + @"\k-01", select: true);
        var opening = v.Press(Key.Enter, Root + @"\k-01");
        v.CloseButton.Focus();
        await opening;
        Check(v.CloseButton.IsKeyboardFocused, "Focus that moved elsewhere while the folder opened stays there");
    }

    // The user has to notice the groups without looking at the buttons, so the first sentence names them.
    static async Task GroupsAreAnnounced(View v)
    {
        await v.Open(Disk((@"ada\Documents", 7)), Disk((@"ada\Documents", 9), (@"ada\.ollama", 50), (@"ada\Oyunlar", 10), (@"ada\Yeni", 1)));
        Check(v.Window.Feedback.Text.StartsWith("3 yeni görülen büyük klasör var (toplam 61,00 GiB, en büyüğü .ollama 50,00 GiB); önceki yoklukları doğrulanamadı. En büyük 1 doğrulanmış fark"),
            "The result starts with the number, the total and the largest of the newly seen folders");
        Check(v.Window.Location.Text == Largest && v.Rows.SequenceEqual([Root + @"\ada\Documents"]), "The list still shows only verified differences");
        Check(v.Window.NewlySeenButton is { IsVisible: true, Content: "Yeni görülenler (3)" } && !v.Window.NoLongerSeenButton.IsVisible && !v.Window.BackButton.IsVisible, "Only a group with folders has a button");
        await v.Open(Disk((@"ada\EskiYedek", 20)), Disk());
        Check(v.Window.Feedback.Text.StartsWith("1 artık görülmeyen büyük klasör var (EskiYedek, 20,00 GiB); şimdiki yokluğu doğrulanamadı.")
            && v.Window.NoLongerSeenButton is { IsVisible: true, Content: "Artık görülmeyenler (1)" } && !v.Window.NewlySeenButton.IsVisible, "A single folder that is no longer seen is named with its size");
        await v.Open(Disk((@"ada\EskiYedek", 20)), Disk((@"ada\.ollama", 50), (@"ada\Oyunlar", 10)));
        Check(v.Window.Feedback.Text.StartsWith("2 yeni görülen (toplam 60,00 GiB, en büyüğü .ollama 50,00 GiB) ve 1 artık görülmeyen (toplam 20,00 GiB, en büyüğü EskiYedek 20,00 GiB) büyük klasör var; yoklukları doğrulanamadı."),
            "One sentence names both groups");
        await v.Open(Tree(1), Tree(5));
        Check(v.Window.Feedback.Text.StartsWith("En büyük 100 doğrulanmış fark") && !v.Window.NewlySeenButton.IsVisible && !v.Window.NoLongerSeenButton.IsVisible, "Without such folders nothing changes");
    }

    static async Task OnlyGroups(View v)
    {
        await v.Open(Disk(), Disk((@"ada\.ollama", 50)));
        Check(v.Rows.Length == 0 && v.Window.Feedback.Text.StartsWith("1 yeni görülen büyük klasör var (.ollama, 50,00 GiB); önceki yokluğu doğrulanamadı. Karşılaştırılabilen öbür klasörlerde boyut farkı bulunmadı."),
            "An empty list of differences does not hide the newly seen folder");
        await v.Open(Disk((@"ada\.ollama", 50)), Disk());
        Check(v.Rows.Length == 0 && v.Window.Feedback.Text.StartsWith("1 artık görülmeyen büyük klasör var") && !v.Window.Feedback.Text.Contains("Karşılaştırılabilen klasörlerde"),
            "Nor does it hide the folder that is no longer seen");
    }

    static async Task OpeningAGroup(View v)
    {
        await v.Open(Disk((@"ada\EskiYedek", 20)), Disk([.. Enumerable.Range(0, 25).Select(i => ($@"ada\yeni-{i:00}", 30 - i))]));
        await v.Click(v.Window.NewlySeenButton, "Yeni görülen büyük klasörler");
        Check(v.Rows.Length == 20 && v.Rows[0] == Root + @"\ada\yeni-00" && v.Window.NewlySeenButton.IsKeyboardFocused, "The button lists the 20 largest folders of its group and keeps the focus");
        Check(v.Window.Feedback.Text.Contains("En az 100 MiB.") && v.Window.Feedback.Text.Contains("önceki yoklukları doğrulanamadı")
            && v.Window.Feedback.Text.EndsWith("En büyük 20 klasör listede; kalan 5 klasör toplam 40,00 GiB."), "The explanation names the smallest size, the missing proof and what is not listed");
        var row = v.Row(v.Rows[0]);
        Check(row is { BeforeText: "Görülmedi", AfterText: "30,00 GiB", DifferenceText: "Yokluğu doğrulanamadı" }, "A row shows no difference");
        await v.Click(v.Window.NoLongerSeenButton, "Artık görülmeyen büyük klasörler");
        Check(v.Rows.SequenceEqual([Root + @"\ada\EskiYedek"]) && v.Row(v.Rows[0]) is { BeforeText: "20,00 GiB", AfterText: "Görülmedi" }
            && v.Window.Feedback.Text.Contains("En az 100 MiB.") && v.Window.Feedback.Text.EndsWith("şimdiki yoklukları doğrulanamadı."), "The other group is a list of its own");
        await v.Click(v.LargestButton, Largest);
        Check(v.Window.Feedback.Text.StartsWith("25 yeni görülen (toplam ") && v.Window.NewlySeenButton.IsVisible, "The largest differences are one step away and name the groups again");
    }

    static async Task ReturningToAGroup(View v)
    {
        await v.Open(Disk(), Disk((@"ada\.ollama", 50), (@"ada\.ollama\models", 45), (@"ada\.ollama\models\blobs", 44), (@"ada\Oyunlar", 60), (@"ada\Oyunlar\A", 30)));
        const string title = "Yeni görülen büyük klasörler";
        await v.Click(v.Window.NewlySeenButton, title);
        await v.FocusRow(Root + @"\ada\.ollama", select: true);
        await v.Press(Key.Enter, Root + @"\ada\.ollama");
        Check(v.Window.BackButton is { IsVisible: true, Content: "Yeni görülenlere dön" } && !v.Window.NewlySeenButton.IsVisible, "A folder that was opened from a group offers the way back to it");
        await v.FocusRow(Root + @"\ada\.ollama\models", select: true);
        await v.Press(Key.Enter, Root + @"\ada\.ollama\models");
        await v.Click(v.Window.BackButton, title);
        Check(v.Selected == Root + @"\ada\.ollama" && v.Focused == Root + @"\ada\.ollama", "One step leads back from any depth; the opened row is selected and has the focus");
        Check(!v.Window.BackButton.IsVisible && v.Window.NewlySeenButton.IsVisible && v.Window.Feedback.Text.Contains("En az 100 MiB."), "The group looks as it did before");
        await v.Press(Key.Up); Check(v.Selected == Root + @"\ada\Oyunlar", "Arrow keys continue from the row");
        await v.Press(Key.Enter, Root + @"\ada\Oyunlar");
        await v.Click(v.Window.UpButton, Root + @"\ada");
        await v.Click(v.Window.BackButton, title);
        Check(v.Selected == Root + @"\ada\Oyunlar", "The way back also works above the opened folder");
        await v.Enter(Root);
        Check(!v.Window.BackButton.IsVisible, "A folder that was opened from the roots offers no way back to a group");
    }

    static async Task InspectingAGroup(View v)
    {
        await v.Open(Disk((@"ada\EskiYedek", 20)), Disk((@"ada\.ollama", 50)));
        await v.Click(v.Window.NoLongerSeenButton, "Artık görülmeyen büyük klasörler");
        v.Select(v.Rows[0]);
        Check(!v.Window.InspectButton.IsEnabled && v.Window.InspectionHint.Text.StartsWith("Klasör son ölçümde görülmedi"), "A folder that is no longer seen cannot be opened in the main list");
        await v.Click(v.Window.NewlySeenButton, "Yeni görülen büyük klasörler");
        v.Select(v.Rows[0]);
        Check(v.Window.InspectButton.IsEnabled, "A newly seen folder can");
        v.Window.InspectButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Check(v.Window.InspectionPath == Root + @"\ada\.ollama", "Inspecting it returns its path");
    }

    // What a screen reader gets from the controls that have the focus.
    static async Task GroupsAreSpoken(View v)
    {
        await v.Open(Disk(), Disk((@"ada\.ollama", 50), (@"ada\Oyunlar", 10)));
        Check(Spoken(v.Window.NewlySeenButton) == "Yeni görülen büyük klasörler: 2 klasör, toplam 60,00 GiB" && Spoken(v.Grid) == "Klasör boyutu farkları", "The button says what it opens");
        await v.Click(v.Window.NewlySeenButton, "Yeni görülen büyük klasörler");
        Check(Spoken(v.Grid) == "Yeni görülen büyük klasörler", "The list has the name of the group");
        await v.FocusRow(Root + @"\ada\.ollama", select: true);
        string expected = Root + @"\ada\.ollama. Önceki: Görülmedi. Son ölçüm: 50,00 GiB. Fark: Yokluğu doğrulanamadı";
        var cells = v.Cells(Root + @"\ada\.ollama");
        log.Add("Okunan hücreler: " + string.Join(" | ", cells.Select(Spoken)));
        Check(Spoken((UIElement)Keyboard.FocusedElement) == expected && Spoken(v.Container(Root + @"\ada\.ollama")) == expected, "The focused cell and its row say the path, both sizes and the missing proof");
        Check(cells.Skip(1).Select(Spoken).SequenceEqual(["Görülmedi", "50,00 GiB", "Yokluğu doğrulanamadı"]), "The other cells say their own text");
        await v.Click(v.LargestButton, Largest);
        Check(Spoken(v.Grid) == "Klasör boyutu farkları", "The list of differences has its own name again");
    }
    static string Spoken(UIElement element) => UIElementAutomationPeer.CreatePeerForElement(element).GetName();

    // The smallest window, in both languages, with long names and sizes. A screen of 1920x1080 at 175% has room for exactly this height.
    static async Task SmallWindow(View v)
    {
        (string, int)[] seen = [.. Enumerable.Range(0, 37).Select(i => ($@"ada\{i:00}-PROGRAM VERİLERİ YEDEĞİ", 990 - i))];
        (string, int)[] gone = [.. Enumerable.Range(0, 28).Select(i => ($@"ada\Microsoft.WindowsStore_{i:00}_8wekyb3d8bbwe", 890 - i))];
        // All languages and cases are tried before the scenario fails: another machine may have several texts that are too long.
        var missed = new List<string>();
        void Expect(bool ok, string label) { if (ok) Check(true, label); else { missed.Add(label); log.Add("KALDI " + label); } }
        try
        {
            foreach (string language in new[] { "tr", "en" })
            {
                L.Use(language);
                foreach (var (name, before, after) in new[] { ("seen", Disk(), Disk(seen)), ("gone", Disk(gone), Disk()), ("both", Disk(gone), Disk(seen)) })
                {
                    // A reference without a disk identity adds a warning to the line with the dates.
                    await v.Open(before with { RootVolumes = [] }, after, 670, 540);
                    var comparison = new FolderComparison(before, after);
                    string sentence = ComparisonText.Groups(comparison.NewlySeen, comparison.NoLongerSeen);
                    v.Screenshot($"{language}-{name}");
                    Expect(v.Window.Feedback.Text.StartsWith(sentence) && sentence.Length > 0 && v.Fits(sentence), $"The sentence about the groups is not cut off ({language}, {name})");
                    Expect(v.Fits(), $"Buttons, list and location fit into the smallest window ({language}, {name})");
                    foreach (var (button, title) in new[] { (v.Window.NewlySeenButton, comparison.NewlySeen), (v.Window.NoLongerSeenButton, comparison.NoLongerSeen) })
                    {
                        if (!button.IsVisible) continue;
                        await v.Click(button, ComparisonText.Title(title));
                        Expect(v.Fits(v.Window.Feedback.Text) && v.Window.Feedback.Text.Length <= 185, $"The explanation of a group is not cut off ({language}, {name}, {(title.InLatest ? "new" : "gone")})");
                        Expect(v.Fits(), $"Its list fits as well ({language}, {name}, {(title.InLatest ? "new" : "gone")})");
                        v.Screenshot($"{language}-{name}-{(title.InLatest ? "new" : "gone")}-list");
                        v.Select(v.Rows[0]);
                        await v.Click(v.Window.EnterButton, v.Rows[0]);
                        Expect(v.Fits() && v.Window.BackButton.IsVisible, $"So does the way back ({language}, {name}, {(title.InLatest ? "new" : "gone")})");
                        await v.Click(v.Window.BackButton, ComparisonText.Title(title));
                    }
                }
            }
        }
        finally { L.Use("tr"); }
        if (missed.Count > 0) throw new InvalidOperationException(string.Join(" | ", missed));
    }

    // The list of recent references could not be saved. The text about the result is long; the warning must not be the part that is cut off.
    static async Task LibraryWarnings(View v)
    {
        (string, int)[] seen = [.. Enumerable.Range(0, 37).Select(i => ($@"ada\{i:00}-PROGRAM VERİLERİ YEDEĞİ", 990 - i))]; var missed = new List<string>(); string store = Path.Combine(v.Folder, "warned-library.json"); Directory.CreateDirectory(v.Folder);
        try
        {
            foreach (string language in new[] { "tr", "en" })
            {
                L.Use(language);
                foreach (string cause in new[] { "damaged", "locked", "switched off elsewhere" })
                {
                    File.Delete(store); if (cause == "damaged") File.WriteAllText(store, "{broken"); var library = ReferenceLibrary.Load(store); library.SetRemember(true); FileStream? held = null;
                    if (cause == "switched off elsewhere") { if (library.Persist() != null) throw new Exception("Fixture"); File.Delete(store); }
                    if (cause == "locked") held = new FileStream(store, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
                    using (held) await v.Open(Disk() with { RootVolumes = [] }, Disk(seen), 670, 540, library);
                    string text = v.Window.Feedback.Text, summary = ComparisonText.Summary(new FolderComparison(Disk() with { RootVolumes = [] }, Disk(seen))); int at = text.IndexOf(summary, StringComparison.Ordinal); string warning = at > 0 ? text[..at].Trim() : ""; v.Screenshot($"{language}-library-{cause.Split(' ')[0]}");
                    string label = $"The warning about the recent references is seen in the smallest window ({language}, {cause})"; if (warning.Length > 40 && v.Fits(warning) && v.Fits()) Check(true, label); else missed.Add(label + ": " + text);
                }
            }
        }
        finally { L.Use("tr"); File.Delete(store); }
        if (missed.Count > 0) throw new InvalidOperationException(string.Join(" | ", missed));
    }

    const string Largest = "Tüm seçili alanlardaki en büyük farklar";

    // A disk that is read only in part, as every system drive is. Sizes in GiB; each folder has a small subfolder.
    static FolderMeasurements Disk(params (string Path, int Size)[] folders)
    {
        const long unit = 1L << 30;
        var all = new List<FolderMeasurement> { new(Root, unit, false), new(Root + @"\ada", unit, false), new(Root + @"\tam", 1, true) };
        foreach (var (path, size) in folders)
            all.AddRange([new($@"{Root}\{path}", size * unit, true), new($@"{Root}\{path}\alt", unit / 2, true)]);
        return new(FolderMeasurements.CurrentFormat, DateTimeOffset.UtcNow, [Root], [], all.ToArray(), [new(Root, Volume)]);
    }
    static readonly Guid Volume = new("CA2850BD-9DD1-484C-B6C3-E4BF7DC94BE0");

    // 40 folders in order of their growth. Each has the subfolders a (with one of its own) and b; k-05 has none.
    static FolderMeasurements Tree(int factor)
    {
        var folders = new List<FolderMeasurement> { new(Root, 1_000_000L * factor, true) };
        for (int i = 0; i < 40; i++)
        {
            string path = $@"{Root}\k-{i:00}";
            folders.Add(new(path, (1000 - i) * factor, true));
            if (i == 5) continue;
            folders.AddRange([new(path + @"\a", 300 * factor, true), new(path + @"\a\c", 100 * factor, true), new(path + @"\b", 200 * factor, true)]);
        }
        return new(FolderMeasurements.CurrentFormat, DateTimeOffset.UtcNow, [Root], [], folders.ToArray(), []);
    }

    // The window over two prepared measurements. Keys go through WPF's own input manager to the element that really has the focus.
    sealed class View(Window owner, string folder) : IDisposable
    {
        internal string Folder => folder;
        internal ComparisonWindow Window { get; private set; } = null!;
        internal DataGrid Grid => Window.Changes;
        internal Button CloseButton => Descendants<Button>(Window).Single(button => button.IsCancel);
        internal Button LargestButton => Descendants<Button>(Window.Navigation).First();
        internal bool InView(string path)
        {
            Window.UpdateLayout();
            if (Grid.ItemContainerGenerator.ContainerFromItem(Row(path)) is not DataGridRow { IsVisible: true } row) return false;
            double top = row.TranslatePoint(new Point(), Grid).Y;
            return top >= Grid.ColumnHeaderHeight - 1 && top + row.ActualHeight <= Grid.ActualHeight;
        }
        internal string? Selected => (Grid.SelectedItem as FolderChange)?.Path;
        internal string? Focused => Keyboard.FocusedElement is DependencyObject focus && Grid.IsKeyboardFocusWithin
            && ItemsControl.ContainerFromElement(Grid, focus) is DataGridRow { Item: FolderChange row } ? row.Path : null;

        internal string[] Rows => Grid.Items.OfType<FolderChange>().Select(row => row.Path).ToArray();
        internal DataGridRow Container(string path) => (DataGridRow)Grid.ItemContainerGenerator.ContainerFromItem(Row(path));
        internal DataGridCell[] Cells(string path) => Descendants<DataGridCell>(Container(path)).ToArray();

        // The same font is up to a few percent wider on another version of Windows. A text that just fits here is cut off there.
        const double Spare = 1.05;

        // Text that comes later cannot move the words before it, so the beginning of the message is measured alone.
        internal bool Fits(string beginning)
        {
            var feedback = Window.Feedback;
            double Height(string text, double width)
            {
                var alone = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontFamily = feedback.FontFamily, FontSize = feedback.FontSize };
                alone.Measure(new Size(width, double.PositiveInfinity)); return alone.DesiredSize.Height;
            }
            double line = Height("X", double.PositiveInfinity), room = Math.Floor(feedback.MaxHeight / line) * line, visible = Math.Min(feedback.ActualHeight, feedback.MaxHeight);
            double height = Height(beginning, feedback.ActualWidth), narrower = Height(beginning, feedback.ActualWidth / Spare);
            int percent = 0; while (percent < 40 && Height(beginning, feedback.ActualWidth / (1.01 + percent / 100.0)) <= room + 0.5) percent++;
            log.Add($"{height:N1} / {visible:N1} px, dar alanda {narrower:N1} / {room:N1} px, pay %{percent}, {beginning.Length} karakter: {beginning}");
            return height <= visible + 0.5 && narrower <= room + 0.5;
        }

        internal bool Fits()
        {
            Window.UpdateLayout();
            var content = (FrameworkElement)Window.Content;
            var buttons = Descendants<Button>(content).Where(button => button.IsVisible).Select(button => button.TransformToAncestor(content).TransformBounds(new Rect(button.RenderSize))).ToArray();
            bool inside = buttons.All(area => area.Left >= 0 && area.Right <= content.ActualWidth + 0.5 && area.Bottom <= content.ActualHeight + 0.5);
            bool apart = !buttons.SelectMany((a, i) => buttons.Skip(i + 1).Select(b => Rect.Intersect(a, b))).Any(common => !common.IsEmpty && common.Width > 0.5 && common.Height > 0.5);
            double wanted = Text(Window.Location.Text, Window.Location) * Spare;
            var cells = Rows.Length == 0 ? [] : Cells(Rows[0]).Skip(1).Select(cell => Descendants<TextBlock>(cell).Single()).Select(text => (Wanted: Text(text.Text, text) * Spare, Room: text.ActualWidth)).ToArray();
            // Buttons that no longer fit side by side move to a second line and take a row of the list.
            var lines = new[] { Window.FileActions, (Panel)VisualTreeHelper.GetParent(Window.RootsButton) }.Select(panel => (Wanted: panel.Children.Cast<FrameworkElement>().Sum(button => button.ActualWidth * Spare + button.Margin.Left + button.Margin.Right), Room: panel.ActualWidth)).ToArray();
            double rows = (Grid.ActualHeight - Grid.ColumnHeaderHeight) / Grid.RowHeight;
            static string Say((double Wanted, double Room)[] all) => string.Join(", ", all.Select(one => $"{one.Wanted:N0} / {one.Room:N0}"));
            log.Add($"{Window.ActualWidth:N0}x{Window.ActualHeight:N0}: {rows:N2} satır, konum {wanted:N0} / {Window.Location.ActualWidth:N0} px, düğme sıraları {Say(lines)}, içeride={inside} ayrı={apart}, hücreler {Say(cells)}");
            // Two rows, and room for one more line of text above them.
            return inside && apart && rows >= 2.5 && cells.Concat(lines).All(one => one.Wanted <= one.Room + 0.5) && (Window.Location.Text.StartsWith(Root) || wanted <= Window.Location.ActualWidth + 0.5);

            static double Text(string value, TextBlock like)
            {
                var alone = new TextBlock { Text = value, FontFamily = like.FontFamily, FontSize = like.FontSize, FontWeight = like.FontWeight };
                alone.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                return alone.DesiredSize.Width;
            }
        }

        internal void Screenshot(string name)
        {
            var content = (FrameworkElement)Window.Content;
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Window.ActualWidth, (int)content.ActualHeight + 32, 96, 96, PixelFormats.Pbgra32);
            var drawing = new DrawingVisual();
            using (var context = drawing.RenderOpen())
            {
                context.DrawRectangle(Window.Background, null, new Rect(0, 0, bitmap.Width, bitmap.Height));
                context.DrawRectangle(new VisualBrush(content), null, new Rect(16, 16, content.ActualWidth, content.ActualHeight));
            }
            bitmap.Render(drawing);
            var png = new System.Windows.Media.Imaging.PngBitmapEncoder(); png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            using var image = File.Create(Path.Combine(folder, name + ".png")); png.Save(image);
        }

        internal async Task Open(FolderMeasurements reference, FolderMeasurements current, double width = 1050, double height = 680, ReferenceLibrary? library = null)
        {
            Window?.Close();
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, "reference.yereldisk");
            (reference with { MeasuredAt = current.MeasuredAt.AddDays(-1) }).Write(file, compressed: true);
            Window = new ComparisonWindow(Scan(current), current.MeasuredAt, library ?? new ReferenceLibrary(Path.Combine(folder, "library.json")))
            {
                Owner = owner, WindowStartupLocation = WindowStartupLocation.Manual, Left = -24000, Top = 0, Width = width, Height = height,
                ShowInTaskbar = false, ShowActivated = false
            };
            Window.Show();
            // Windows takes the keyboard focus away when somebody activates another window during the run. The test window ignores
            // that message (WM_KILLFOCUS); focus that the application itself loses is still seen.
            ((HwndSource)PresentationSource.FromVisual(Window)!).AddHook((nint _, int message, nint _, nint _, ref bool handled) => { if (message == 0x0008) handled = true; return 0; });
            await Window.OpenReferenceAsync(file);
            await Idle();
        }

        public void Dispose() => Window?.Close();
        internal FolderChange Row(string path) => Grid.Items.OfType<FolderChange>().Single(row => row.Path == path);
        internal void Select(string path) => Grid.SelectedItem = Row(path);

        internal async Task FocusRow(string path, bool select)
        {
            var row = Row(path);
            if (select) Grid.SelectedItem = row;
            Grid.ScrollIntoView(row); await Idle(); Window.UpdateLayout();
            Keyboard.Focus(Descendants<DataGridCell>(Grid.ItemContainerGenerator.ContainerFromItem(row)).First()); await Idle();
        }

        // Opens a folder without depending on what the scenario is about.
        internal async Task Enter(string path)
        {
            await Click(Window.RootsButton, "Seçili kökler");
            Select(path);
            await Click(Window.EnterButton, path);
        }

        internal async Task Click(Button button, string location)
        {
            button.Focus(); await Idle();
            button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await Settle(location);
        }

        internal async Task Press(Key key, string? location = null)
        {
            var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(Window)!, Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            InputManager.Current.ProcessInput(args);
            await Settle(location);
        }

        internal async Task Settle(string? location = null)
        {
            for (int i = 0; i < 80 && (!Grid.IsEnabled || (location != null && Window.Location.Text != location)); i++) { await Task.Delay(15); await Idle(); }
            await Idle();
            if (location != null && Window.Location.Text != location) throw new InvalidOperationException($"Expected {location}, the list shows {Window.Location.Text}");
        }

        static async Task Idle() { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); }

        static ScanResult Scan(FolderMeasurements measurements)
        {
            var folders = new Dictionary<string, FolderEntry>(StringComparer.Ordinal);
            foreach (var item in measurements.Folders)
            {
                var parent = FolderMeasurements.ParentOf(item.Path) is { } above ? folders.GetValueOrDefault(above) : null;
                var entry = new FolderEntry(item.Path, parent) { LogicalBytes = item.Bytes, Measurement = item.Reliable ? MeasurementState.Measured : MeasurementState.Partial };
                parent?.Children.Add(entry);
                folders.Add(item.Path, entry);
            }
            return new(folders[Root]) { RootVolumeIds = measurements.RootVolumes!.ToDictionary(volume => volume.Root, volume => volume.Id) };
        }

        static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is T match) yield return match;
                foreach (var nested in Descendants<T>(child)) yield return nested;
            }
        }
    }

    static ScanResult Example(long size)
    {
        var root = new FolderEntry(Root, null) { LogicalBytes = size };
        var child = new FolderEntry(Child, root) { LogicalBytes = size };
        root.Children.Add(child);
        child.Children.Add(new(Grandchild, child) { LogicalBytes = size });
        return new(root) { RootVolumeIds = new Dictionary<string, Guid> { [Root] = new("CA2850BD-9DD1-484C-B6C3-E4BF7DC94BE0") } };
    }
    sealed class FakeService : IScanService
    {
        internal ScanOutcome Outcome { get; } = new(Example(900), []);
        public string[] NormalizeRoots(IEnumerable<string> paths) => paths.ToArray();
        public Task<ScanOutcome> ScanAsync(ScanRequest request, IProgress<ScanProgress>? progress, CancellationToken token) => Task.FromResult(Outcome);
    }
}
