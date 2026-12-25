using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace YerelDisk.Wpf;

internal sealed class RootsWindow : Window
{
    internal readonly ListBox IncludedList = new() { SelectionMode = SelectionMode.Extended };
    internal readonly ListBox ExcludedList = new() { SelectionMode = SelectionMode.Extended };
    internal readonly TextBox PathInput = new() { MinWidth = 120 };
    internal readonly Button IncludedTab = new(), ExcludedTab = new();
    internal readonly Button ProfilesButton = new() { Content = L.T("Profiller…"), Margin = new Thickness(8, 0, 0, 0) };
    internal readonly Button AddPathButton = new() { Content = L.T("Yolu ekle"), Margin = new Thickness(8, 0, 0, 0) };
    internal readonly Button RemoveButton = new() { Content = L.T("Seçileni çıkar"), Margin = new Thickness(8, 0, 0, 0) };
    internal readonly Button PreviousButton = new() { Content = L.T("Önceki listeye dön"), Margin = new Thickness(8, 0, 0, 0), Visibility = Visibility.Collapsed };
    internal readonly Button CancelButton = new() { Content = L.T("İptal"), IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
    internal readonly Button AcceptButton = new() { Content = L.T("Bu kapsamı kullan"), IsDefault = true };
    internal readonly TextBlock Note = new() { TextWrapping = TextWrapping.Wrap };
    readonly TextBlock description = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 12) };
    readonly Func<IEnumerable<string>, string[]> normalizeRoots;
    readonly Func<ScanProfiles> getProfiles;
    bool profilesLoading, closed;
    bool editingExclusions;
    (string[] Paths, string[] Exclusions) previous;
    internal string[] Paths => IncludedList.Items.Cast<string>().ToArray();
    internal string[] Exclusions => ExcludedList.Items.Cast<string>().ToArray();
    ListBox ActiveList => editingExclusions ? ExcludedList : IncludedList;

    internal RootsWindow(IEnumerable<string> roots, Func<IEnumerable<string>, string[]> normalizeRoots, IEnumerable<string>? excluded = null, Func<ScanProfiles>? getProfiles = null)
    {
        this.normalizeRoots = normalizeRoots;
        this.getProfiles = getProfiles ?? (() => new ScanProfiles());
        Closed += (_, _) => closed = true;
        Title = L.T("Tarama kapsamı"); Width = 760; Height = 600; MinWidth = 540; MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "Canvas"); SetResourceReference(ForegroundProperty, "Ink"); FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
        foreach (string root in roots) IncludedList.Items.Add(root);
        foreach (string path in excluded ?? []) ExcludedList.Items.Add(path);
        var panel = new DockPanel { Margin = new Thickness(24) }; Content = panel;
        var top = new StackPanel(); DockPanel.SetDock(top, Dock.Top); panel.Children.Add(top);
        top.Children.Add(new TextBlock { Text = L.T("Nereyi tarayalım?"), FontSize = 23, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 14) });
        var tabs = new WrapPanel(); IncludedTab.Margin = new Thickness(0, 0, 8, 0);
        tabs.Children.Add(IncludedTab); tabs.Children.Add(ExcludedTab); tabs.Children.Add(ProfilesButton); top.Children.Add(tabs); top.Children.Add(description);
        ProfilesButton.Click += ShowProfiles;
        IncludedTab.Click += (_, _) => SelectExclusions(false); ExcludedTab.Click += (_, _) => SelectExclusions(true);
        var bottom = new StackPanel(); DockPanel.SetDock(bottom, Dock.Bottom); panel.Children.Add(bottom);
        var add = new Button { Content = L.T("Klasör ekle · çoklu seçim") };
        add.Click += (_, _) =>
        {
            var picker = new OpenFolderDialog { Multiselect = true, Title = editingExclusions ? L.T("Hariç tutulacak alt klasörleri seçin") : L.T("Taranacak klasörleri seçin") };
            if (picker.ShowDialog(this) == true) AddFolders(picker.FolderNames);
        };
        RemoveButton.Click += (_, _) => RemoveSelected();
        // On the lists and not on the window: in the path box the key belongs to the text.
        IncludedList.KeyDown += ListKeyDown; ExcludedList.KeyDown += ListKeyDown;
        var controls = new WrapPanel { Margin = new Thickness(0, 12, 0, 10) }; controls.Children.Add(add); controls.Children.Add(RemoveButton); controls.Children.Add(PreviousButton); bottom.Children.Add(controls);
        PreviousButton.Click += (_, _) => { Replace(previous.Paths, previous.Exclusions); PreviousButton.Visibility = Visibility.Visible; };
        var manual = new DockPanel(); DockPanel.SetDock(AddPathButton, Dock.Right); manual.Children.Add(AddPathButton); manual.Children.Add(PathInput); bottom.Children.Add(manual);
        AutomationProperties.SetName(PathInput, L.T("Tam yerel klasör yolu"));
        AutomationProperties.SetName(IncludedList, L.T("Taranacak klasörler")); AutomationProperties.SetName(ExcludedList, L.T("Hariç tutulan klasörler"));
        AddPathButton.Click += (_, _) => AddTyped();
        // With an empty box the key goes on to the default button. A key that is still held down after adding a path must not get there.
        PathInput.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || (!e.IsRepeat && string.IsNullOrWhiteSpace(PathInput.Text))) return;
            if (!e.IsRepeat) AddTyped();
            e.Handled = true;
        };
        bottom.Children.Add(new ScrollViewer { Content = Note, MaxHeight = 85, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 10, 0, 10) });
        AcceptButton.Click += (_, _) => { if (AcceptScope()) DialogResult = true; };
        CancelButton.Click += (_, _) => Close();
        var decision = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; decision.Children.Add(CancelButton); decision.Children.Add(AcceptButton); bottom.Children.Add(decision);
        var lists = new Grid(); lists.Children.Add(IncludedList); lists.Children.Add(ExcludedList); panel.Children.Add(lists);
        ((System.Collections.Specialized.INotifyCollectionChanged)IncludedList.Items).CollectionChanged += (_, _) => UpdateCounts(); ((System.Collections.Specialized.INotifyCollectionChanged)ExcludedList.Items).CollectionChanged += (_, _) => UpdateCounts();
        UpdateCounts(); SelectExclusions(false);
        WindowPlacement.Attach(this);
    }
    void RemoveSelected()
    {
        foreach (object item in ActiveList.SelectedItems.Cast<object>().ToArray()) ActiveList.Items.Remove(item);
        UpdateCounts(); ShowScopeNote();
    }
    void ListKeyDown(object sender, KeyEventArgs e)
    {
        var list = (ListBox)sender;
        if (e.Key != Key.Delete || Keyboard.Modifiers != ModifierKeys.None || list.SelectedIndex < 0) return;
        int index = list.SelectedIndex; e.Handled = true; RemoveSelected(); list.UpdateLayout();
        // The focused entry is gone. The next one takes over, so that the key can be pressed again.
        list.SelectedIndex = Math.Min(index, list.Items.Count - 1); list.UpdateLayout();
        ((UIElement?)list.ItemContainerGenerator.ContainerFromIndex(list.SelectedIndex) ?? list).Focus();
    }
    internal void SelectExclusions(bool selected)
    {
        editingExclusions = selected;
        IncludedList.Visibility = selected ? Visibility.Collapsed : Visibility.Visible;
        ExcludedList.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
        IncludedTab.SetResourceReference(BackgroundProperty, selected ? "Surface" : "Selection");
        ExcludedTab.SetResourceReference(BackgroundProperty, selected ? "Selection" : "Surface");
        description.Text = selected
            ? L.T("Bu yollar ve altları taranmaz. Önce taranacak kökü ekleyin; ardından örneğin C:\\Windows'u hariç tutun. Seçili kökün tamamı hariç tutulamaz.")
            : L.T("Birden fazla yerel klasör seçebilirsiniz. Üst klasör altlarını zaten kapsar. İstemediğiniz alt klasörleri Hariç tutulanlar bölümüne ekleyin.");
        ShowScopeNote();
    }
    void ShowScopeNote() => Note.Text = L.T("Bu kapsam oturumda kullanılır; Profiller'den isteğe bağlı hatırlanabilir. Hariç yolların varlığı / boyutu ölçülmez; sonuç ve CSV'de kapsam dışında gösterilir. Ağ ve klasör bağlantıları izlenmez.");
    async void ShowProfiles(object sender, RoutedEventArgs e)
    {
        if (profilesLoading) return;
        profilesLoading = true; ProfilesButton.IsEnabled = false;
        try
        {
            var library = await Task.Run(getProfiles);
            if (closed) return;
            var window = new ProfilesWindow(library, Paths, Exclusions) { Owner = this };
            window.ShowDialog();
            if (window.SelectedProfile is { } profile) ApplyProfile(profile);
        }
        finally { profilesLoading = false; if (!closed) ProfilesButton.IsEnabled = true; }
    }
    internal void ApplyProfile(ScanProfile profile)
    {
        int missing = Replace(profile.Roots, profile.Exclusions);
        Note.Text = L.F("{0} kapsamı yüklendi. Yolları düzenleyebilir ve Bu kapsamı kullan ile onaylayabilirsiniz. Henüz tarama başlamadı; yollar kullanılırken yeniden doğrulanır.", profile.Name)
            + (missing > 0 ? L.F(" Önceki listedeki {0} yol bu profilde yok; Önceki listeye dön ile geri alabilirsiniz.", missing) : "")
            + (profile.CoveredRoots > 0 ? L.F(" Üst klasörü de listede olan {0} klasör çıkarıldı.", profile.CoveredRoots) : "");
    }
    // The lists may have been edited for minutes and are saved nowhere. They stay available, and going back to them keeps the other ones.
    int Replace(IEnumerable<string> paths, IEnumerable<string> exclusions)
    {
        previous = (Paths, Exclusions);
        IncludedList.Items.Clear(); foreach (string path in paths) IncludedList.Items.Add(path);
        ExcludedList.Items.Clear(); foreach (string path in exclusions) ExcludedList.Items.Add(path);
        SelectExclusions(false);
        int missing = previous.Paths.Count(path => !Paths.Any(item => Same(item, path))) + previous.Exclusions.Count(path => !Exclusions.Any(item => Same(item, path)));
        PreviousButton.Visibility = missing > 0 ? Visibility.Visible : Visibility.Collapsed;
        return missing;
    }
    void UpdateCounts()
    {
        IncludedTab.Content = L.F("Taranacaklar · {0}", IncludedList.Items.Count);
        ExcludedTab.Content = L.F("Hariç tutulanlar · {0}", ExcludedList.Items.Count);
    }
    // A path that is still in the box was meant to be used, so it goes into the list that is open, like with the button beside it.
    // If the scope is not valid, it stays in the box to be corrected and the lists are left as they were.
    bool AcceptScope()
    {
        var list = ActiveList; int count = list.Items.Count;
        // What AddFolders says about the listed folders has to be seen before the window closes.
        if (AddTyped(out string typed) is AddResult.Refused or AddResult.Replaced) return false;
        if (ValidateScope()) return true;
        PathInput.Text = typed;
        if (list.Items.Count > count) { list.Items.RemoveAt(count); SelectPath(); }
        return false;
    }
    internal bool ValidateScope()
    {
        try
        {
            string[] normalized = normalizeRoots(Paths);
            string[] excluded = ScanExclusions.Create(normalized, Exclusions).Paths.ToArray();
            IncludedList.Items.Clear(); foreach (string root in normalized) IncludedList.Items.Add(root);
            ExcludedList.Items.Clear(); foreach (string path in excluded) ExcludedList.Items.Add(path);
            return true;
        }
        catch (Exception ex) { Note.Text = ex.Message; return false; }
    }
    internal enum AddResult { Done, Replaced, Refused }
    AddResult AddTyped() => AddTyped(out _);
    AddResult AddTyped(out string typed)
    {
        typed = PathInput.Text;
        var result = AddFolders([typed]);
        if (result == AddResult.Refused) SelectPath(); else PathInput.Clear();
        return result;
    }
    void SelectPath() { PathInput.Focus(); PathInput.SelectAll(); }

    // The scan leaves out a folder below another selected one. The list must not show a folder that will not be scanned on its own, so
    // such a folder is not added, and it leaves the list when a folder that covers it is added. The note says so in both cases.
    internal AddResult AddFolders(string[] paths)
    {
        var added = new List<string>(); var refused = new List<(string Path, string Root, string? Excluded)>();
        foreach (string path in paths.Select(path => path.Trim().Trim('"')).Where(path => path.Length > 0))
        {
            if (ActiveList.Items.Cast<string>().Any(item => Same(item, path))) continue;
            if (!editingExclusions)
            {
                string? parent = Paths.FirstOrDefault(root => Below(path, root));
                string[] covered = Paths.Where(root => Below(root, path)).ToArray();
                // A path that the scan would refuse covers nothing. It is added as it is, and accepting the scope says what is wrong with it.
                if ((parent != null || covered.Length > 0) && IsUsable(path))
                {
                    if (parent != null) { refused.Add((path, parent, Exclusions.FirstOrDefault(item => Same(path, item) || Below(path, item)))); continue; }
                    foreach (string root in covered) IncludedList.Items.Remove(root);
                    added.Add(L.F("{0} eklendi; kapsadığı {1} klasör listeden çıkarıldı.", path, covered.Length));
                }
            }
            ActiveList.Items.Add(path);
        }
        ShowScopeNote();
        if (added.Count + refused.Count > 0) Note.Text = string.Join("\n", added.Concat(paths.Length == 1 ? refused.Select(Reason) : refused.GroupBy(item => (item.Root, item.Excluded)).Select(Reasons)));
        return refused.Count > 0 ? AddResult.Refused : added.Count > 0 ? AddResult.Replaced : AddResult.Done;
    }
    static string Reason((string Path, string Root, string? Excluded) item) => item.Excluded switch
    {
        null => L.F("{0} bu klasörü zaten kapsıyor. Yalnızca bu klasörü taramak için {0} yolunu listeden çıkarın.", item.Root),
        { } excluded when Same(item.Path, excluded) => L.T("Bu klasör hariç tutulanlarda; taramak için onu hariç tutulanlardan çıkarın."),
        { } excluded => L.F("Bu klasör hariç tutulan {0} içinde; taramak için onu hariç tutulanlardan çıkarın.", excluded)
    };
    static string Reasons(IGrouping<(string Root, string? Excluded), (string Path, string Root, string? Excluded)> group)
    {
        string names = string.Join(", ", group.Select(item => item.Path));
        return group.Key.Excluded is { } excluded
            ? L.F("Eklenmedi: {1}. Hariç tutulanlarda ({0}); taramak için onu hariç tutulanlardan çıkarın.", excluded, names)
            : L.F("Eklenmedi: {1}. {0} bunları zaten kapsıyor; yalnızca bunları taramak için {0} yolunu listeden çıkarın.", group.Key.Root, names);
    }

    // Compared like the scan does it: without regard to case, to a trailing backslash or to the way the path is written.
    static string Spelling(string path) { try { return MultiScan.NormalizeRootPaths([path])[0]; } catch (Exception) { return path; } }
    static bool Same(string a, string b) => Spelling(a).Equals(Spelling(b), StringComparison.OrdinalIgnoreCase);
    static bool Below(string path, string parent) => !Same(path, parent) && ScanExclusions.SameOrBelow(Spelling(path), Spelling(parent));
    bool IsUsable(string path) { try { return normalizeRoots([path]).Length > 0; } catch (Exception) { return false; } }
}
