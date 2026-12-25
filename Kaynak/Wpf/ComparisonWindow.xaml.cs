using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using YerelDisk.Presentation;

namespace YerelDisk.Wpf;

public partial class ComparisonWindow : Window
{
    static string CompactFilter => L.T("Sıkıştırılmış YerelDisk ölçümü (*.yereldisk)|*.yereldisk");
    static string OpenFilter => L.T("YerelDisk ölçümleri (*.yereldisk, *.yereldisk.json)|*.yereldisk;*.yereldisk.json");
    readonly ScanResult scan;
    readonly DateTimeOffset measuredAt;
    readonly ReferenceLibrary library;
    FolderMeasurements? current;
    FolderComparison? comparison;
    string? parent;
    // The group that is listed or that the open folder was reached from, and the row that was opened there.
    OneSidedFolders? group;
    string? groupRow;
    bool busy;
    internal string? InspectionPath { get; private set; }

    internal ComparisonWindow(ScanResult scan, DateTimeOffset measuredAt, ReferenceLibrary? library = null)
    {
        this.scan = scan;
        this.measuredAt = measuredAt;
        this.library = library ?? new ReferenceLibrary();
        InitializeComponent();
        Dates.Text = L.F("Son ölçüm · {0:g}", measuredAt.ToLocalTime());
        Feedback.Text = L.T("İlk kullanımda bu ölçümü kaydedin. Sonraki taramadan sonra aynı dosyayı burada açın.");
        WindowPlacement.Attach(this);
    }

    FolderMeasurements Current() => current ??= FolderMeasurements.Capture(scan, measuredAt);

    async void SaveReference(object sender, RoutedEventArgs e)
    {
        if (busy) return;
        var dialog = new SaveFileDialog { Filter = CompactFilter, DefaultExt = ".yereldisk", InitialDirectory = library.PickerDirectory(),
            FileName = $"YerelDisk-olcum-{measuredAt.ToLocalTime():yyyy-MM-dd-HHmm}.yereldisk", AddExtension = true };
        if (dialog.ShowDialog(this) != true) return;
        await SaveReferenceAsync(dialog.FileName);
    }

    internal Task SaveReferenceAsync(string filename)
        => RunAsync(L.T("Ölçüm kaydediliyor…"), async () =>
        {
            long fileBytes = await Task.Run(() => Current().WriteWithSize(filename, compressed: true));
            Feedback.Text = L.T("Referans kaydedildi. Daha sonra aynı kapsamı tarayıp bu dosyayı açın.");
            await RecordReference(filename, measuredAt, fileBytes);
        });

    async void OpenReference(object sender, RoutedEventArgs e)
    {
        if (busy) return;
        var dialog = new OpenFileDialog { Filter = OpenFilter, CheckFileExists = true, InitialDirectory = library.PickerDirectory() };
        if (dialog.ShowDialog(this) != true) return;
        await OpenReferenceAsync(dialog.FileName);
    }

    internal Task OpenReferenceAsync(string filename)
        => RunAsync(L.T("Tarama farkları hazırlanıyor…"), async () =>
        {
            var opened = await Task.Run(() =>
            {
                var (reference, fileBytes) = FolderMeasurements.ReadWithSize(filename);
                return (Comparison: new FolderComparison(reference, Current()), FileBytes: fileBytes);
            });
            comparison = opened.Comparison;
            Dates.Text = L.F("Referans · {0:g}     Son ölçüm · {1:g}", comparison.Reference.MeasuredAt.ToLocalTime(), measuredAt.ToLocalTime());
            if (comparison.HasUnverifiedVolumeIdentity)
                Dates.Text += L.T(" · Disk kimliği doğrulanamadı");
            Navigation.Visibility = Changes.Visibility = Visibility.Visible;
            DisplayLargest();
            await RecordReference(filename, comparison.Reference.MeasuredAt, opened.FileBytes);
        });

    async Task RecordReference(string filename, DateTimeOffset date, long fileBytes)
    {
        library.Record(filename, date, fileBytes);
        string? warning = await Task.Run(library.Persist);
        if (warning != null) Feedback.Text += " " + warning;
    }

