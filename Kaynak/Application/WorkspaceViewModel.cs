using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace YerelDisk.Presentation;

internal enum WorkspaceView { Folders, Files, Review, Issues, Settings }
internal enum FolderPresentation { Table, Distribution, Treemap }
// A screen reader reads the choices of a box through ToString.
internal sealed record Choice(string Label, int Value) { public override string ToString() => Label; }
// Personal-note choice: Key is the stable (Turkish source) value stored in the model and compared in code; Label is shown.
internal sealed record FeedbackChoice(string Key, string Label) { public override string ToString() => Label; }

// All scan/filter/sort state belongs here, not in the visual controls. Engine objects
// are reused directly; there is no per-file UI wrapper or per-file notification object.
internal sealed partial class WorkspaceViewModel : INotifyPropertyChanged, IDisposable
{
    readonly IScanService scanService;
    public InventoryController Inventory { get; }
    public event PropertyChangedEventHandler? PropertyChanged;
    ScanResult? scan;
    FolderEntry? folder;
    List<ReviewCandidate> candidates = [];
    UnrecognizedAreas? unrecognizedAreas;
    int reviewCollection;
    readonly Dictionary<int, ViewState> reviewStates = [];
    readonly Dictionary<string, string> feedback = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<WorkspaceView, ViewState> viewStates = [];
    sealed record ViewState(string Search, string SortKey, bool Descending, object? Selection);
    SelectionDetails? details;
    object? preferredSelection;
    internal bool IsPublishingState { get; private set; }
    CancellationTokenSource? scanCancellation, refreshCancellation;
    int scanVersion, refreshVersion;
    WorkspaceView view;
    IReadOnlyList<object> rows = Array.Empty<object>();
    object? selection;
    bool busy, refreshing, disposed;
    // An empty status means "no operation yet"; the idle text is built when read so it follows the language.
    string search = "", status = "", error = "";
    string sortKey = "Size";
    bool descending = true;
    int workers, fileLimit = 100_000, reviewMinimum = 10 * 1024 * 1024, reviewKind;
    bool fullPath, technical, singlePass;
    FolderPresentation presentation;
    public bool IsFolderView => view == WorkspaceView.Folders;
    public bool IsDistribution => IsFolderView && presentation == FolderPresentation.Distribution;
    public bool IsTreemap => IsFolderView && presentation == FolderPresentation.Treemap;
    public bool IsVisualPresentation => IsDistribution || IsTreemap;
    public bool ShowTable => !IsVisualPresentation;
    public bool CanSwitchPresentation => CanSearch && !refreshing && IsFolderView;
    public bool CanUseDistribution => CanSwitchPresentation && IsDistribution;
    public bool CanUseTreemap => CanSwitchPresentation && IsTreemap;
    public SpaceDistribution Distribution { get; private set; } = SpaceDistribution.Empty;
    public TreemapModel Treemap { get; private set; } = TreemapModel.Empty;

    public ObservableCollection<string> Roots { get; } = [];
    public ObservableCollection<string> Exclusions { get; } = [];
    public Choice[] WorkerChoices { get { EnsureChoices(); return workerChoices; } }
    public Choice[] LimitChoices { get { EnsureChoices(); return limitChoices; } }
    public Choice[] MinimumChoices { get { EnsureChoices(); return minimumChoices; } }
    public Choice[] KindChoices { get { EnsureChoices(); return kindChoices; } }
    public Choice[] ReviewCollectionChoices { get { EnsureChoices(); return reviewCollectionChoices; } }
    // Claude 1.31.0 dil: choice lists carry translated labels, so they are rebuilt whenever the language L uses changes.
    // A frozen `{ get; } = [...]` would keep the language of the first window after a TR/EN switch (the model is reused).
    string choicesLanguage = "";
    Choice[] workerChoices = [], limitChoices = [], minimumChoices = [], kindChoices = [], reviewCollectionChoices = [], refreshCacheChoices = [];
    FeedbackChoice[] feedbackChoices = [];
    void EnsureChoices()
    {
        if (choicesLanguage == L.Language) return;
        workerChoices = [new(L.T("Otomatik · önerilen"), 0), new(L.T("1 · tek işçi"), 1), new(L.T("2 işçi"), 2), new(L.T("4 işçi"), 4), new(L.T("6 işçi"), 6), new(L.T("8 işçi"), 8), new(L.T("12 işçi"), 12), new(L.T("16 işçi"), 16)];
        limitChoices = [new(L.T("10.000 dosya"), 10_000), new(L.T("50.000 dosya"), 50_000), new(L.T("100.000 dosya · önerilen"), 100_000), new(L.T("250.000 dosya"), 250_000), new(L.T("500.000 dosya"), 500_000)];
        minimumChoices = [new(L.T("Boyut sınırı yok"), 0), new(L.T("En az 10 MiB"), 10 * 1024 * 1024), new(L.T("En az 100 MiB"), 100 * 1024 * 1024), new(L.T("En az 1 GiB"), 1024 * 1024 * 1024)];
        kindChoices = [new(L.T("Tüm türler"), 0), new(L.T("Önbellek / geçici alan"), 1), new(L.T("Kullanımına bağlı"), 2), new(L.T("Elle silmeyin"), 3)];
        reviewCollectionChoices = [new(L.T("Kural eşleşmeleri"), 0), new(L.T("Diğer büyük alanlar"), 1)];
        refreshCacheChoices = [new(L.T("Kapalı · varsayılan"), 0), new(L.T("64 MiB · düşük indeks bütçesi"), 64), new(L.T("128 MiB · en yüksek indeks bütçesi"), 128)];
        feedbackChoices = [new("Değerlendirilmedi", L.T("Değerlendirilmedi")), new("Faydalı aday", L.T("Faydalı aday")), new("Yanlış eşleşme", L.T("Yanlış eşleşme")), new("Tutacağım", L.T("Tutacağım"))];
        choicesLanguage = L.Language;
    }
    public int ReviewCollection => reviewCollection;
    public bool IsUnrecognized => IsReview && reviewCollection == 1;
    public bool IsKnownReview => IsReview && reviewCollection == 0;
    public FeedbackChoice[] FeedbackChoices { get { EnsureChoices(); return feedbackChoices; } }

