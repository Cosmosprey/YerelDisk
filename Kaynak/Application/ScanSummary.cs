namespace YerelDisk.Presentation;

// Formats completed observations only; never enumerates paths or infers reclaimable space.
internal sealed record ScanSummary(string Heading, string Totals, string Timing, string Coverage, string Limits)
{
    internal static ScanSummary Create(ScanResult scan)
    {
        string values = scan.Root.Measurement == MeasurementState.Unknown
            ? L.T("Boyut, ayrılan alan ve dosya sayısı bilinmiyor; sıfır olarak değerlendirmeyin.")
            : L.F("{0} veri · {1} ölçülen ayrılan alan · {2:N0} dosya", RowValues.Text(scan.Root, "Size"), RowValues.Text(scan.Root, "Allocated"), scan.Root.FileCount)
                + (scan.Root.Measurement == MeasurementState.Measured ? "" : L.T(" · dosya sayısı da son/kısmi gözlemdir"));
        string timing = L.F("Toplam {0}", Duration(scan.Elapsed));
        if (scan.Timings is { } phases)
        {
            var remainder = scan.Elapsed - phases.InitialScan - phases.Verification - phases.Refresh;
            if (remainder < TimeSpan.Zero) remainder = TimeSpan.Zero;
            timing += scan.VerificationSkipped
                ? L.F(" · İlk tarama {0} · Doğrulama atlandı (tek geçişli) · Diğer hazırlık {1}", Duration(phases.InitialScan), Duration(remainder))
                : L.F(" · İlk tarama {0} · Doğrulama {1}", Duration(phases.InitialScan), Duration(phases.Verification))
                    + L.F(" · Hedefli yenileme / bekleme {0} · Diğer hazırlık {1}", Duration(phases.Refresh), Duration(remainder));
        }
        else timing += L.T(" · Aşama süreleri mevcut değil");
        return new(L.F("Tarama özeti · {0} · {1}", WorkspaceViewModel.ResultStatus(scan), Duration(scan.Elapsed)), values, timing,
            L.F("{0:N0} uyarı · {1:N0} doğrulanamayan konum · {2:N0} eksik alan / akış ölçümü\n", scan.IssueCount, scan.UnverifiedPaths.Count, scan.UnknownAllocation)
                + L.F("{0:N0} seçili kök · {1:N0} gözlenen klasör · {2:N0} klasör kontrolü · {3:N0} klasör yenilemesi (turlar toplamı)", scan.RootPaths.Count, scan.Folders, scan.VerifiedFolders, scan.RefreshedFolders)
                + (scan.ExcludedPaths.Count > 0 ? L.F("\n{0:N0} yol bilerek hariç tutuldu; varlıkları / boyutları ölçülmedi, toplamlar bunları içermez. Yol listesi F6 ve CSV'dedir.", scan.ExcludedPaths.Count) : ""),
            L.T("Boyutlar silerek kazanılacak alanı göstermez. Bağlantılar ve bulut yer tutucuları izlenmez; canlı tarama bütün değişiklikleri yakalama garantisi vermez. Uyarı varsa ayrıntılarını inceleyin."));
    }

    internal static string Duration(TimeSpan value) => L.F("{0:N2} sn", value.TotalSeconds);
    internal static string PhaseName(ScanPhase phase) => phase switch
    {
        ScanPhase.Verification => L.T("Doğrulama"),
        ScanPhase.Refresh => L.T("Hedefli yenileme / bekleme"),
        ScanPhase.Finalizing => L.T("Sonuç hazırlama"),
        _ => L.T("İlk tarama")
    };
}
