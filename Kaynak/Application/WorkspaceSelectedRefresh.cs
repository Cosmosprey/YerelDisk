namespace YerelDisk.Presentation;

internal sealed partial class WorkspaceViewModel
{
    readonly IRefreshService refreshService;
    int refreshCacheMiB;
    public Choice[] RefreshCacheChoices { get { EnsureChoices(); return refreshCacheChoices; } }
    public int RefreshCacheMiB
    {
        get => refreshCacheMiB;
        set
        {
            if (disposed || busy || value is not (0 or 64 or 128) || value == refreshCacheMiB) return;
            refreshCacheMiB = value;
            // Advisory metadata only; rows, measurements and provenance survive.
            if (scan?.RefreshIndex is { } retained && (value == 0 || retained.MetadataBytes > RefreshIndexBudget)) scan.RefreshIndex = null;
            NotifyAll();
        }
    }
    long RefreshIndexBudget => (long)refreshCacheMiB << 20;
    public string RefreshCacheHint => refreshCacheMiB == 0
        ? L.T("Varsayılan kapalı. Tam tarama çalışır; ek dosya indeksi tutulmaz. Açmak yalnız bu oturumda geçerlidir.")
        : L.F("En fazla {0} MiB ek dosya indeksi bellekte tutulur; diske kaydedilmez. İşlem sırasında eski/yeni indeks ve çalışma alanı birlikte daha fazla RAM kullanır; bu toplam RAM sınırı değildir. İndeks sığmazsa klasör yenileme özgün kapsamın tamamını ölçebilir. Kapatmak mevcut indeksi bırakır.", refreshCacheMiB);
    public string RefreshCacheStatus => refreshCacheMiB == 0 ? L.T("İndeks kapalı.")
        : scan?.RefreshIndex is { Captured: true } ready ? L.F("İndeks hazır · {0:N0} dosya kaydı ve klasör bilgileri bellekte.", ready.FileCount)
        // Only a verified scan prepares the index; a folder refresh always runs one.
        : singlePass ? (scan?.RefreshIndex?.State == RefreshIndexState.BudgetExceeded ? L.T("Son indeks bütçeye sığmadı.") : L.T("Bu sonuç için hazır indeks yok."))
            + L.T(" Tek geçişli tarama indeks hazırlamaz. Klasör yenileme, tüm kapsamı doğrulamalı olarak ölçer ve indeksi hazırlamayı dener.")
        : scan?.RefreshIndex?.State == RefreshIndexState.BudgetExceeded ? L.T("Son indeks bütçeye sığmadı. Daha yüksek bütçe seçip yeniden ölçebilirsiniz; hızlı yol hazır olana kadar tüm kapsam ölçülür.")
        : L.T("Bu sonuç için hazır indeks yok. Sonraki tarama veya klasör yenilemenin tam kapsam turu indeksi hazırlamayı dener.");
    FolderEntry? RefreshTarget => IsFolderView ? selection is FolderEntry selected && rows.Contains(selected) ? selected : folder : null;
    public bool ShowRefreshTarget => refreshCacheMiB > 0 && RefreshTarget != null;
    public string RefreshActionLabel => ReferenceEquals(RefreshTarget, scan?.Root) && scan != null ? L.T("Tüm kapsamı yenile") : L.T("Klasörü yenile");
    public string RefreshTargetNotice => RefreshTarget is not { } target ? ""
        : L.T("Yenileme hedefi: ") + target.Path + (ReferenceEquals(target, scan?.Root) ? L.T(" · tüm kapsam")
            : ReferenceEquals(target, selection) ? L.T(" · seçili klasör") : L.T(" · açık klasör"));
    public string RefreshDecisionNotice { get; private set; } = "";
    public bool CanRefreshSelected => CanRemeasure && refreshCacheMiB > 0 && RefreshTarget != null;
    public string RefreshSelectionHint => (refreshCacheMiB == 0
        ? L.T("Ayarlar > Klasör yenileme bölümünden bellekte indeks tutmayı açın.")
        : RefreshTarget is not { } target ? L.T("Klasörler görünümünde bir klasör seçin veya açın.")
        : L.T("Yenilenecek klasör: ") + target.Path + L.T("\nSeçim yoksa açık klasör kullanılır. Diğer alanların önceki ölçümü korunur. ")
            + (scan?.RefreshIndex is { Captured: true } ? "" : L.T("İlk kullanım / hazır indeks yok: ") + RefreshCacheStatus + " ")
            + L.T("Kök seçildiğinde veya hızlı yol uygun değilse sonucun özgün kökleri/hariçleriyle tam ölçüm yapılır. İptalde eski sonuç korunur."))
            + (RefreshDecisionNotice.Length == 0 ? "" : L.T("\nSon tamamlanan klasör yenileme: ") + RefreshDecisionNotice);
    internal static string FullRefreshExplanation(RefreshReason reason, RefreshIndexState? previousIndexState, bool previousSinglePass = false) => reason switch
    {
        RefreshReason.WholeScope => L.T("Kök / tüm kapsam hedeflendi; alt klasör seçilmedi."),
        RefreshReason.MissingIndex when previousIndexState == RefreshIndexState.BudgetExceeded => L.T("Önceki indeks bellek bütçesine sığmadı."),
        RefreshReason.MissingIndex when previousSinglePass => L.T("Önceki tarama tek geçişliydi; indeks hazırlanmamıştı."),
        RefreshReason.MissingIndex => L.T("Bu sonuç için kullanılabilir dosya indeksi yok."),
        RefreshReason.IndexMismatch => L.T("Önceki indeks mevcut kapsamla eşleşmiyor."),
        RefreshReason.SelectedUncertain => L.T("Hedef klasörün önceki ölçümü veya konumu doğrulanamadı."),
        RefreshReason.UnsafeEvidence => L.T("Önceki ölçümde hızlı birleştirme için yeterli doğrulanmış bilgi yok."),
        RefreshReason.SharedOutside => L.T("Hedef ile dış alan arasında ortak dosya kimliği bulundu; çift sayımı önlemek için tüm kapsam ölçülüyor."),
        RefreshReason.MetadataBudget => L.T("İndeks veya yenileme çalışma alanı bellek bütçesine sığmadı."),
        RefreshReason.MeasurementHistoryLimit => L.T("Farklı zamanlarda yenilenen alanların kayıt sınırına ulaşıldı; tüm kapsam yeniden ölçülüyor."),
        RefreshReason.IdentityBudget => L.T("Dosya kimliklerini karşılaştırma bütçesi yetmedi."),
        RefreshReason.FreshUnavailable => L.T("Hedefin yeni dosya indeksi kullanılamıyor."),
        RefreshReason.FreshScopeMismatch => L.T("Hedefin yeni ölçümü beklenen kapsamla eşleşmiyor."),
        RefreshReason.SelectedIdentityChanged => L.T("Hedef klasörün kimliği veya konumu değişti."),
        RefreshReason.FreshUncertain => L.T("Hedefin yeni ölçümü hızlı birleştirme için yeterince doğrulanamadı."),
        _ => L.T("Hızlı yenilemenin güvenli birleştirme koşulları sağlanmadı.")
    };
    public bool HasMixedMeasurements => scan?.HasMixedMeasurementTimes == true;
    public string MeasurementNotice => scan == null ? L.T("Henüz ölçüm yok.") : MeasurementProvenance.Summary(scan, MeasurementCompletedAt);
    public string ComparisonHint => HasMixedMeasurements
        ? L.T("Farklı zamanlarda ölçülen alanlar var. Referans / karşılaştırma için Tümünü yeniden ölç ile tüm kapsamı ölçün.")
        : scan?.VerificationSkipped == true
            ? L.T("Bu sonuç tek geçişli (doğrulamasız) taramadan geldi. Referans / karşılaştırma için doğrulamalı tarama yapın.")
            : L.T("Bir taramayı referans olarak saklayın veya önceki ölçümü açıp farkları görün.");
    public Task RefreshSelectedAsync()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (busy) return CurrentScan;
        if (!CanRefreshSelected) return Task.CompletedTask;
        CurrentScan = RunRemeasureAsync(RefreshTarget!);
        return CurrentScan;
    }
}
