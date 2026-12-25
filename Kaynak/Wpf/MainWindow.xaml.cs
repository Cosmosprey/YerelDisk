using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using YerelDisk.Presentation;

namespace YerelDisk.Wpf;

public partial class MainWindow : Window
{
    internal WorkspaceViewModel Model { get; }
    bool initialized, dark, closing, allowClose;
    Task exportTask = Task.CompletedTask;
    internal Task PendingView { get; private set; } = Task.CompletedTask;
    int navigationVersion;
    double pendingWheelDistance;
    bool wheelQueued;
    object? lastSelection;
    ReferenceLibrary? referenceLibrary;
    Lazy<ScanProfiles> scanProfiles = new(ScanProfiles.LoadDefault);
    // Claude 1.31.0 (language branch): language + colour theme are the only remembered preferences (see AppearancePreferences).
    // A window created without a store keeps them in memory only, so tests and tools never touch %LocalAppData%.
    readonly AppearancePreferences preferences;
    // Widths that the user has dragged. They live as long as the application and are never written to the disk.
    sealed class SessionWidths { internal double Details = DefaultDetailsWidth; internal readonly Dictionary<(WorkspaceView, bool, string), DataGridLength> Columns = []; }
    SessionWidths widths = new();
    const double DefaultDetailsWidth = 310, MinimumDetailsWidth = 240, MinimumListWidth = 600;
    double fittedDetailsWidth = DefaultDetailsWidth;
    public MainWindow() : this(new WorkspaceViewModel(), AppearancePreferences.LoadDefault()) { }
    internal MainWindow(WorkspaceViewModel model, AppearancePreferences? preferences = null)
    {
        Model = model;
        this.preferences = preferences ?? AppearancePreferences.None();
        InitializeComponent();
        if (this.preferences.Dark) SetTheme(true);
        // Claude 1.31.0 (language pilot): the version card carries the live version number, so its text is built in code.
        if (VersionCard.Child is TextBlock card && typeof(MainWindow).Assembly.GetName().Version is { } version)
            card.Text = L.F("YERELDİSK\nSürüm {0}", $"{version.Major}.{version.Minor}.{version.Build}");
        DataContext = Model;
        // A window in the other language shows the same messages again, but they are no news.
        announcedErrors = Model.ErrorsShown; announcedReports = Model.ReportsSaved;
        initialized = true;
        Model.PropertyChanged += ModelChanged;
        DistributionChart.SelectionRequested += Model.SelectDistributionSegment;
        DistributionChart.NavigationRequested += async segment =>
        {
            if (Model.CanUseDistribution && Model.Distribution.Segments.Contains(segment) && segment.CanEnter && segment.Folder is { } target)
                await EnterFolderAsync(target);
        };
        TreemapChart.SelectionRequested += Model.SelectTreemapSegment;
        TreemapChart.NavigationRequested += async segment =>
        {
            if (Model.CanUseTreemap && Model.Treemap.Segments.Contains(segment) && segment.CanEnter && segment.Folder is { } target)
                await EnterFolderAsync(target);
        };
        TreemapChart.SetTheme(dark);
        TreemapChart.UpdateModel(Model.Treemap, Model.SelectedRow);
        ResultsGrid.RowStyle = Spoken<DataGridRow>(SpokenTextConverter.Row);
        ResultsGrid.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler(ColumnResized), handledEventsToo: true);
        ResultsArea.SizeChanged += (_, _) => FitDetails();
        ConfigureColumns();
        WindowPlacement.Attach(this, maximizeOnSmallScreen: true);
    }

    async void Navigate(object sender, RoutedEventArgs e)
    {
        if (!initialized || sender is not RadioButton { Tag: string name } || !Enum.TryParse<WorkspaceView>(name, out var view)) return;
        await NavigateAsync(view);
    }
    internal async Task NavigateAsync(WorkspaceView view)
    {
        if (Model.IsRemeasuring)
        {
            (Model.View switch { WorkspaceView.Folders => FoldersNav, WorkspaceView.Files => FilesNav, WorkspaceView.Review => ReviewNav, WorkspaceView.Issues => IssuesNav, _ => SettingsNav }).IsChecked = true;
            return;
        }
        int version = ++navigationVersion;
        Task transition = Model.SetViewAsync(view);
        (view switch { WorkspaceView.Folders => FoldersNav, WorkspaceView.Files => FilesNav, WorkspaceView.Review => ReviewNav, WorkspaceView.Issues => IssuesNav, _ => SettingsNav }).IsChecked = true;
        ConfigureColumns(); FitWorkspace();
        await transition;
        if (version != navigationVersion || Model.View != view) return;
        FitWorkspace();
    }
    // The name that a screen reader reads for a row or a cell, on top of the look from the theme.
    Style Spoken<T>(string key) where T : FrameworkElement
    {
        var text = new MultiBinding { Converter = new SpokenTextConverter(Model), ConverterParameter = key };
        text.Bindings.Add(new Binding(".")); text.Bindings.Add(new Binding("Inventory.Revision") { Source = Model });
        return new Style(typeof(T), (Style)FindResource(typeof(T))) { Setters = { new Setter(AutomationProperties.NameProperty, text) } };
    }
    internal void ConfigureColumns()
    {
        ResultsGrid.Columns.Clear();
        ResultsGrid.RowHeight = Model.IsReview ? double.NaN : 38;
        ResultsGrid.MinRowHeight = Model.IsReview ? 80 : 0;
        void AddReview(string title, string key, string template, double minimum, double stars = 0)
        {
            var column = new DataGridTemplateColumn
            {
                Header = L.T(title), SortMemberPath = key, CellTemplate = (DataTemplate)FindResource(template), MinWidth = minimum,
                Width = stars > 0 ? new DataGridLength(stars, DataGridLengthUnitType.Star) : new DataGridLength(minimum), CellStyle = Spoken<DataGridCell>(key)
            };
            ResultsGrid.Columns.Add(column);
        }
        // minimum: enough for the title in both languages, because the widths stay when the language changes. For the folder and file list
        // the minimums add up to about 10 units less than the narrowest list has beside its scroll bar.
        void Add(string title, string key, double width, bool fill = false, double minimum = 70)
        {
            bool showTime = key == "Measurement" && Model.HasMixedMeasurements;
            IValueConverter converter = showTime ? new MeasurementCellConverter(Model) : new CellTextConverter();
            var textStyle = new Style(typeof(TextBlock));
            textStyle.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
            textStyle.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding(".") { Converter = converter, ConverterParameter = showTime ? "Full" : key }));
            DataGridColumn column = Model.View == WorkspaceView.Folders && key == "Name"
                ? new DataGridTemplateColumn { CellTemplate = (DataTemplate)FindResource("FolderNameTemplate") }
                : new DataGridTextColumn { Binding = new Binding(".") { Converter = converter, ConverterParameter = key }, ElementStyle = textStyle };
            column.Header = key == "Count" ? L.C("Sayı sütunu", title) : L.T(title); column.SortMemberPath = key; // "Dosya" is a file name in the Files view but a file count here
            column.Width = fill ? new DataGridLength(1, DataGridLengthUnitType.Star) : new DataGridLength(width);
            column.MinWidth = fill ? width : minimum;
            ResultsGrid.Columns.Add(column);
        }
        switch (Model.View)
        {
            case WorkspaceView.Folders:
                Add("Klasör", "Name", 145, true); Add("Boyut", "Size", 130); Add("Ayrılan alan¹", "Allocated", 130, minimum: 113); Add("Dosya", "Count", 95); Add("Uyarı", "Issues", 80, minimum: 72);
                Add("Ölçüm", "Measurement", 145, minimum: 97);
                if (Model.TechnicalColumns) { Add("Kendi ek akışları", "Streams", 140, minimum: 125); Add("Tam konum", "Path", 350, minimum: 86); }
                break;
            case WorkspaceView.Files:
                Add("Dosya", "Name", 200, true); Add("Boyut", "Size", 125); Add("Ayrılan alan¹", "Allocated", 130, minimum: 113); Add("Değiştirilme", "Modified", 145, minimum: 88);
                Add("Ölçüm", "Measurement", 145, minimum: 97);
                if (Model.TechnicalColumns) { Add("Ek akışlar", "Streams", 140, minimum: 96); Add("Tam konum", "Path", 380, minimum: 86); }
                break;
            case WorkspaceView.Review:
                if (Model.IsUnrecognized)
                {
                    AddReview("Klasör / üst konum", "Name", "UnrecognizedNameTemplate", 160, 1); Add("Boyut¹", "Size", 95);
                    AddReview("İlk kontrol", "Path", "UnrecognizedSignalTemplate", 250, 2);
                    ResultsGrid.Columns[^1].CanUserSort = false;
                    AddReview("Ölçüm", "Measurement", "ReviewMeasurementTemplate", 125);
                    if (Model.TechnicalColumns) { Add("Dosya", "Count", 95); Add("Uyarı", "Issues", 80, minimum: 72); Add("Tam konum", "Path", 380, minimum: 86); }
                    break;
                }
                AddReview("Klasör / amaç", "Name", "ReviewNameTemplate", 160, 1); Add("Boyut¹", "Size", 95);
                AddReview("Değerlendirme / ilk adım", "ReviewSignal", "ReviewSignalTemplate", 250, 2);
                AddReview("Ölçüm", "Measurement", "ReviewMeasurementTemplate", 125);
                if (Model.TechnicalColumns) { Add("Tür / karar koşulu", "Kind", 185, minimum: 162); Add("Amaç dayanağı", "Evidence", 190, minimum: 130); Add("Tam konum", "Path", 380, minimum: 86); }
                break;
            case WorkspaceView.Issues:
                Add("Konum", "Path", 250); Add("Açıklama", "Reason", 260, true);
                break;
        }
        if (ResultsGrid.Columns.Count > 0) ResultsGrid.Columns[0].CellStyle = Spoken<DataGridCell>(SpokenTextConverter.Row);
        foreach (var column in ResultsGrid.Columns) if (widths.Columns.TryGetValue(WidthKey(column), out var width)) column.Width = width;
        ShowSorting();
    }
    // The model sorts the rows. The table does not know about it and forgets the direction of its columns with every new set of rows.
    void ShowSorting()
    { foreach (var column in ResultsGrid.Columns) column.SortDirection = column.SortMemberPath != Model.SortKey ? null : Model.SortDescending ? ListSortDirection.Descending : ListSortDirection.Ascending; }
    void RowsReplaced(object? sender, DataTransferEventArgs e) { if (ReferenceEquals(e.TargetObject, ResultsGrid)) ShowSorting(); }

    (WorkspaceView, bool, string) WidthKey(DataGridColumn column) => (Model.View, Model.IsUnrecognized, column.SortMemberPath);
    // A column that gets wider takes the room from its neighbours, which keep their old width as a wish. All widths are therefore kept
    // as they are seen after the drag; a column that fills the rest keeps its share.
    void ColumnResized(object sender, DragCompletedEventArgs e)
    {
        if (e.Canceled || e.OriginalSource is not Thumb { TemplatedParent: DataGridColumnHeader }) return;
        ResultsGrid.UpdateLayout();
        foreach (var column in ResultsGrid.Columns) widths.Columns[WidthKey(column)] = new(column.ActualWidth, column.Width.IsStar ? DataGridLengthUnitType.Star : DataGridLengthUnitType.Pixel);
        foreach (var column in ResultsGrid.Columns) column.Width = widths.Columns[WidthKey(column)];
    }

    void ChooseRoots(object sender, RoutedEventArgs e)
    {
        var dialog = new RootsWindow(Model.Roots, Model.NormalizeRoots, Model.Exclusions, () => scanProfiles.Value) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        Model.Roots.Clear();
        foreach (string path in dialog.Paths) Model.Roots.Add(path);
        Model.Exclusions.Clear();
        foreach (string path in dialog.Exclusions) Model.Exclusions.Add(path);
        Model.ClearError();
    }
    async void StartScan(object sender, RoutedEventArgs e)
    {
        if (Model.IsSettings) await NavigateAsync(WorkspaceView.Folders);
        // Gemini 1.30.3: window close during NavigateAsync disposes the model before ScanAsync runs.
        if (closing || allowClose || Model.IsDisposed) return;
        await Model.ScanAsync(); ConfigureColumns();
        if (Model.View == WorkspaceView.Folders) FoldersNav.IsChecked = true;
    }
    async void ShowTable(object sender, RoutedEventArgs e) => await Model.SetFolderPresentationAsync(FolderPresentation.Table);
    async void Remeasure(object sender, RoutedEventArgs e)
    {
        if (Model.IsSettings) await NavigateAsync(WorkspaceView.Folders);
        // Gemini 1.30.3: window close during NavigateAsync disposes the model before RemeasureAsync runs.
        if (closing || allowClose || Model.IsDisposed) return;
        await Model.RemeasureAsync(); ConfigureColumns();
        if (Model.View == WorkspaceView.Folders) FoldersNav.IsChecked = true;
    }
    async void RefreshSelected(object sender, RoutedEventArgs e)
    {
        // Gemini 1.30.3: match StartScan/Remeasure close guard before calling RefreshSelectedAsync.
        if (closing || allowClose || Model.IsDisposed) return;
        await Model.RefreshSelectedAsync(); ConfigureColumns();
    }
    async void ShowDistribution(object sender, RoutedEventArgs e) => await Model.SetFolderPresentationAsync(FolderPresentation.Distribution);
    async void ShowTreemap(object sender, RoutedEventArgs e) => await Model.SetFolderPresentationAsync(FolderPresentation.Treemap);
    void StopScan(object sender, RoutedEventArgs e) => Model.CancelScan();
    async void GoUp(object sender, RoutedEventArgs e) => await GoUpAsync();
    async void SearchChanged(object sender, TextChangedEventArgs e)
    {
        if (!initialized || Model.IsPublishingState) return;
        // Snapshot the control value explicitly: TextChanged and two-way binding
        // updates must not race and leave the list one keystroke behind.
        Model.Search = SearchBox.Text;
        PendingView = Model.RefreshAsync(true); await PendingView;
    }
    async void ReviewFilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!initialized || Model.IsPublishingState || Model.IsRemeasuring || !Model.IsReview) return;
        if (ReviewMinimumSelector.SelectedValue is int minimum) Model.ReviewMinimum = minimum;
        if (ReviewKindSelector.SelectedValue is int kind) Model.ReviewKindFilter = kind;
        PendingView = Model.RefreshAsync(); await PendingView;
    }
    async void ReviewCollectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!initialized || Model.IsPublishingState || !Model.IsReview || ReviewCollectionSelector.SelectedValue is not int next) return;
        PendingView = Model.SetReviewCollectionAsync(next);
        ConfigureColumns(); FitWorkspace(); await PendingView;
    }
    async void FolderFilterChanged(object sender, RoutedEventArgs e) => await Model.RefreshAsync();
    void TechnicalChanged(object sender, RoutedEventArgs e) => ConfigureColumns();
    void ClearSearch(object sender, RoutedEventArgs e) => Model.Search = "";
    async void ClearReviewFilters(object sender, RoutedEventArgs e) { PendingView = Model.ClearReviewFiltersAsync(); await PendingView; }
    async void SortResults(object sender, DataGridSortingEventArgs e)
    {
        e.Handled = true; bool focused = ListHasFocus;
        await Model.SortAsync(e.Column.SortMemberPath);
        ShowSorting();
        if (focused && FocusIsFree) FocusRow(RowInView());
    }
    void ScrollResults(object sender, MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.None || e.Delta == 0
            || ResultsGrid.Template.FindName("DG_ScrollViewer", ResultsGrid) is not ScrollViewer { ScrollableHeight: > 0 } viewer)
            return;

        // Keep fractional touchpad deltas and combine bursts before applying the offset.
        // Claude 1.21.1: follow Windows' "lines per notch" setting (Settings > Mouse). Page mode (-1)
        // moves one viewport per notch. Claude 1.30.1: 12 px per line (36 px at the default three lines,
        // about one row per notch); it was 8 px (24 px, 0.6 row), which felt slow on long lists.
        int lines = SystemParameters.WheelScrollLines;
        double perNotch = lines < 0 ? viewer.ViewportHeight : 12d * lines;
        pendingWheelDistance -= e.Delta * (perNotch / Mouse.MouseWheelDeltaForOneLine);
        e.Handled = true;
        if (wheelQueued) return;
        wheelQueued = true;
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            wheelQueued = false;
            double distance = pendingWheelDistance;
            pendingWheelDistance = 0;
            if (viewer.IsVisible)
                viewer.ScrollToVerticalOffset(Math.Clamp(viewer.VerticalOffset + distance, 0, viewer.ScrollableHeight));
        }));
    }
    async void ResultDoubleClick(object sender, MouseButtonEventArgs e)
    {
        // WPF reports a double-click of every mouse button. Double-clicks on headers/empty space never act on the previous selection.
        if (e.ChangedButton == MouseButton.Left && ItemsControl.ContainerFromElement(ResultsGrid, e.OriginalSource as DependencyObject) is DataGridRow { Item: FolderEntry folder })
            await EnterFolderAsync(folder);
    }
    async Task EnterFolderAsync(FolderEntry folder)
    {
        var previous = OpenFolder; bool focused = ListHasFocus; var before = Model.View;
        await Model.EnterAsync(folder); if (Model.View != before) await NavigateAsync(Model.View);
        ShowOpenedFolder(previous, focused && FocusIsFree);
    }
    async Task GoUpAsync()
    {
        var previous = OpenFolder; bool focused = ListHasFocus;
        await Model.GoUpAsync();
        ShowOpenedFolder(previous, focused && FocusIsFree);
    }
    FolderEntry? OpenFolder => Model.IsFolderView ? Model.AppliedQuery?.Folder : null;
    bool ListHasFocus => ResultsGrid.IsKeyboardFocusWithin || TreemapChart.IsKeyboardFocusWithin || DistributionChart.IsKeyboardFocusWithin;
    // The focus of a removed row falls back to the window. Anywhere else the user has put it in the meantime, and it stays there.
    bool FocusIsFree => ListHasFocus || Keyboard.FocusedElement is not UIElement { IsVisible: true } element || ReferenceEquals(element, this);
    // Opening a folder replaces the rows: the focused row disappears, and the new list would keep the scroll position of the old
    // one, which hides its largest folders. Going up shows the folder that was left.
    void ShowOpenedFolder(FolderEntry? previous, bool focus)
    {
        if (OpenFolder is not { } open || ReferenceEquals(open, previous)) return;
        if (Model.IsTreemap && focus) TreemapChart.FocusTile(Model.SelectedRow as FolderEntry);
        if (Model.IsDistribution && focus) DistributionChart.FocusBar(Model.SelectedRow as FolderEntry);
        if (!Model.ShowTable) return;
        ResultsGrid.UpdateLayout();
        if (Model.SelectedRow is { } selected) ResultsGrid.ScrollIntoView(selected);
        else if (ResultsGrid.Template.FindName("DG_ScrollViewer", ResultsGrid) is ScrollViewer viewer) viewer.ScrollToTop();
        if (focus) FocusRow(Model.SelectedRow ?? Model.Rows.FirstOrDefault());
    }
    void FocusRow(object? item) => GridFocus.MoveTo(ResultsGrid, item);
    // Sorting keeps the scroll position, so a selected row that moved out of view does not pull the list along.
    object? RowInView()
    {
        ResultsGrid.UpdateLayout(); double top = ResultsGrid.ColumnHeaderHeight;
        if (Model.SelectedRow is { } selected && ResultsGrid.ItemContainerGenerator.ContainerFromItem(selected) is DataGridRow { IsVisible: true } row
            && row.TranslatePoint(new Point(), ResultsGrid).Y is var y && y >= top - 1 && y + row.ActualHeight <= ResultsGrid.ActualHeight) return selected;
        return ResultsGrid.InputHitTest(new Point(20, top + 20)) is DependencyObject hit && ItemsControl.ContainerFromElement(ResultsGrid, hit) is DataGridRow first ? first.Item : null;
    }
    async void ResultsKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None || (!Model.IsFolderView && !Model.IsUnrecognized)) return;
        if (ItemsControl.ContainerFromElement(ResultsGrid, e.OriginalSource as DependencyObject) is not DataGridRow { Item: FolderEntry folder }) return;
        // Enter means the row that has the focus. It need not be the selected one: a folder that was just opened has no selection, and
        // sorting can move the selected row out of view. EnterAsync decides whether the folder can be opened. The key is handled even
        // if it cannot, because the grid would move on to the next row and a second Enter would open that one.
        e.Handled = true; PendingView = EnterFolderAsync(folder); await PendingView;
    }
    void OpenLocation(object sender, RoutedEventArgs e)
    {
        if (!Model.CanUseSelection || Model.SelectedPath is not { } path) return;
        Model.ClearError();
        try { Process.Start(PresentationText.Explorer(path)); } catch (Exception ex) { Model.ShowError(ex.Message); }
    }
    void CopyPath(object sender, RoutedEventArgs e)
    {
        if (!Model.CanUseSelection || Model.SelectedPath is not { } path) return;
        Model.ClearError();
        try { Clipboard.SetText(path); } catch (Exception ex) { Model.ShowError(ex.Message); }
    }
    void ShowDetails(object sender, RoutedEventArgs e)
    {
        if (!Model.CanSearch) return;
        CreateDetailsWindow().ShowDialog();
    }
    internal DetailsWindow CreateDetailsWindow() => new(Model.Details) { Owner = this };
    void ShowPopulation(object sender, RoutedEventArgs e)
    {
        if (Model.CanAnalyzePopulation) CreatePopulationWindow()?.ShowDialog();
    }
    internal PopulationWindow? CreatePopulationWindow()
        => Model.CanAnalyzePopulation && Model.Scan is { } scan && Model.PopulationTarget is { } target
            ? new(scan, target) { Owner = this } : null;
    int announcedErrors, announcedReports;
    // These messages appear away from the focus, where a screen reader does not notice them. Each one is announced once, however often
    // the texts are bound again.
    void AnnounceMessages()
    {
        if (announcedErrors != Model.ErrorsShown) { announcedErrors = Model.ErrorsShown; Announce(ErrorText); }
        if (announcedReports != Model.ReportsSaved && !Model.IsExporting) { announcedReports = Model.ReportsSaved; Announce(ReportNoticeText); }
    }
    // After the layout: a message in a box that was hidden until now cannot be read before.
    void Announce(TextBlock text) => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
    { if (text.IsVisible && text.Text.Length > 0) UIElementAutomationPeer.CreatePeerForElement(text)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged); });
    void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is null or nameof(WorkspaceViewModel.Error) or nameof(WorkspaceViewModel.ReportNotice)) AnnounceMessages();
        if (e.PropertyName is null or nameof(WorkspaceViewModel.IsDistribution) or nameof(WorkspaceViewModel.IsTreemap) or nameof(WorkspaceViewModel.IsVisualPresentation) or nameof(WorkspaceViewModel.HasError)) FitWorkspace();
        if (e.PropertyName is null or nameof(WorkspaceViewModel.Treemap) or nameof(WorkspaceViewModel.IsTreemap))
        {
            if (Model.IsTreemap) TreemapChart.UpdateModel(Model.Treemap, Model.SelectedRow);
            else if (TreemapChart.CurrentTiles.Count > 0) TreemapChart.UpdateModel(TreemapModel.Empty, null);
        }
        if (e.PropertyName is not (null or nameof(WorkspaceViewModel.SelectedRow))) return;
        if (Model.IsTreemap) TreemapChart.UpdateSelection(Model.SelectedRow);
        if (!ReferenceEquals(lastSelection, Model.SelectedRow)) { lastSelection = Model.SelectedRow; SelectionScroll.ScrollToTop(); }
    }

    void CloseError(object sender, RoutedEventArgs e)
    {
        // The button disappears together with the message, so the focus goes on to what follows it.
        if (ErrorCloseButton.IsKeyboardFocused) ErrorCloseButton.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
        Model.ClearError();
    }

    async void Export(object sender, RoutedEventArgs e)
    {
        if (closing || allowClose || Model.IsDisposed || !Model.CanExport) return;
        var dialog = new SaveFileDialog { Filter = L.T("CSV raporu (*.csv)|*.csv"), FileName = "YerelDisk-rapor.csv", AddExtension = true, DefaultExt = ".csv", OverwritePrompt = true };
        if (dialog.ShowDialog(this) != true) return;
        // Gemini 1.30.3: window close while SaveFileDialog is open must not touch a disposed model.
        if (closing || allowClose || Model.IsDisposed || !Model.CanExport) return;
        await ExportAsync(dialog.FileName);
    }
    internal async Task ExportAsync(string filename)
    {
        if (!Model.CanExport) return;
        bool focused = ExportButton.IsFocused;
        exportTask = Model.ExportAsync(filename); await exportTask;
        // The button was off meanwhile, which drops its focus to the window.
        if (focused && !closing && FocusIsFree && !ListHasFocus) ExportButton.Focus();
    }

    async void ShowComparison(object sender, RoutedEventArgs e)
    {
        if (Model.CanCompareMeasurements && Model.Scan is { } scan)
        {
            var dialog = new ComparisonWindow(scan, Model.MeasurementCompletedAt, referenceLibrary ??= ReferenceLibrary.LoadDefault()) { Owner = this };
            dialog.ShowDialog();
            if (dialog.InspectionPath is { } path)
            {
                PendingView = InspectComparisonFolderAsync(scan, path);
                await PendingView;
            }
        }
    }

    internal async Task InspectComparisonFolderAsync(ScanResult expectedScan, string path)
    {
        if (!await Model.InspectComparisonFolderAsync(expectedScan, path)) return;
        ++navigationVersion;
        FoldersNav.IsChecked = true;
        ConfigureColumns(); FitWorkspace();
        ShowOpenedFolder(null, focus: true);
    }

    void ToggleTheme(object sender, RoutedEventArgs e) { SetTheme(!dark); preferences.SetDark(dark); }
    void ToggleLanguage(object sender, RoutedEventArgs e) => SwitchLanguage(L.Language == "tr" ? "en" : "tr");

    // Claude 1.31.0 (language pilot): XAML text is resolved when a window loads, so a language change builds a
    // new window for the SAME WorkspaceViewModel. Scan result, selection, filters and the session-only profile and
    // reference lists move with it; the old window lets go of the model's PropertyChanged event and closes
    // WITHOUT disposing the model (allowClose is already true, so WindowClosing does nothing). Only while idle.
    // Texts the model stored earlier (status line, notices) keep the language they were written in.
    internal MainWindow? SwitchLanguage(string language, bool remember = true)
    {
        if (closing || allowClose || !Model.CanSwitchLanguage || Model.IsRefreshing || language == L.Language) return null;
        L.Use(language);
        Model.PropertyChanged -= ModelChanged;
        // Width and Height of a window that was opened maximized are those of the screen; what it returns to is in RestoreBounds.
        var place = WindowState == WindowState.Maximized && !RestoreBounds.IsEmpty ? RestoreBounds : new Rect(Left, Top, Width, Height);
        var next = new MainWindow(Model, preferences)
        {
            WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = ShowActivated, ShowInTaskbar = ShowInTaskbar,
            MinWidth = MinWidth, MinHeight = MinHeight, Left = place.Left, Top = place.Top, Width = place.Width, Height = place.Height, WindowState = WindowState
        };
        FitDetails(); next.widths = widths; // First the width of a drag that was not followed by anything else.
        next.referenceLibrary = referenceLibrary; next.scanProfiles = scanProfiles;
        if (remember) preferences.SetLanguage(language);
        next.SetTheme(dark);
        next.SelectNavigation(Model.View);
        Model.LanguageChanged();
        next.ConfigureColumns();
        Application.Current.MainWindow = next;
        next.Show();
        allowClose = true; Close();
        return next;
    }
    void SelectNavigation(WorkspaceView view)
        => (view switch { WorkspaceView.Folders => FoldersNav, WorkspaceView.Files => FilesNav, WorkspaceView.Review => ReviewNav, WorkspaceView.Issues => IssuesNav, _ => SettingsNav }).IsChecked = true;
    async void InspectInventory(object sender, RoutedEventArgs e) { if (!Model.IsRemeasuring) await Model.Inventory.InspectAsync(); }
    void ForgetInventory(object sender, RoutedEventArgs e) { if (!Model.IsRemeasuring) Model.Inventory.Forget(); }
    internal void SetTheme(bool useDark)
    {
        dark = useDark;
        string[] keys = ["Canvas", "Surface", "Soft", "Ink", "Muted", "Line", "Accent", "Selection", "WarningSurface", "WarningLine", "ErrorSurface", "ErrorLine", "ErrorInk", "PrimaryInk", "PrimaryOver", "PrimaryDown", "PrimaryOff", "PrimaryOffInk"];
        string[] colors = dark ? ["#101827", "#192437", "#202E43", "#EDF2FA", "#A9B7CC", "#314159", "#8FA7FF", "#2C3F66", "#352E24", "#6F5B35", "#40222A", "#D9666F", "#FFB3B8", "#101B36", "#A6B9FF", "#7A93F7", "#2C3A53", "#B4C0D4"] : ["#F3F5FA", "#FFFFFF", "#F5F7FC", "#202C45", "#64728B", "#E2E7F0", "#4263EB", "#EAF0FF", "#FFF4DE", "#EBD6AA", "#FDE8E8", "#C8373B", "#A61B22", "#FFFFFF", "#3551D1", "#2A41B0", "#DFE5F3", "#55617A"];
        for (int i = 0; i < keys.Length; i++) Application.Current.Resources[keys[i]] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colors[i]));
        TreemapChart?.SetTheme(dark);
        TitleBar.Follow(dark);
    }
    // Not async: what an async method does to the culture of the thread ends with that method, so rows that are drawn later would keep the
    // numbers of the old language.
    void ResetSettings(object sender, RoutedEventArgs e)
    {
        if (Model.IsRemeasuring) return;
        FitDetails(); widths = new(); FitDetails(); // The first call takes over the last drag, which would otherwise count as a new one.
        Model.Inventory.Forget();
        Model.Workers = 0; Model.FileLimit = 100_000; Model.RefreshCacheMiB = 0; Model.SinglePass = false; Model.FullFolderPath = false; Model.TechnicalColumns = false; SetTheme(false); ConfigureColumns();
        // Language and theme are back to their defaults too (Windows display language, light), and the preference file is removed.
        preferences.Reset();
        if (L.Language != L.Detect()) SwitchLanguage(L.Detect(), remember: false);
        _ = Model.RefreshAsync();
    }
    void WindowSizeChanged(object sender, SizeChangedEventArgs e) { if (initialized) FitWorkspace(); }
    void FitWorkspace()
    {
        // At narrow widths details have a dedicated F6 dialog rather than squeezing
        // the table and explaining risks inside an unreadably small panel.
        bool side = ShowsDetails;
        DetailsCard.Visibility = side ? Visibility.Visible : Visibility.Collapsed;
        CompactSelectionActions.Visibility = side ? Visibility.Collapsed : Visibility.Visible;
        DetailSplitter.Visibility = side ? Visibility.Visible : Visibility.Collapsed;
        FitDetails();
        bool compact = ActualHeight < 790;
        // Claude 1.30.2: at the smallest heights the version card was cut off by the bottom sidebar panel; the version is in the title bar.
        VersionCard.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        bool compactReview = compact && Model.IsReview;
        ResultsPathRow.Visibility = compactReview ? Visibility.Collapsed : Visibility.Visible;
        ScopeNoticeCard.Tag = compact && (Model.IsReview || Model.HasMixedMeasurements || Model.HasError);
        PageHeader.Tag = compact;
        bool compactChart = compact && Model.IsVisualPresentation || compactReview;
        ScopeCard.Padding = compactReview ? new Thickness(14, 4, 14, 4) : compactChart ? new Thickness(14, 7, 14, 7) : new Thickness(16, 12, 16, 12);
        ScopeCard.Margin = new Thickness(0, 0, 0, compactChart ? 8 : 12);
        Metrics.Margin = new Thickness(0, 0, 0, compact ? 8 : 14);
        PageHeader.Margin = new Thickness(0, 0, 0, compact ? 10 : 16);
        foreach (Border card in Metrics.Children.OfType<Border>())
        {
            card.Padding = compact ? new Thickness(14, 8, 14, 8) : new Thickness(16, 12, 16, 12);
            var labels = ((StackPanel)card.Child).Children.OfType<TextBlock>().ToArray();
            labels[1].FontSize = compact ? 22 : 26;
            labels[2].Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        }
    }
    bool ShowsDetails => ActualWidth >= 1220;
    // The details are as wide as the user made them, but never so wide that the list becomes too narrow to read.
    void FitDetails()
    {
        var details = Workspace.ColumnDefinitions[2];
        // The splitter writes into the column, with the mouse and with the arrow keys: a width that was not set here comes from the user.
        if (details.Width.Value != fittedDetailsWidth) widths.Details = details.Width.Value;
        bool side = ShowsDetails; double splitter = side ? 12 : 0;
        double room = ResultsArea.ActualWidth > 0 ? Math.Max(MinimumDetailsWidth, ResultsArea.ActualWidth - splitter - MinimumListWidth) : double.PositiveInfinity;
        fittedDetailsWidth = side ? Math.Clamp(widths.Details, MinimumDetailsWidth, room) : 0;
        // The splitter respects only the limits of the column that it changes, not a minimum of the list.
        details.MinWidth = side ? MinimumDetailsWidth : 0; details.MaxWidth = room;
        Workspace.ColumnDefinitions[1].Width = new GridLength(splitter); details.Width = new GridLength(fittedDetailsWidth);
    }
    void WindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control && Model.CanSearch) { SearchBox.Focus(); SearchBox.SelectAll(); e.Handled = true; }
        else if (e.Key == Key.F6) { ShowDetails(this, new RoutedEventArgs()); e.Handled = true; }
    }
    // Claude 1.7.2: Alt+Up and Esc run after the focused control (bubbling KeyDown), so an open
    // drop-down closes on Esc first. With Alt held WPF reports Key.System; the key is in SystemKey.
    // Handled is set before awaiting: routing has finished by the time an await resumes.
    async void WindowKeyDownAfterControls(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.System && e.SystemKey == Key.Up && (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift | ModifierKeys.Windows)) == 0 && Model.CanGoUp)
        { e.Handled = true; await GoUpAsync(); }
        else if (e.Key == Key.Escape && Model.Search.Length > 0) { Model.Search = ""; e.Handled = true; }
    }
    async void WindowClosing(object? sender, CancelEventArgs e)
    {
        if (allowClose) return;
        if (closing) { e.Cancel = true; return; }
        if (Model.IsBusy || Model.IsExporting || Model.Inventory.IsBusy)
        {
            e.Cancel = true; closing = true; IsEnabled = false;
            Model.CancelScan(); Model.Inventory.Forget(); await Model.CurrentScan; await Model.Inventory.CurrentOperation;
            // It ends only after IsExporting is off again, so this really waits: Close would fail inside the Closing event.
            await exportTask;
            Model.Dispose(); allowClose = true; Close();
        }
        else { allowClose = true; Model.Dispose(); }
    }
}