    async void ShowLibrary(object sender, RoutedEventArgs e)
    {
        if (busy) return;
        var window = new ReferenceLibraryWindow(library) { Owner = this };
        bool selected = window.ShowDialog() == true;
        string? warning = null;
        if (window.Changed)
            await RunAsync(L.T("Referans tercihleri uygulanıyor…"), async () =>
            {
                warning = await Task.Run(library.Persist);
                Feedback.Text = warning ?? L.T("Referans tercihleri güncellendi.");
            });
        if (selected && window.SelectedPath is { } path)
        {
            await OpenReferenceAsync(path);
            if (warning != null && !Feedback.Text.Contains(warning, StringComparison.Ordinal)) Feedback.Text += " " + warning;
        }
    }

    void DisplayLargest()
    {
        if (comparison == null) return;
        group = null;
        Feedback.Text = ComparisonText.Summary(comparison);
        ShowRows(comparison.Largest, null, L.T("Tüm seçili alanlardaki en büyük farklar"));
    }

    void DisplayGroup(OneSidedFolders? folders, string? select = null)
    {
        if (folders == null) return;
        group = folders;
        Feedback.Text = ComparisonText.Explanation(folders);
        ShowRows(folders.Largest, null, ComparisonText.Title(folders), select);
    }

    void ShowLargest(object sender, RoutedEventArgs e) => DisplayLargest();
    void ShowNewlySeen(object sender, RoutedEventArgs e) => DisplayGroup(comparison?.NewlySeen);
    void ShowNoLongerSeen(object sender, RoutedEventArgs e) => DisplayGroup(comparison?.NoLongerSeen);
    void BackToGroup(object sender, RoutedEventArgs e)
    {
        DisplayGroup(group, groupRow);
        GridFocus.MoveTo(Changes, Changes.SelectedItem);
    }
    async void ShowRoots(object sender, RoutedEventArgs e) => await ShowFolder(null);
    async void GoUp(object sender, RoutedEventArgs e)
    {
        if (parent == null || comparison == null) return;
        await BrowseAsync(comparison.Current.Roots.Contains(parent, StringComparer.Ordinal) ? null : FolderMeasurements.ParentOf(parent), parent);
    }
    async void EnterSelected(object sender, RoutedEventArgs e) => await EnterAsync(Changes.SelectedItem as FolderChange);
    async void RowDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ItemsControl.ContainerFromElement(Changes, e.OriginalSource as DependencyObject) is DataGridRow { Item: FolderChange row })
            await EnterAsync(row);
    }
    async void GridKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None) return;
        if (ItemsControl.ContainerFromElement(Changes, e.OriginalSource as DependencyObject) is not DataGridRow { Item: FolderChange row }) return;
        // Enter means the row that has the focus; a folder that was just opened has no selection. The key is handled even if the row
        // has no subfolders, because the grid would move on to the next row and a second Enter would open that one.
        e.Handled = true;
        await EnterAsync(row);
    }
    async Task EnterAsync(FolderChange? row)
    {
        if (row is not { CanEnter: true }) return;
        if (parent == null) groupRow = row.Path;
        await BrowseAsync(row.Path);
    }

    // Opening a folder and going up continue in the list, on the first row or on the folder that was left.
    async Task BrowseAsync(string? path, string? left = null)
    {
        bool focused = Changes.IsKeyboardFocusWithin || Navigation.IsKeyboardFocusWithin;
        await ShowFolder(path, left);
        if (focused && FocusIsFree) GridFocus.MoveTo(Changes, Changes.SelectedItem ?? Changes.Items.OfType<FolderChange>().FirstOrDefault());
    }

    // Disabled controls and removed rows drop the focus to the window. Anywhere else the user has put it in the meantime.
    bool FocusIsFree => Changes.IsKeyboardFocusWithin || Navigation.IsKeyboardFocusWithin
        || Keyboard.FocusedElement is not UIElement { IsVisible: true } element || ReferenceEquals(element, this);

    Task ShowFolder(string? path, string? left = null) => RunAsync(L.T("Alt klasörler hazırlanıyor…"), async () =>
    {
        if (comparison == null) return;
        var rows = await Task.Run(() => comparison.At(path));
        if (path == null) group = null;
        Feedback.Text = L.T("Bu düzeydeki klasörler. Karşılaştırılamayan bir klasörde ölçülebilen alt alanlar bulunabilir.");
        ShowRows(rows, path, path ?? L.T("Seçili kökler"), left);
    });

    void ShowRows(IReadOnlyList<FolderChange> rows, string? path, string caption, string? select = null)
    {
        parent = path;
        UpButton.IsEnabled = parent != null;
        Location.Text = caption;
        ShowGroupButton(NewlySeenButton, comparison?.NewlySeen);
        ShowGroupButton(NoLongerSeenButton, comparison?.NoLongerSeen);
        bool insideGroup = parent != null && group != null;
        BackButton.Visibility = insideGroup ? Visibility.Visible : Visibility.Collapsed;
        if (insideGroup) BackButton.Content = ComparisonText.BackButton(group!);
        AutomationProperties.SetName(Changes, parent == null && group != null ? caption : L.T("Klasör boyutu farkları"));
        Changes.ItemsSource = rows;
        Changes.SelectedItem = select == null ? null : rows.FirstOrDefault(row => row.Path == select);
        // The new list would keep the scroll position of the old one.
        if ((Changes.SelectedItem ?? rows.FirstOrDefault()) is { } shown) Changes.ScrollIntoView(shown);
        UpdateSelectionActions();
    }

    // The groups cover the whole comparison, so their buttons belong to the lists that do the same.
    void ShowGroupButton(Button button, OneSidedFolders? folders)
    {
        bool visible = parent == null && folders is { Count: > 0 };
        button.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        if (!visible) return;
        button.Content = ComparisonText.Button(folders!);
        button.ToolTip = ComparisonText.ButtonDetails(folders!);
        AutomationProperties.SetName(button, ComparisonText.ButtonDetails(folders!));
    }

    void SelectionChanged(object sender, SelectionChangedEventArgs e)
        => UpdateSelectionActions();

    void UpdateSelectionActions()
    {
        var row = Changes.SelectedItem as FolderChange;
        EnterButton.IsEnabled = !busy && row is { CanEnter: true };
        InspectButton.IsEnabled = !busy && ComparisonInspection.Resolve(scan, row) != null;
        string hint = ComparisonInspection.Hint(scan, row);
        InspectionHint.Text = hint + L.T(" Üst ve alt klasörler örtüşebilir; satırları toplamayın.");
        InspectButton.ToolTip = hint;
    }

    void InspectSelected(object sender, RoutedEventArgs e)
    {
        if (busy || Changes.SelectedItem is not FolderChange row
            || ComparisonInspection.Resolve(scan, row) is not { } folder) return;
        InspectionPath = folder.Path;
        Close();
    }

    async Task RunAsync(string status, Func<Task> action)
    {
        if (busy) return;
        busy = true;
        var focus = Keyboard.FocusedElement as UIElement;
        UpdateSelectionActions();
        FileActions.IsEnabled = Navigation.IsEnabled = Changes.IsEnabled = false;
        Feedback.Text = status;
        try { await action(); }
        catch (JsonException) { Feedback.Text = L.T("Ölçüm dosyası okunamadı. YerelDisk ile kaydedilmiş geçerli bir ölçüm seçin."); }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException
            or NotSupportedException or System.Security.SecurityException)
        { Feedback.Text = FileErrorText(ex) ?? ex.Message; }
        finally
        {
            busy = false;
            FileActions.IsEnabled = Navigation.IsEnabled = Changes.IsEnabled = true;
            UpdateSelectionActions();
            if (focus is { IsVisible: true, IsEnabled: true } && FocusIsFree) focus.Focus();
        }
    }

    // Claude 1.20.1: .NET file APIs report these with English text ("Access to the path is
    // denied."). YerelDisk's own IOExceptions already carry Turkish text and pass through.
    internal static string? FileErrorText(Exception ex) => ex switch
    {
        FileNotFoundException or DirectoryNotFoundException => L.T("Dosya veya klasör bulunamadı. Konumu denetleyip yeniden deneyin."),
        UnauthorizedAccessException => L.T("Dosyaya erişilemedi. Dosya başka bir programda açık, salt okunur veya bu konuma yazma izni yok olabilir. Başka bir ad ya da konum seçin."),
        IOException { HResult: unchecked((int)0x80070020) or unchecked((int)0x80070021) }
            => L.T("Dosya başka bir programda açık. Programı kapatıp yeniden deneyin ya da başka bir ad seçin."),
        _ => null
    };

    void WindowClosing(object? sender, CancelEventArgs e)
    {
        if (!busy) return;
        // Claude 1.20.1: say why the window stays open instead of ignoring the request.
        e.Cancel = true;
        Feedback.Text = L.T("İşlem sürüyor. Bitince pencereyi kapatabilirsiniz.");
    }
}
