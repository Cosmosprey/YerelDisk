namespace YerelDisk;

// Tells for a finished scan whether refreshing a single folder can be fast, and otherwise why not.
internal static class RefreshOutlook
{
    internal const int LowBudgetMiB = 64, HighBudgetMiB = 128;

    // Every reason, not only the first one: the next would otherwise show up after the user had already scanned again.
    internal static List<string> Obstacles(ScanResult scan, int budgetMiB, int fileLimit)
    {
        var list = new List<string>();
        if (scan.RefreshNeed is { } need)
        {
            if (need.IndexBytes > Bytes(HighBudgetMiB)) list.Add(L.F("İndeks en yüksek ayar olan {0} MiB'a sığmıyor.", HighBudgetMiB));
            else if (budgetMiB != 0 && need.IndexBytes > Bytes(budgetMiB)) list.Add(L.F("İndeks seçili {0} MiB'a sığmıyor; {1} MiB seçip yeniden tarayın.", budgetMiB, HighBudgetMiB));
            // A larger index than the highest setting always needs more working memory as well; naming both would be one reason twice.
            else if (Scratch(fileLimit) > RefreshRebuild.DefaultScratchBudget)
                list.Add(L.F("Birleştirme en az {0} çalışma belleği ister; sınır {1}.", PresentationText.Size(Scratch(fileLimit)), PresentationText.Size(RefreshRebuild.DefaultScratchBudget))
                    + (Scratch(10_000) <= RefreshRebuild.DefaultScratchBudget ? L.T(" Daha düşük bir dosya listesi sınırı bunu azaltır.") : ""));
            long Scratch(int limit) => RefreshRebuild.MinimumScratch(need.Files, need.Folders, limit, need.LongestFolderPath);
        }
        if (scan.ScopeChanged) list.Add(L.T("Kapsam tarama sırasında değişti."));
        if (scan.Cancelled) list.Add(L.T("Tarama yarıda durduruldu."));
        if (scan.Failed) list.Add(L.T("En az bir kök ölçülemedi."));
        if (scan.VerificationSkipped) list.Add(L.T("Tarama tek geçişliydi; ölçüm doğrulanmadı."));
        if (scan.NeedsRetry) list.Add(scan.ChangingFolders.Count == 0 ? L.T("Kararlı ölçüm alınamadı.")
            : L.F("{0:N0} klasör tarama sırasında değişmeye devam etti.", scan.ChangingFolders.Count));
        if (scan.RefreshNeed is { UnusableFiles: > 0 and var files }) list.Add(L.F("{0:N0} dosyanın ölçümü eksik veya doğrulanmadı.", files));
        if (scan.RefreshNeed is { UnusableFolders: > 0 and var folders }) list.Add(L.F("{0:N0} klasörün kendi ölçümü eksik veya doğrulanmadı.", folders));
        return list;
    }

    internal static string Describe(ScanResult scan, int budgetMiB, int fileLimit, bool singlePass)
    {
        var need = scan.RefreshNeed; var obstacles = Obstacles(scan, budgetMiB, fileLimit);
        string off = budgetMiB == 0 ? L.T("İndeks kapalı.") + " " : "";
        string size = need == null ? "" : L.F("Bu sonuçta {0:N0} dosya ve {1:N0} klasör var; hızlı yenileme indeksi {2} tutar.", need.Files, need.Folders, PresentationText.Size(need.IndexBytes));
        string next = singlePass ? L.T("Tek geçişli tarama indeks hazırlamaz. Klasör yenileme, tüm kapsamı doğrulamalı olarak ölçer ve indeksi hazırlamayı dener.")
            : L.T("Sonraki tarama veya klasör yenilemenin tam kapsam turu indeksi hazırlamayı dener.");
        if (obstacles.Count > 0)
            // Size and working memory stay the same in the next scan; the other reasons may be gone.
            return off + size + (size.Length == 0 ? "" : "\n") + L.T("Hızlı yenileme bu sonuçta kullanılamaz; klasör yenileme tüm kapsamı ölçer. Nedeni:")
                + string.Concat(obstacles.Select(reason => "\n• " + reason))
                + (FitsAnyBudget(need) ? "\n" + (singlePass ? next : L.T("Sonraki taramada bu durum değişebilir.")) : "");
        if (scan.RefreshIndex is { Captured: true } ready)
            return L.F("İndeks hazır · {0:N0} dosya kaydı ve klasör bilgileri bellekte.", ready.FileCount) + " "
                + L.F("Bütçede {0} yer var; indeksi bundan büyük olan bir klasör yenilenirken tüm kapsam ölçülür.", PresentationText.Size(Math.Max(0, Bytes(budgetMiB) - ready.MetadataBytes)));
        if (budgetMiB != 0) return (size.Length == 0 ? L.T("Bu sonuç için hazır indeks yok.") : size + " " + L.T("Bu sonuç için hazır indeks yok.")) + " " + next;
        // Old and new records of the refreshed folder share the budget: twice the size of the index is enough for any folder.
        return off + size + (need == null ? "" : " " + L.F("Hızlı yenileme için {0} MiB seçip yeniden tarayın.", need.IndexBytes * 2 <= Bytes(LowBudgetMiB) ? LowBudgetMiB : HighBudgetMiB));
    }

    static bool FitsAnyBudget(RefreshNeed? need) => need == null || need.IndexBytes <= Bytes(HighBudgetMiB);
    static long Bytes(int mib) => (long)mib << 20;
}