    public WorkspaceViewModel() : this(new NativeScanService()) { }
    internal WorkspaceViewModel(IScanService scanService) : this(scanService, new RegistryInventoryProvider()) { }
    internal WorkspaceViewModel(IScanService scanService, IInventoryProvider inventoryProvider, IRefreshService? refreshService = null)
    {
        this.scanService = scanService;
        this.refreshService = refreshService ?? new NativeRefreshService();
        Inventory = new(inventoryProvider);
        Inventory.PropertyChanged += (_, _) => { details = null; Notify(nameof(Details)); Notify(nameof(FullDetails)); Notify(nameof(DetailText)); Notify(nameof(CanRemeasure)); Notify(nameof(RemeasureHint)); Notify(nameof(CanRefreshSelected)); Notify(nameof(CanSwitchLanguage)); Notify(nameof(LanguageHint)); };
        Roots.CollectionChanged += (_, _) => { Notify(nameof(RootsLabel)); StateChanged(); };
        Exclusions.CollectionChanged += (_, _) => Notify(nameof(RootsLabel));
    }
    public WorkspaceView View => view;
    public IReadOnlyList<object> Rows => rows;
    public int RowCount => rows.Count;
    public long MaximumVisibleSize { get; private set; }
    public bool IsBusy => busy;
    public bool IsRefreshing => refreshing;
    // Gemini 1.30.3: expose disposal state for async-void UI handlers returning from navigation.
    internal bool IsDisposed => disposed;
    public bool CanScan => !disposed && !busy && Roots.Count > 0;
    public bool CanStop => busy;
    public bool CanConfigure => !busy;
    public bool CanSearch => !disposed && !busy && scan != null && view != WorkspaceView.Settings;
    public bool CanExport => CanSearch && !refreshing && !exporting && AppliedQuery?.View == view;
    public bool CanUseSelection => CanSearch && !refreshing && scan?.CanUsePath(SelectedPath) == true && selection != null && AppliedQuery?.View == view
        && selection is not FileEntry { Unverified: true } && selection is not FolderEntry { Measurement: MeasurementState.Unknown or MeasurementState.Previous };
    public bool CanGoUp => !disposed && !busy && !refreshing && folder?.Parent is { } parent && scan?.CanUsePath(parent.Path) == true && view == WorkspaceView.Folders;
    public bool IsReview => view == WorkspaceView.Review;
    public bool IsSettings => view == WorkspaceView.Settings;
    public bool IsResults => !IsSettings;
    // A language change builds a new window over the same state, so nothing may be running.
    public bool CanSwitchLanguage => !disposed && !busy && !exporting && !Inventory.IsBusy;
    public string LanguageHint => busy ? L.T("Dil, tarama sürerken değiştirilemez. Tarama bitince veya durdurulunca değiştirebilirsiniz.")
        : exporting ? L.T("Dil, rapor kaydedilirken değiştirilemez. Kayıt bitince değiştirebilirsiniz.")
        : Inventory.IsBusy ? L.T("Dil, uygulama kayıtları okunurken değiştirilemez. Okuma bitince veya durdurulunca değiştirebilirsiniz.")
        : L.T("Arayüz dilini değiştir (Türkçe / English)");
    public bool ShowMetrics => view == WorkspaceView.Files || (view == WorkspaceView.Folders && presentation == FolderPresentation.Table);
    public ScanSummary? Summary { get; private set; }
    public bool ShowSummary => !IsSettings && !busy && Summary != null;
    public bool ShowScopeNotice => !IsSettings && !busy && scan != null && (scan.HasMixedMeasurementTimes || scan.VerificationSkipped || scan.ScopeChanged || scan.Failed || scan.Cancelled || scan.HasUnverified || scan.IssueCount > 0 || scan.UnknownAllocation > 0 || scan.ExcludedPaths.Count > 0);
    public string ScopeNotice => scan == null ? "" : (HasMixedMeasurements ? MeasurementNotice + "\n" : "")
        + (scan.VerificationSkipped ? L.T("Tek geçişli tarama: doğrulama adımı atlandı; tarama sırasında değişen dosyalar yakalanmamış olabilir. ") : "")
        + L.F("{0} · {1:N0} uyarı · {2:N0} doğrulanamayan konum · {3:N0} eksik alan / akış ölçümü. ", ResultStatus(scan, nameSinglePass: false), scan.IssueCount, scan.UnverifiedPaths.Count, scan.UnknownAllocation)
        + (scan.ExcludedPaths.Count > 0 ? L.F("{0:N0} yol bilerek hariç tutuldu; toplamlar bu alanları içermez. Hariç tutulan yollar F6 ve CSV'de listelenir. ", scan.ExcludedPaths.Count) : "")
        + L.T("Ölçüm uyarıları Uyarılar görünümünde ve F6 içindedir.");
    public bool HasRows => rows.Count > 0;
    public string CompactScopeNotice => scan == null ? "" : (HasMixedMeasurements ? L.T("Karma ölçüm · Dış alanlar önceki ölçüm; referans için tümünü yeniden ölçün. ") : "")
        + (scan.VerificationSkipped ? L.T("Tek geçişli · doğrulama atlandı. ") : "")
        + L.F("Ölçüm: {0:N0} uyarı · {1:N0} doğrulanamayan · {2:N0} eksik alan/akış · {3:N0} hariç yol. Ayrıntı: F6 / Uyarılar.", scan.IssueCount, scan.UnverifiedPaths.Count, scan.UnknownAllocation, scan.ExcludedPaths.Count);
    public bool IsEmpty => rows.Count == 0;
    public bool HasError => error.Length > 0;
    public string Error => error;
    // Claude 1.31.0 (language pilot): Turkish text is the catalog key (see Core/Localization.cs).
    public string RootsLabel => (Roots.Count switch { 0 => L.T("Henüz bir konum seçilmedi"), 1 => Roots[0], _ => L.F("{0} klasör seçildi · listeyi düzenleyebilirsiniz", Roots.Count) })
        + (Exclusions.Count > 0 ? L.P(Exclusions.Count, " · sonraki taramada {0} hariç tutma") : "");
    public string Title => view switch { WorkspaceView.Folders => L.T("Alan nerede kullanılıyor?"), WorkspaceView.Files => L.T("En büyük dosyalar"), WorkspaceView.Review when IsUnrecognized => L.T("Diğer büyük alanlar"), WorkspaceView.Review => L.T("İnceleme adayları"), WorkspaceView.Issues => L.T("Tarama uyarıları"), _ => L.T("Kullanımınıza göre ayarlayın") };
    public string Subtitle => view switch { WorkspaceView.Folders => L.T("Klasörleri boyutlarına göre keşfedin. Alt klasöre girmek için çift tıklayın."), WorkspaceView.Files => L.T("Listede tutulan dosyaları inceleyin; konumunu açarak kendiniz değerlendirin."), WorkspaceView.Review when IsUnrecognized => L.T("DENEYSEL · ") + UnrecognizedAreas.Notice, WorkspaceView.Review => L.T("DENEYSEL · Amaç, ilişki ipuçları ve kaldırma etkisi. Güncel kullanım incelenmedi; gereksizlik kanıtı değildir."), WorkspaceView.Issues => L.T("Atlanan konumlar ve ölçüm sorunları; toplamlar eksik olabilir."), _ => L.T("Ayarlar bu oturumda tutulur. Tarama tercihleri bir sonraki taramaya uygulanır.") };
    public string LogicalSize { get; private set; } = "—";
    public string AllocatedSize { get; private set; } = "—";
    public string FileCount { get; private set; } = "—";
    public string Status => status.Length == 0 ? L.T("Bir veya birkaç klasör seçerek başlayın.") : status;
    public string ScanActionLabel => L.T("Yeni tam tarama");
    public string ScanActionHint => L.T("Taranacak konumlar bölümündeki kökleri ve hariç yolları kullanarak baştan tam tarama başlatır; yalnız doğrulama yapmaz. Mevcut sonuç tarama başlarken kaldırılır. Eski sonucu yeni ölçüm hazır olana kadar korumak için Tümünü yeniden ölç kullanın.");
    public string FolderPath => view == WorkspaceView.Folders ? folder?.Path ?? L.T("Taranan konum") : scan == null ? L.T("Henüz tarama yok") : L.F("{0} kök · {1:N0} uyarı · {2:N0} eksik ölçüm", scan.RootPaths.Count, scan.IssueCount, scan.UnknownAllocation);
    public string AppliedSearch { get; private set; } = "";
    internal ViewQuery? AppliedQuery { get; private set; }
    internal QueryFilterCounts? AppliedCounts { get; private set; }
    public bool HasReviewFilters => IsReview && scan != null && (search.Trim().Length > 0 || reviewMinimum > 0 || (IsKnownReview && reviewKind != 0));
    public bool CanClearReviewFilters => HasReviewFilters && CanSearch;
    public string SortDescription => AppliedQuery?.SortDescription ?? L.T("Varsayılan görünüm");
    public string ListCaption => refreshing ? L.T("Liste hazırlanıyor…") : (IsReview && AppliedQuery?.View == view && AppliedQuery.Unrecognized == IsUnrecognized && AppliedCounts is { } counts
        ? L.F("{0:N0} / {1:N0} kayıt · {2:N0} filtrelendi", rows.Count, counts.Available, counts.Hidden) : L.F("{0:N0} kayıt", rows.Count))
        + (IsUnrecognized ? L.T(" · Ayrık alt ağaçlar; doğrudan dosyalar için Büyük dosyalar") : "") + (view == WorkspaceView.Files && scan != null ? L.F(" · listede en fazla {0:N0}; toplamlar tüm taranan dosyaları içerir", scan.RetainedFileLimit) : "");
    public string ListCaptionDetail => ListCaption + (IsReview && AppliedCounts is { } counts
        ? L.F("\nFiltre nedenleri: boyut {0:N0} · tür {1:N0} · arama {2:N0}. Sıra boyut, tür, aramadır; her kayıt bir kez sayılır. Sayılar bu listeye aittir, tüm diskin dosya / klasör toplamı değildir.", counts.BySize, counts.ByKind, counts.BySearch) : "");
    public string EmptyMessage => busy ? L.T("Dosya içerikleri açılmadan bilgiler taranıyor…") : scan == null ? L.T("Alan kullanımını görmek için üstten klasör seçin ve taramayı başlatın.")
        : scan.ScopeChanged && !scan.RootPaths.Any(scan.CanUsePath) && IsReview ? L.T("Kapsam değiştiği için adaylar gizlendi. Yeniden tarayın.")
        : IsReview && (scan.Root.Measurement is MeasurementState.Unknown or MeasurementState.Previous || !scan.RootPaths.Any(scan.CanUsePath)) ? L.T("Bu sonuçta doğrulanmış ölçüm yok; inceleme adayları gösterilemiyor. Uyarıları kontrol edip yeniden tarayın.")
        : search.Length > 0 || (IsKnownReview && candidates.Count > 0) || (IsUnrecognized && unrecognizedAreas?.Folders.Count > 0) ? L.T("Bu filtrelere uyan kayıt bulunamadı. Aramayı ve filtreleri kontrol edin.")
        : IsUnrecognized ? L.T("Bu filtrelerle listelenebilen başka alt ağaç yok. Köklerin / bölünen klasörlerin doğrudan dosyalarını Büyük dosyalar görünümünde inceleyin. Ölçülemeyen alanlar boş sayılmaz.") : IsReview ? L.T("Bu kapsamda kural eşleşmesi bulunamadı. Bu, gereksiz dosya olmadığı anlamına gelmez. Uyarılar ve tarama sınırları geçerlidir.")
        : L.T("Bu görünümde gösterilecek kayıt yok. Uyarılar ve tarama kapsamını da kontrol edin.");

