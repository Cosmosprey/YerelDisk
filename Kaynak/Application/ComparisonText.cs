using System.IO;

namespace YerelDisk.Presentation;

// The sentences of the comparison window. The window shows about two lines of them, so what must not be missed comes first.
internal static class ComparisonText
{
    // Longer names would push the end of the sentence out of the smallest window; the list has the full path.
    const int LongName = 20, ShortName = 14;

    internal static string Summary(FolderComparison comparison)
    {
        string groups = Groups(comparison.NewlySeen, comparison.NoLongerSeen);
        string differences = comparison.Largest.Count > 0
            ? L.F("En büyük {0:N0} doğrulanmış fark, değişimin büyüklüğüne göre sıralandı.", comparison.Largest.Count)
            : groups.Length > 0 ? L.T("Karşılaştırılabilen öbür klasörlerde boyut farkı bulunmadı.")
            : L.T("Karşılaştırılabilen klasörlerde boyut farkı bulunmadı.");
        string coverage = comparison.UncomparableCount == 0 ? ""
            : L.F(" {0:N0} klasör karşılaştırılamadı. Seçili köklerden bu alanlara inebilirsiniz.", comparison.UncomparableCount);
        return (groups.Length > 0 ? groups + " " : "") + differences + coverage;
    }

    // Names the groups, their total and their largest folder, so that they are not noticed only by the number on a button.
    internal static string Groups(OneSidedFolders seen, OneSidedFolders gone)
    {
        if (seen.Count > 0 && gone.Count > 0)
            return L.F("{0:N0} yeni görülen (toplam {1}, en büyüğü {2} {3}) ve {4:N0} artık görülmeyen (toplam {5}, en büyüğü {6} {7}) büyük klasör var; yoklukları doğrulanamadı.",
                seen.Count, Total(seen), Name(seen, ShortName), Largest(seen), gone.Count, Total(gone), Name(gone, ShortName), Largest(gone));
        if (seen.Count > 1)
            return L.F("{0:N0} yeni görülen büyük klasör var (toplam {1}, en büyüğü {2} {3}); önceki yoklukları doğrulanamadı.", seen.Count, Total(seen), Name(seen), Largest(seen));
        if (seen.Count == 1) return L.F("1 yeni görülen büyük klasör var ({0}, {1}); önceki yokluğu doğrulanamadı.", Name(seen), Total(seen));
        if (gone.Count > 1)
            return L.F("{0:N0} artık görülmeyen büyük klasör var (toplam {1}, en büyüğü {2} {3}); şimdiki yoklukları doğrulanamadı.", gone.Count, Total(gone), Name(gone), Largest(gone));
        return gone.Count == 1 ? L.F("1 artık görülmeyen büyük klasör var ({0}, {1}); şimdiki yokluğu doğrulanamadı.", Name(gone), Total(gone)) : "";
    }

    internal static string Title(OneSidedFolders group)
        => group.InLatest ? L.T("Yeni görülen büyük klasörler") : L.T("Artık görülmeyen büyük klasörler");

    internal static string Button(OneSidedFolders group)
        => group.InLatest ? L.F("Yeni görülenler ({0:N0})", group.Count) : L.F("Artık görülmeyenler ({0:N0})", group.Count);

    internal static string ButtonDetails(OneSidedFolders group)
        => group.InLatest ? L.F("Yeni görülen büyük klasörler: {0:N0} klasör, toplam {1}", group.Count, Total(group))
            : L.F("Artık görülmeyen büyük klasörler: {0:N0} klasör, toplam {1}", group.Count, Total(group));

    internal static string BackButton(OneSidedFolders group)
        => group.InLatest ? L.T("Yeni görülenlere dön") : L.T("Artık görülmeyenlere dön");

    internal static string Explanation(OneSidedFolders group)
    {
        const long minimum = OneSidedFolders.MinimumBytes / (1024 * 1024);
        string text = group.InLatest
            ? L.F("En az {0} MiB. Son ölçümde var, referansta görülmedi. Üst klasörleri o zaman tam okunamadığı için önceki yoklukları doğrulanamadı.", minimum)
            : L.F("En az {0} MiB. Referansta var, son ölçümde görülmedi. Üst klasörleri bu kez tam okunamadığı için şimdiki yoklukları doğrulanamadı.", minimum);
        int hidden = group.Count - group.Largest.Count;
        return hidden == 0 ? text
            : text + L.F(" En büyük {0} klasör listede; kalan {1:N0} klasör toplam {2}.", group.Largest.Count, hidden, PresentationText.Size(group.UnlistedBytes));
    }

    static string Total(OneSidedFolders group) => PresentationText.Size(group.Bytes);
    static string Largest(OneSidedFolders group) => PresentationText.Size(OneSidedFolders.Size(group.Largest[0]));
    static string Name(OneSidedFolders group, int length = LongName)
    {
        string name = Path.GetFileName(group.Largest[0].Path);
        return name.Length <= length ? name : name[..(length - 1)] + "…";
    }
}
