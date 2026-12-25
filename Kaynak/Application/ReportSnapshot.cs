using System.Globalization;
using System.Text;

namespace YerelDisk.Presentation;

// Only explicit export writes to the selected destination. The immutable snapshot
// prevents later UI activity from mixing filters, roots, or rows in one report.
internal sealed record ReportSnapshot(string[][] Metadata, object[] Items, WorkspaceView View, Dictionary<string, string> Feedback, bool Unrecognized = false, InventoryExport? Inventory = null)
{
    internal static ReportSnapshot Capture(WorkspaceViewModel model)
    {
        if (!model.CanExport || model.Scan is not { } scan || model.AppliedQuery is not { } query) throw new InvalidOperationException(L.T("Görünüm henüz dışa aktarmaya hazır değil."));
        List<string[]> metadata =
        [
            [L.T("Görünüm"), model.Title, L.T("Uygulanan arama"), model.AppliedSearch],
            [L.T("Gösterilen kayıt"), model.RowCount.ToString(CultureInfo.InvariantCulture), L.T("Sıralama"), model.SortDescription],
            [L.T("Tarama durumu"), WorkspaceViewModel.ResultStatus(scan)],
            [L.T("Tarama süresi (saniye)"), scan.Elapsed.TotalSeconds.ToString("F2", CultureInfo.InvariantCulture), L.T("İşçi"), scan.Workers.ToString(CultureInfo.InvariantCulture), L.T("Dosya listesi sınırı"), scan.RetainedFileLimit.ToString(CultureInfo.InvariantCulture)],
            [L.T("Tarama kapsamı"), model.ScopeText],
            [L.T("Ölçüm sınırı"), ReviewText.Limits]
        ];
        if (scan.VerificationSkipped)
            metadata.Add([L.T("Tarama kipi"), L.T("Tek geçişli · doğrulama adımı atlandı")]);
        if (scan.HasMixedMeasurementTimes)
        {
            metadata.Add([L.T("Ölçüm zamanı niteliği"), MeasurementProvenance.Summary(scan, model.MeasurementCompletedAt)]);
            metadata.Add([L.T("Önceki tam kapsam ölçümü (UTC)"), model.MeasurementCompletedAt.ToString("O", CultureInfo.InvariantCulture)]);
            foreach (var area in scan.RefreshedAreas) metadata.Add([L.T("Yenilenen alan"), area.Path, L.T("Ölçüm zamanı (UTC)"), area.MeasuredAt.ToString("O", CultureInfo.InvariantCulture)]);
        }
        if (scan.Timings is { } phases)
            metadata.Add([L.T("İlk tarama (saniye)"), phases.InitialScan.TotalSeconds.ToString("F2", CultureInfo.InvariantCulture),
                L.T("Doğrulama (saniye)"), phases.Verification.TotalSeconds.ToString("F2", CultureInfo.InvariantCulture),
                L.T("Hedefli yenileme / bekleme (saniye)"), phases.Refresh.TotalSeconds.ToString("F2", CultureInfo.InvariantCulture)]);
        foreach (string root in scan.RootPaths) metadata.Add([L.T("Tarama kökü"), root]);
        if (model.IsDistribution) metadata.Add([L.T("Görsel sunum"), L.T("Alan dağılımı"), L.T("CSV kapsamı"), L.T("Filtrelenmiş klasör tablosunun tüm satırları; çubuk grupları ayrı kayıt değildir.")]);
        else if (model.IsTreemap) metadata.Add([L.T("Görsel sunum"), L.T("Kutu haritası"), L.T("CSV kapsamı"), L.T("Filtrelenmiş klasör tablosunun tüm satırları; kutu grupları ayrı kayıt değildir.")]);
        metadata.Add([L.T("Hariç tutulan yol sayısı"), scan.ExcludedPaths.Count.ToString(CultureInfo.InvariantCulture), L.T("Anlamı"), L.T("Kullanıcının kapsam tercihi; erişim hatası veya sıfır boyut değildir. Bu yolların varlığı / boyutu ölçülmedi; toplamlar içermez.")]);
        foreach (string path in scan.ExcludedPaths) metadata.Add([L.T("Hariç tutulan yol"), path, L.T("Durum"), L.T("Kapsam dışında; ölçülmedi")]);
        metadata.Add([L.T("Yeniden ölçüm sayısı"), scan.RetryCount.ToString(CultureInfo.InvariantCulture), L.T("Doğrulanamayan konum sayısı"), scan.UnverifiedPaths.Count.ToString(CultureInfo.InvariantCulture)]);
        metadata.Add([L.T("Yenilenen klasör sayısı"), scan.RefreshedFolders.ToString(CultureInfo.InvariantCulture), L.T("Kontrol edilen klasör (turlar toplamı)"), scan.VerifiedFolders.ToString(CultureInfo.InvariantCulture), L.T("Doğrulama turu"), scan.VerificationRounds.ToString(CultureInfo.InvariantCulture)]);
        foreach (string path in scan.UnverifiedPaths.Order(StringComparer.OrdinalIgnoreCase)) metadata.Add([L.T("Doğrulanamayan konum"), path, L.T("Not"), L.T("Ölçüm eksik veya güncelliği doğrulanamadı; sıfır boyut değildir.")]);
        if (scan.ChangingFolders.Count > 0) metadata.Add([L.T("Son turda hâlâ değişen klasör sayısı"), scan.ChangingFolders.Count.ToString(CultureInfo.InvariantCulture)]);
        foreach (string path in scan.ChangingFolders.Order(StringComparer.OrdinalIgnoreCase)) metadata.Add([L.T("Son turda hâlâ değişen klasör"), path, L.T("Not"), L.T("Ölçümü kısmidir. İçindeki dosyalar doğrulanmadı; aynı turda doğrulanan alt klasörler kullanılabilir.")]);
        foreach (string item in scan.VerificationHistory) metadata.Add([L.T("Doğrulama geçmişi"), item]);
        if (query.View == WorkspaceView.Folders && query.Folder is { } folder)
        {
            metadata.Add([L.T("Görüntülenen klasör"), folder.Path, L.T("Klasör arama kapsamı"), query.FullFolderPath ? L.T("Tam yol") : L.T("Klasör adı")]);
            metadata.Add([L.T("Görüntülenen klasörün kendi ek akışları"), folder.Measurement == MeasurementState.Unknown ? "" : folder.OwnStreams.ToString(CultureInfo.InvariantCulture), L.T("Ek akış boyutu (bayt)"), folder.Measurement == MeasurementState.Unknown ? "" : folder.OwnStreamBytes.ToString(CultureInfo.InvariantCulture)]);
        }
        if (model.Search.Trim() != model.AppliedSearch) metadata.Add([L.T("Bekleyen arama"), model.Search.Trim(), L.T("Not"), L.T("Rapor uygulanan filtredeki görünür listeyi içerir.")]);
        var feedback = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (model.IsReview)
        {
            if (model.AppliedCounts is { } counts)
            {
                metadata.Add([L.T("Filtre öncesi uygun liste kaydı"), counts.Available.ToString(CultureInfo.InvariantCulture), L.T("Filtrelenen kayıt"), counts.Hidden.ToString(CultureInfo.InvariantCulture)]);
                metadata.Add([L.T("Filtre nedenleri (sıralı, her kayıt bir kez)"), L.T("Boyut"), counts.BySize.ToString(CultureInfo.InvariantCulture), L.T("Tür"), counts.ByKind.ToString(CultureInfo.InvariantCulture), L.T("Arama"), counts.BySearch.ToString(CultureInfo.InvariantCulture)]);
                metadata.Add([L.T("Sayaç kapsamı"), L.T("Sayılar uygulanmış listedeki kayıtlardır; tüm diskin dosya/klasör toplamı veya geri kazanılabilir alan değildir.")]);
            }
            metadata.Add([L.T("DENEYSEL"),L.T("Amaç tanıma, gereksizlik veya silme güvenliği kanıtı değildir.")]);
            metadata.Add([L.T("İnceleme listesi"), query.Unrecognized ? L.T("Diğer büyük alanlar") : L.T("Kural eşleşmeleri")]);
            metadata.Add([L.T("Aday boyut eşiği (bayt)"), query.ReviewMinimum.ToString(CultureInfo.InvariantCulture)]);
            if (query.Unrecognized)
            {
                metadata.Add([L.T("Anlamı"), UnrecognizedAreas.Notice]);
                metadata.Add([L.T("Listenin kapsamı"), UnrecognizedAreas.Coverage]);
                metadata.Add([L.T("İlk kontrol adımı"), UnrecognizedAreas.FirstStep]);
            }
            else
            {
                metadata.Add([L.T("Tür filtresi"), model.KindChoices.Single(c => c.Value == query.ReviewKind).Label]);
                metadata.Add([L.T("Kişisel notların anlamı"), ReviewText.FeedbackHelp]);
                foreach (var candidate in model.Rows.OfType<ReviewCandidate>()) feedback[candidate.Path] = model.FeedbackFor(candidate);
            }
        }
        var inventory = model.Inventory.CaptureExport(model.IsReview);
        if (model.IsReview) metadata.Add([L.T("Uygulama kaydı ipuçları"), inventory == null ? L.T("Bu rapora dahil edilmedi; registry ad/yol bilgisi yazılmaz.") : L.T("Kullanıcının açık seçimiyle yalnız dışa aktarılan satır ilişkileri dahil edildi.")]);
        return new(metadata.ToArray(), model.Rows.ToArray(), model.View, feedback, query.Unrecognized, inventory);
    }