    public string Search { get => search; set { if (!remeasuring && Set(ref search, value)) { Notify(nameof(EmptyMessage)); FiltersChanged(); } } }
    public int Workers { get => workers; set { if (Set(ref workers, value)) Notify(nameof(WorkerHint)); } }
    public bool SinglePass { get => singlePass; set { if (!disposed && !busy && Set(ref singlePass, value)) { Notify(nameof(SinglePassHint)); Notify(nameof(RefreshCacheStatus)); Notify(nameof(RefreshSelectionHint)); Notify(nameof(RemeasureHint)); } } }
    public string SinglePassHint => singlePass
        ? L.T("Doğrulama adımı atlanır; ilk tarama bitince sonuç hemen gösterilir. Tarama sırasında değişen dosyalar yeniden ölçülmez; referans karşılaştırması ve hızlı klasör yenileme için doğrulamalı tarama gerekir. Yalnız bu oturumda geçerlidir.")
        : L.T("Varsayılan: doğrulamalı tarama. İlk taramadan sonra klasörler yeniden kontrol edilir ve tarama sırasında değişen alanlar hedefli olarak tekrar ölçülür.");
    public int FileLimit { get => fileLimit; set { if (!Set(ref fileLimit, value)) return; Notify(nameof(LimitHint)); Notify(nameof(RefreshCacheStatus)); Notify(nameof(RefreshSelectionHint)); } }
    public bool FullFolderPath { get => fullPath; set { if (!remeasuring) Set(ref fullPath, value); } }
    public bool TechnicalColumns { get => technical; set => Set(ref technical, value); }
    public int ReviewMinimum { get => reviewMinimum; set { if (!remeasuring && Set(ref reviewMinimum, value)) FiltersChanged(); } }
    public int ReviewKindFilter { get => reviewKind; set { if (!remeasuring && Set(ref reviewKind, value)) FiltersChanged(); } }
    void FiltersChanged() { Notify(nameof(HasReviewFilters)); Notify(nameof(CanClearReviewFilters)); }
    public string WorkerHint => workers switch
    {
        0 => L.T("Önerilen başlangıç. SSD'de işlemciye göre en fazla 8 işçi; dönen veya türü belirlenemeyen diskte tek işçi kullanılır."),
        1 => L.T("Düşük CPU yükü ve hız karşılaştırması için. Çok klasörlü SSD taramalarında daha uzun sürebilir."),
        2 => L.T("Düşük paralellik. Diğer işler için kaynak bırakmak istediğinizde deneyebilirsiniz."),
        4 or 6 => L.T("SSD/NVMe için dengeli bir deneme seçimi. 4 ve 6 işçiyi aynı klasör ve liste sınırıyla karşılaştırın; hız ağacın yapısına bağlıdır."),
        8 => L.T("Daha yüksek paralellik CPU yükünü artırabilir; 4–6 işçiye göre ek hız sınırlı olabilir."),
        _ => L.T("Yüksek işçi sayısı ek CPU ve iş parçacığı yükü getirir. Otomatik veya 4–6 işçiden hızlı olması garanti değildir; karşılaştırma için kullanın.")
    };
    public string LimitHint => (fileLimit <= 50_000 ? L.T("Sonuç listesinde daha düşük bellek tüketimi. Yalnız en büyük dosyalar listede tutulur; diğer dosyalar toplamda sayılır fakat bu listede aranamaz.")
        : fileLimit == 100_000 ? L.T("Önerilen denge. Bu sınır taranacak dosya sayısını değil, listede tutulacak en büyük dosya sayısını belirler.")
        : L.T("Daha kapsamlı liste daha fazla bellek ve arama/sıralama zamanı gerektirebilir. Yalnız daha küçük liste yetmiyorsa artırın; toplam ölçüm değişmez."))
        + L.T(" Tarama sırasında hedefli doğrulama için tüm dosyaların kısa metadata kayıtları geçici olarak bellekte tutulur; bu sınır sonuç listesine uygulanır.");

    public object? SelectedRow { get => selection; set { if (!remeasuring && Set(ref selection, value)) SelectionChanged(); } }
    public string SelectionTitle => selection switch { FolderEntry f => f.Name, FileEntry f => f.Name, ReviewCandidate c => Path.GetFileName(c.Path.TrimEnd('\\')), ScanIssue => L.T("Tarama uyarısı"), _ => L.T("Bir kayıt seçin") };
    public string? SelectedPath => selection switch { FolderEntry f => f.Path, FileEntry f => f.Path, ReviewCandidate c => c.Path, ScanIssue i => i.Path, _ => null };
    // Claude 1.31.0 dil: the model stores and returns the stable Turkish key ("Değerlendirilmedi" / "Faydalı aday" / "Yanlış eşleşme" /
    // "Tutacağım"); the visible text comes from FeedbackChoices[].Label and L.T(key), so a TR/EN switch never empties or freezes the ComboBox.
    public string Feedback
    {
        get => selection is ReviewCandidate c ? feedback.GetValueOrDefault(c.Path, "Değerlendirilmedi") : "Değerlendirilmedi";
        set { if (!remeasuring && selection is ReviewCandidate c && value is "Değerlendirilmedi" or "Faydalı aday" or "Yanlış eşleşme" or "Tutacağım") { feedback[c.Path] = value; SelectionChanged(); } }
    }
    internal string FeedbackFor(ReviewCandidate candidate) => L.T(feedback.GetValueOrDefault(candidate.Path, "Değerlendirilmedi"));
    public SelectionDetails Details => details ??= Inventory.Enrich(MeasurementProvenance.Enrich(SelectionDetails.Create(scan, selection, IsReview, L.T(Feedback), ScopeText, IsUnrecognized), scan, selection, MeasurementCompletedAt), selection, IsReview);
    public string DetailText => Details.PlainText;
    public string FullDetails => Details.FullText;
    public string ScopeText => scan == null ? L.T("Henüz tarama yok.") : L.F("{0} · {1} kök · {2:N0} uyarı · {3:N0} doğrulanamayan konum · {4:N0} hedefli yeniden ölçüm · {5:N0} klasör yenilendi · {6:N0} öğede alan / akış ölçümü eksik · {7:N0} ek hard link adı tekrar sayılmadı.", ResultStatus(scan), scan.RootPaths.Count, scan.IssueCount, scan.UnverifiedPaths.Count, scan.RetryCount, scan.RefreshedFolders, scan.UnknownAllocation, scan.HardLinkAliases)
        + (scan.ExcludedPaths.Count > 0 ? L.F(" {0} yol bilerek hariç tutuldu; toplamlar bunları içermez.\nHariç tutulan yollar (varlıkları / boyutları ölçülmedi):\n", scan.ExcludedPaths.Count) + string.Join("\n", scan.ExcludedPaths) : "")
        + (scan.HasMixedMeasurementTimes ? "\n" + MeasurementNotice + L.T("\nÖnceki tam kapsam zamanı: ") + MeasurementCompletedAt.ToLocalTime().ToString("g")
            + L.T("\nAlan yenilemeleri:\n") + string.Join("\n", scan.RefreshedAreas.Select(area => area.Path + " · " + area.MeasuredAt.ToLocalTime().ToString("g"))) : "")
        + "\n" + ReviewText.Limits;
    internal ScanResult? Scan => scan;
    internal FolderEntry? PopulationTarget => IsFolderView ? selection as FolderEntry ?? folder : null;
    public bool CanAnalyzePopulation => CanSearch && !refreshing && PopulationTarget != null;
    public string PopulationActionHint => PopulationTarget is { } target ? L.T("Dosya sayısı ve uzantı özeti · ") + target.Path : L.T("Klasör görünümünde bir tarama yapın.");
    internal DateTimeOffset MeasurementCompletedAt { get; private set; }
    public bool CanCompareMeasurements => !busy && scan != null && FolderMeasurements.CanCapture(scan);
    internal Task CurrentScan { get; private set; } = Task.CompletedTask;
    internal string SortKey => sortKey;
    internal bool SortDescending => descending;
    internal string[] NormalizeRoots(IEnumerable<string> paths) => scanService.NormalizeRoots(paths);