    // Gemini 1.30.3 (K9): write to a sibling temporary file and replace atomically so interrupted exports never corrupt an existing CSV.
    internal void Write(string destination, char? separator = null)
    {
        string path = Path.GetFullPath(destination);
        string directory = Path.GetDirectoryName(path) ?? throw new ArgumentException(L.T("Geçerli bir hedef dosya yolu belirtin."));
        string temporary = Path.Combine(directory, $".yereldisk-rapor-{Guid.NewGuid():N}.tmp");
        bool created = false;
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                using var writer = new StreamWriter(file, new UTF8Encoding(true), leaveOpen: true);
                Write(writer, separator ?? ListSeparator.FromWindows());
                writer.Flush();
                file.Flush(flushToDisk: true);
            }
            File.Move(temporary, path, overwrite: true);
            created = false;
        }
        finally
        {
            if (created)
                try { File.Delete(temporary); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
    internal void Write(TextWriter writer, char separator = ListSeparator.Default)
    {
        foreach (string[] line in Metadata) writer.WriteLine(PresentationText.Csv(separator, line));
        Inventory?.Write(writer, Items, separator);
        writer.WriteLine(PresentationText.Csv(separator, View switch
        {
            WorkspaceView.Review when !Unrecognized => ReviewText.CsvHeader,
            WorkspaceView.Files => [L.T("Dosya"), L.T("Tüm veri akışları (bayt)"), L.T("Ayrılan alan (bayt)"), L.T("Ek akış sayısı"), L.T("Ek akış boyutu (bayt)"), L.T("Değiştirilme"), L.T("Konum"), L.T("İpucu"), L.T("Ölçüm durumu")],
            WorkspaceView.Issues => [L.T("Konum"), L.T("Açıklama")],
            _ => [L.T("Klasör"), L.T("Veri akışları (bayt)"), L.T("Ölçülen ayrılan alan (bayt)"), L.T("Dosya sayısı"), L.T("Uyarı"), L.T("Kendi ek akış sayısı"), L.T("Kendi ek akış boyutu (bayt)"), L.T("Konum"), L.T("Ölçüm durumu"), L.T("Önceki denemede gözlenen boyut (bayt; güncel değildir)")]
        }));
        foreach (var item in Items)
        {
            string N(long n) => n.ToString(CultureInfo.InvariantCulture);
            string[] cells = item switch
            {
                ReviewCandidate c => ReviewText.CsvFields(c, Feedback.GetValueOrDefault(c.Path, L.T("Değerlendirilmedi"))),
                FileEntry f => [f.Name, N(f.Size), f.Allocated.HasValue ? N(f.Allocated.Value) : "", N(f.ExtraStreams), N(f.ExtraStreamBytes), f.Modified == DateTime.MinValue ? "" : f.Modified.ToString("O"), f.Path, f.Hint, RowValues.MeasurementOf(f)],
                FolderEntry f => [f.Name, f.Measurement == MeasurementState.Unknown ? "" : N(f.LogicalBytes), f.Measurement == MeasurementState.Unknown ? "" : N(f.AllocatedBytes),
                    f.Measurement == MeasurementState.Unknown ? "" : N(f.FileCount), N(f.IssueCount), f.Measurement == MeasurementState.Unknown ? "" : N(f.OwnStreams),
                    f.Measurement == MeasurementState.Unknown ? "" : N(f.OwnStreamBytes), f.Path, RowValues.MeasurementOf(f), f.LastObservedBytes is { } previous ? N(previous) : ""],
                ScanIssue i => [i.Path, i.Reason], _ => throw new InvalidOperationException(L.T("Bilinmeyen rapor kaydı."))
            };
            writer.WriteLine(PresentationText.Csv(separator, cells));
        }
    }
}