    public async Task SetViewAsync(WorkspaceView next)
    {
        if (remeasuring || disposed) return;
        if (view != next)
        {
            viewStates[view] = new(search, sortKey, descending, selection);
            view = next;
            var saved = viewStates.GetValueOrDefault(next);
            search = saved?.Search ?? "";
            sortKey = saved?.SortKey ?? (next == WorkspaceView.Issues ? "Path" : "Size");
            descending = saved?.Descending ?? next != WorkspaceView.Issues;
            preferredSelection = saved?.Selection;
            selection = null; rows = Array.Empty<object>(); AppliedQuery = null; AppliedCounts = null; AppliedSearch = "";
            NotifyAll();
        }
        await RefreshAsync();
    }

    public Task ScanAsync()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (busy) return CurrentScan;
        CurrentScan = RunScanAsync();
        return CurrentScan;
    }

    async Task RunScanAsync()
    {
        string[] roots, excluded;
        try
        {
            roots = scanService.PrepareRootsForScan(Roots.ToArray());
            if (roots.Length == 0) throw new ArgumentException(L.T("Önce klasör seçin."));
            excluded = ScanExclusions.Create(roots, Exclusions.ToArray()).Paths.ToArray();
        }
        catch (Exception ex) { ShowError(ex.Message); return; }
        CancelRefresh();
        Inventory.Bind(null);
        var source = new CancellationTokenSource();
        scanCancellation = source;
        int version = ++scanVersion, count = workers, limit = fileLimit;
        long indexBudget = RefreshIndexBudget;
        bool verify = !singlePass;
        busy = true; error = ""; savedReport = null; scan = null; Summary = null; Distribution = SpaceDistribution.Empty; Treemap = TreemapModel.Empty; folder = null; candidates = []; unrecognizedAreas = null; feedback.Clear(); viewStates.Clear(); reviewStates.Clear(); preferredSelection = null; rows = Array.Empty<object>(); selection = null;
        if (view == WorkspaceView.Settings) view = WorkspaceView.Folders;
        sortKey = view == WorkspaceView.Issues ? "Path" : "Size";
        descending = view != WorkspaceView.Issues;
        search = ""; AppliedSearch = ""; AppliedQuery = null; AppliedCounts = null; LogicalSize = AllocatedSize = FileCount = "—";
        RefreshDecisionNotice = "";
        status = L.T("Dosya bilgileri taranıyor…");
        NotifyAll();
        var progress = new Progress<ScanProgress>(p =>
        {
            if (!busy || version != scanVersion) return;
            LogicalSize = PresentationText.Size(p.Bytes); FileCount = p.Files.ToString("N0");
            status = L.F("{0} · {1} toplam · {2:N0} klasör · {3:N0} uyarı · {4}", ScanSummary.PhaseName(p.Phase), ScanSummary.Duration(p.Elapsed), p.Folders, p.Issues, p.Current);
            Notify(nameof(LogicalSize)); Notify(nameof(FileCount)); Notify(nameof(Status));
        });
        try
        {
            var completed = await scanService.ScanAsync(new ScanRequest(roots, count, limit, excluded, indexBudget, verify), progress, source.Token);
            if (disposed || version != scanVersion) return;
            ApplyOutcome(completed);
        }
        catch (Exception ex) { if (!disposed) { ShowError(ex.Message); status = L.T("Tarama tamamlanamadı. Ayrıntıyı kontrol edin."); } }
        finally { busy = false; scanCancellation = null; source.Dispose(); if (!disposed) NotifyAll(); }
        await RefreshAsync();
    }

    public void CancelScan() => scanCancellation?.Cancel();
    // Counted, because a second attempt can fail with the same text and is news all the same.
    internal int ErrorsShown { get; private set; }
    public void ShowError(string message) { error = message; ErrorsShown++; Notify(nameof(Error)); Notify(nameof(HasError)); }
    public void ClearError() { error = ""; Notify(nameof(Error)); Notify(nameof(HasError)); }
    public async Task GoUpAsync() { if (CanGoUp) await BrowseAsync(folder!.Parent!, leaving: folder); }
    internal async Task<bool> InspectComparisonFolderAsync(ScanResult expectedScan, string path)
    {
        if (disposed || busy || !ReferenceEquals(scan, expectedScan)
            || ComparisonInspection.FindMeasuredFolder(expectedScan, path) is not { } target) return false;
        // A navigation request supersedes a pending search/filter publication.
        CancelRefresh();
        viewStates[view] = new(search, sortKey, descending, selection);
        view = WorkspaceView.Folders; presentation = FolderPresentation.Table;
        sortKey = "Size"; descending = true;
        ClearError();
        await BrowseAsync(target);
        return !disposed && !busy && view == WorkspaceView.Folders
            && ReferenceEquals(scan, expectedScan) && ReferenceEquals(folder, target);
    }
    public async Task EnterAsync(FolderEntry target)
    {
        if (!disposed && !busy && !refreshing && (view == WorkspaceView.Folders || IsUnrecognized) && scan?.CanUsePath(target.Path) == true
            && target.Measurement is not (MeasurementState.Unknown or MeasurementState.Previous)
            && rows.Any(item => ReferenceEquals(item, target)))
        {
            if (IsUnrecognized)
            {
                viewStates[view] = new(search, sortKey, descending, target);
                view = WorkspaceView.Folders; sortKey = "Size"; descending = true;
            }
            await BrowseAsync(target);
        }
    }
    public async Task SetReviewCollectionAsync(int next)
    {
        if (!IsReview || next is not (0 or 1) || next == reviewCollection || busy || disposed) return;
        reviewStates[reviewCollection] = new(search, sortKey, descending, selection);
        reviewCollection = next;
        var saved = reviewStates.GetValueOrDefault(next);
        search = saved?.Search ?? ""; sortKey = saved?.SortKey ?? "Size"; descending = saved?.Descending ?? true;
        preferredSelection = saved?.Selection; selection = null; rows = Array.Empty<object>(); AppliedQuery = null; AppliedCounts = null; AppliedSearch = "";
        NotifyAll(); await RefreshAsync();
    }
    public async Task ClearReviewFiltersAsync()
    {
        if (!CanClearReviewFilters) return;
        search = ""; reviewMinimum = 0; if (IsKnownReview) reviewKind = 0;
        preferredSelection = selection; selection = null; rows = Array.Empty<object>(); AppliedQuery = null; AppliedCounts = null; AppliedSearch = "";
        NotifyAll(); await RefreshAsync();
    }
    // leaving: the folder that was open, to be selected in its parent. A folder that is entered starts without a selection, so that
    // "Refresh folder" and "File structure" mean the open folder and not its first subfolder.
    async Task BrowseAsync(FolderEntry target, FolderEntry? leaving = null)
    {
        folder = target; selection = null; preferredSelection = leaving; Distribution = SpaceDistribution.Empty; Treemap = TreemapModel.Empty; search = ""; rows = Array.Empty<object>(); AppliedQuery = null; AppliedCounts = null; AppliedSearch = "";
        NotifyAll(); await RefreshAsync();
    }
    public Task SortAsync(string key)
    {
        if (remeasuring || disposed) return Task.CompletedTask;
        descending = sortKey == key ? !descending : key is "Size" or "Allocated" or "Modified";
        sortKey = key;
        return RefreshAsync();
    }
    public Task SetDistributionModeAsync(bool enabled)
        => SetFolderPresentationAsync(enabled ? FolderPresentation.Distribution : FolderPresentation.Table);
    public Task SetFolderPresentationAsync(FolderPresentation mode)
    {
        if (!CanSwitchPresentation || presentation == mode) return Task.CompletedTask;
        presentation = mode;
        Notify(nameof(IsDistribution)); Notify(nameof(IsTreemap)); Notify(nameof(IsVisualPresentation));
        Notify(nameof(ShowTable)); Notify(nameof(ShowMetrics));
        return RefreshAsync();
    }
    public void SelectDistributionSegment(DistributionSegment segment)
    {
        if (CanUseDistribution && Distribution.Segments.Contains(segment) && segment.Folder is { } target
            && rows.Any(row => ReferenceEquals(row, target))) SelectedRow = target;
    }
    public void SelectTreemapSegment(DistributionSegment segment)
    {
        if (CanUseTreemap && Treemap.Segments.Contains(segment) && segment.Folder is { } target
            && rows.Any(row => ReferenceEquals(row, target))) SelectedRow = target;
    }

    public async Task RefreshAsync(bool debounce = false)
    {
        CancelRefresh();
        if (busy || disposed) return;
        var result = scan;
        if (result == null || view == WorkspaceView.Settings) { rows = Array.Empty<object>(); selection = null; Distribution = SpaceDistribution.Empty; Treemap = TreemapModel.Empty; NotifyAll(); return; }
        var source = new CancellationTokenSource(); refreshCancellation = source;
        var token = source.Token;
        int version = refreshVersion;
        var query = new ViewQuery(view, folder, search.Trim(), fullPath, reviewMinimum, reviewKind, sortKey, descending, IsUnrecognized);
        var sourceCandidates = candidates;
        var sourceAreas = unrecognizedAreas;
        refreshing = true; StateChanged();
        try
        {
            if (debounce) await Task.Delay(200, token);
            bool chart = IsDistribution, map = IsTreemap;
            var prepared = await Task.Run(() =>
            {
                var filtered = ResultQuery.Execute(result, sourceCandidates, query, token, sourceAreas);
                var distribution = chart && query.Folder != null
                    ? SpaceDistribution.Create(result, query.Folder, filtered.Rows, query.Search.Length > 0, token) : SpaceDistribution.Empty;
                var treemap = map && query.Folder != null
                    ? TreemapModel.Create(result, query.Folder, filtered.Rows, query.Search.Length > 0, token) : TreemapModel.Empty;
                return (Filtered: filtered, Distribution: distribution, Treemap: treemap);
            }, token);
            if (token.IsCancellationRequested || version != refreshVersion || !ReferenceEquals(scan, result)) return;
            var filtered = prepared.Filtered;
            if (filtered.Areas != null) unrecognizedAreas = filtered.Areas;
            Distribution = prepared.Distribution;
            Treemap = prepared.Treemap;
            object? current = selection ?? preferredSelection;
            rows = filtered.Rows; MaximumVisibleSize = filtered.Maximum; selection = current != null && filtered.Rows.Contains(current) ? current : null;
            preferredSelection = null;
            AppliedSearch = filtered.Query.Search; AppliedQuery = filtered.Query; AppliedCounts = filtered.Counts;
            NotifyAll();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { if (version == refreshVersion) ShowError(ex.Message); }
        finally { if (ReferenceEquals(refreshCancellation, source)) { refreshCancellation = null; refreshing = false; StateChanged(); } source.Dispose(); }
    }

    void CancelRefresh() { refreshVersion++; var old = refreshCancellation; refreshCancellation = null; old?.Cancel(); refreshing = false; }
    void SelectionChanged() { details = null; Notify(nameof(Details)); Notify(nameof(SelectionTitle)); Notify(nameof(SelectedPath)); Notify(nameof(DetailText)); Notify(nameof(FullDetails)); Notify(nameof(Feedback)); StateChanged(); }
    void StateChanged()
    {
        foreach (string name in new[] { nameof(IsBusy), nameof(IsRemeasuring), nameof(IsRefreshing), nameof(CanRemeasure), nameof(RemeasureHint), nameof(CanRefreshSelected), nameof(RefreshSelectionHint), nameof(RefreshActionLabel), nameof(RefreshTargetNotice), nameof(ShowRefreshTarget), nameof(CanCompareMeasurements), nameof(ComparisonHint), nameof(CanScan), nameof(CanStop), nameof(CanSwitchLanguage), nameof(LanguageHint), nameof(CanConfigure), nameof(CanSearch), nameof(CanExport), nameof(CanUseSelection), nameof(CanGoUp), nameof(ListCaption), nameof(ListCaptionDetail), nameof(HasReviewFilters), nameof(CanClearReviewFilters), nameof(EmptyMessage), nameof(CanSwitchPresentation), nameof(CanUseDistribution), nameof(CanUseTreemap), nameof(CanAnalyzePopulation), nameof(PopulationActionHint) }) Notify(name);
    }
    // Claude 1.31.0 (language pilot): rebuild every computed text in the language L now uses.
    // Gemini 1.32.0 (audit): also rebuild live Summary, metric labels, Distribution and Treemap so TR/EN switch leaves no stale language.
    internal void LanguageChanged()
    {
        if (disposed) return;
        if (scan != null)
        {
            Summary = ScanSummary.Create(scan);
            LogicalSize = scan.Root.Measurement == MeasurementState.Unknown ? L.T("Bilinmiyor") : PresentationText.Size(scan.Root.LogicalBytes);
            AllocatedSize = scan.Root.Measurement == MeasurementState.Unknown ? L.T("Bilinmiyor") : PresentationText.Size(scan.Root.AllocatedBytes);
            FileCount = scan.Root.Measurement == MeasurementState.Unknown ? L.T("Bilinmiyor") : scan.Root.FileCount.ToString("N0");
            if (folder != null && IsDistribution)
                Distribution = SpaceDistribution.Create(scan, folder, rows, AppliedSearch.Length > 0, CancellationToken.None);
            else if (Distribution.Segments.Count == 0 && Distribution.Notice.Length == 0)
                Distribution = SpaceDistribution.Empty;
            if (folder != null && IsTreemap)
                Treemap = TreemapModel.Create(scan, folder, rows, AppliedSearch.Length > 0, CancellationToken.None);
            else if (Treemap.Segments.Count == 0 && Treemap.Notice.Length == 0)
                Treemap = TreemapModel.Empty;
        }
        else
        {
            if (Distribution.Segments.Count == 0 && Distribution.Notice.Length == 0) Distribution = SpaceDistribution.Empty;
            if (Treemap.Segments.Count == 0 && Treemap.Notice.Length == 0) Treemap = TreemapModel.Empty;
        }
        NotifyAll();
    }
    void NotifyAll()
    {
        details = null; bool previous = IsPublishingState; IsPublishingState = true;
        try { PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null)); }
        finally { IsPublishingState = previous; }
    }
    void Notify([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null) { if (EqualityComparer<T>.Default.Equals(field, value)) return false; field = value; Notify(name); return true; }
    // nameSinglePass: off where the skipped verification is explained right beside the status.
    internal static string ResultStatus(ScanResult s, bool nameSinglePass = true) => s.ScopeChanged ? L.T("Kapsam değişti · kısmi sonuç") : s.Cancelled ? L.T("Durduruldu · kısmi sonuç")
        : s.NeedsRetry && !s.ChangesLocated ? L.T("Kararlı ölçüm alınamadı · son ölçüm · kısmi sonuç") : s.Failed ? L.T("Ölçülemeyen kök var · kısmi sonuç")
        : s.NeedsRetry ? L.F("Tamamlandı · {0:N0} klasör tarama sırasında değişmeye devam etti · kısmi sonuç", s.ChangingFolders.Count)
        : s.HasUnverified ? s.VerificationSkipped && nameSinglePass ? L.T("Tek geçişli · doğrulama atlandı · doğrulanamayan alanlar var · kısmi sonuç") : L.T("Tamamlandı · doğrulanamayan alanlar var · kısmi sonuç")
        : s.VerificationSkipped && nameSinglePass ? s.IssueCount > 0 || s.UnknownAllocation > 0 ? L.T("Tek geçişli · doğrulama atlandı · ölçüm uyarıları var")
            : s.ExcludedPaths.Count > 0 ? L.T("Tek geçişli · doğrulama atlandı · hariç tutulan alanlar var") : L.T("Tek geçişli · doğrulama atlandı")
        : s.IssueCount > 0 || s.UnknownAllocation > 0 ? L.T("Tamamlandı · ölçüm uyarıları var")
        : s.RetryCount > 0 ? L.T("Yeniden doğrulanarak tamamlandı") : s.ExcludedPaths.Count > 0 ? L.T("Tamamlandı · hariç tutulan alanlar var") : L.T("Tamamlandı · atlanan alanlar olabilir");
    void ApplyOutcome(ScanOutcome outcome)
    {
        scan = outcome.Scan; folder = scan.Root; candidates = outcome.Candidates; selection = null;
        MeasurementCompletedAt = DateTimeOffset.UtcNow;
        Inventory.Bind(scan);
        var result = outcome.Scan;
        Summary = ScanSummary.Create(result);
        LogicalSize = result.Root.Measurement == MeasurementState.Unknown ? L.T("Bilinmiyor") : PresentationText.Size(result.Root.LogicalBytes);
        AllocatedSize = result.Root.Measurement == MeasurementState.Unknown ? L.T("Bilinmiyor") : PresentationText.Size(result.Root.AllocatedBytes);
        FileCount = result.Root.Measurement == MeasurementState.Unknown ? L.T("Bilinmiyor") : result.Root.FileCount.ToString("N0");
        status = L.F("{0} · {1:N2} sn · {2:N0} klasör · {3:N0} uyarı · {4} hedefli yeniden ölçüm · {5:N0} klasör yenilendi · {6} işçi", ResultStatus(result), result.Elapsed.TotalSeconds, result.Folders, result.IssueCount, result.RetryCount, result.RefreshedFolders, result.Workers);
    }
    public void Dispose() { if (disposed) return; disposed = true; scanVersion++; scanCancellation?.Cancel(); CancelRefresh(); Inventory.Dispose(); }
}

