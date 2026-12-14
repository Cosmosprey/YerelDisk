namespace YerelDisk.Presentation;

internal sealed record DetailSection(string Heading, string Text, bool Caution = false);
internal sealed record SelectionDetails(string Title, string Path, string Summary, IReadOnlyList<DetailSection> Sections, string FullText)
{
    internal string PlainText => Summary + "\n\n" + string.Join("\n\n", Sections.Select(s => s.Heading + "\n" + s.Text));

    // One model per selected item, reused by the side pane and full detail window.
    // Text comes from the shared explanations; this layer never invents a rule.
    internal static SelectionDetails Create(ScanResult? scan, object? item, bool review, string feedback, string scope, bool unrecognized = false)
    {
        if (scan?.ScopeChanged == true && !scan.CanUsePath(item == null ? null : RowValues.PathOf(item)))
        {
            string message = L.T("Tarama sırasında kapsam değişti. Yollar başka öğelere işaret edebileceği için konum açma ve yol kopyalama kapalıdır. Yeniden tarayın.");
            return new(L.T("Kapsam değişti"), "", L.T("Kısmi sonuç"), [new(L.T("Yeniden tarayın"), message, true), new(L.T("Tarama kapsamı"), scope)], message + "\n\n" + scope);
        }
        if (item is ReviewCandidate c)
        {
            var e = ReviewText.Explain(c);
            List<DetailSection> reviewSections = [];
            if (e.FileClues.Length > 0) reviewSections.Add(new(L.T("Ek dosya adı ipuçları"), e.FileClues, true));
            reviewSections.AddRange([
                new(L.T("Kaldırma etkisi"), e.Consequence, true),
                new(L.T("İlk kontrol adımı"), ReviewGuidance.Details(c)),
                new(L.T("Amaç"), e.Purpose),
                new(L.T("İlişki"), e.Association),
                new(L.T("Kullanım bilgisi"), e.Usage),
                new(L.T("Nasıl yönetmeli?"), c.Advice),
                new(L.T("Neye dayanıyor?"), e.Evidence + $"\n{c.Confidence} · {c.RuleId}"),
                new(L.T("Neyi bilmiyoruz?"), e.Unknown),
                new(L.T("Kanıt kapsamı"), e.Coverage),
                new(L.T("Ölçümün sınırı"), ReviewText.Measurement(c)),
                new(L.T("Tarama kapsamı"), scope)
            ]);
            return new(RowValues.NameOf(c), c.Path, L.F("{0} · {1} · Kullanım: {2}", ReviewText.Kind(c.Kind), PresentationText.Size(c.LogicalBytes), ReviewText.UsageLabel(c)) + (c.Incomplete ? L.T(" · Kısmi / uyarılı") : ""),
                reviewSections, ReviewText.Details(c, feedback) + L.T("\n\nTarama kapsamı\n") + scope);
        }
        List<DetailSection> sections = [];
        if (unrecognized)
        {
            sections.Add(new(L.T("Amaç ve kullanım bilinmiyor"), UnrecognizedAreas.Notice, true));
            sections.Add(new(L.T("İlk kontrol adımı"), UnrecognizedAreas.FirstStep));
            sections.Add(new(L.T("Bu listenin kapsamı"), UnrecognizedAreas.Coverage));
        }
        if (scan?.ExcludedPaths.Count > 0)
        {
            var paths = item is FolderEntry selected && !ReferenceEquals(selected, scan.Root)
                ? scan.ExcludedPaths.Where(path => ScanExclusions.SameOrBelow(path, selected.Path)) : scan.ExcludedPaths;
            string[] skipped = paths.ToArray();
            if (skipped.Length > 0) sections.Add(new(L.T("Bilerek hariç tutulan yollar"), L.T("Bu alanlar ölçülmedi; sıfır bayt veya erişim hatası değildir. Toplamlar bunları içermez.\n") + string.Join("\n", skipped), true));
        }
        if (item is FolderEntry { Measurement: not MeasurementState.Measured } measuredFolder)
            sections.Add(new(L.T("Ölçüm durumu"), RowValues.MeasurementOf(measuredFolder) + ". " +
                (measuredFolder.Measurement == MeasurementState.Unknown ? L.T("Bu klasör ölçülemedi; sıfır bayt veya boş klasör olduğu anlamına gelmez.")
                    + (measuredFolder.LastObservedBytes is { } previous ? L.T(" Bu yolda önceki denemede gözlenen boyut: ") + PresentationText.Size(previous) + L.T(". Güncel boyut değildir.") : "")
                    : measuredFolder.Measurement == MeasurementState.Previous ? L.T("Görünen değerler son gözlemdir; güncel boyut doğrulanamadı. Yeniden doğrulayın.")
                    : L.T("Toplam yalnız ölçülebilen kısmı içerir; ölçülemeyen alanlarda büyük dosyalar bulunabilir.")), true));
        if (item is FileEntry f)
        {
            if (f.Unverified) sections.Add(new(L.T("Ölçüm durumu"), L.T("Görünen boyut son gözlemdir; dosyanın kimliği / güncel ölçümü doğrulanamadı. Konum işlemleri kapalıdır; yeniden doğrulayın."), true));
            if (f.HardLinked) sections.Add(new(L.T("Paylaşılan veri"), L.T("Hard link: başka adlarla aynı veriyi paylaşır; bir adı silmek alan açmayabilir."), true));
            sections.Add(new(L.T("İnceleme notu"), f.Hint));
            sections.Add(new(L.T("Dosya bilgileri"), L.F("Ayrılan alan: {0}\nDeğiştirilme: {1}\nEk akışlar: {2:N0} · {3}", (f.Allocated.HasValue ? PresentationText.Size(f.Allocated.Value) : L.T("Ölçülemedi")), (f.Modified == DateTime.MinValue ? L.T("Tarih bilinmiyor") : f.Modified.ToString("g")), f.ExtraStreams, PresentationText.Size(f.ExtraStreamBytes))));
        }
        else if (item is FolderEntry folder)
        {
            sections.Add(new(L.T("Klasör bilgileri"), folder.Measurement == MeasurementState.Unknown ? L.T("Dosya sayısı, boyut ve ayrılan alan bilinmiyor.")
                : L.F("{0:N0} dosya · {1:N0} uyarı\nÖlçülen ayrılan alan: {2}\nKlasörün kendi ek akışları: {3:N0} · {4}", folder.FileCount, folder.IssueCount, PresentationText.Size(folder.AllocatedBytes), folder.OwnStreams, PresentationText.Size(folder.OwnStreamBytes))));
            if (folder.Measurement is not (MeasurementState.Unknown or MeasurementState.Previous)
                && scan?.CanUsePath(folder.Path) == true && scan.ObservedEvidence?.Population.Owners.TryGetValue(folder, out var own) == true)
                sections.Add(new(L.T("Dosya yapısı · doğrudan dosyalar"),
                    L.F("Özetlenebilen {0:N0} doğrudan dosya adı · {1:N0} adet 0–4 KiB · {2:N0} adet 0 bayt.\nAlt klasörler bu kısa özete dahil değildir. Alt klasörlerle birlikte dağılım için Klasörler görünümündeki Dosya yapısı düğmesini kullanın. Küçük dosya olması gereksizlik kanıtı değildir.", own.Count, own.Small, own.Empty)));
        }
        else if (item is ScanIssue issue) sections.Add(new(L.T("Ölçüm uyarısı"), issue.Reason, true));
        else sections.Add(new(L.T("Nasıl kullanılır?"), review ? L.T("Bir aday seçerek amacını, kaldırmanın olası etkisini ve inceleme koşullarını okuyun. Gereksizlik ve etkin kullanım doğrulanmaz.") : L.T("Bir kayıt seçerek konumunu, boyutunu ve açıklamasını inceleyin.")));
        sections.Add(new(L.T("Ölçümün sınırı"), ReviewText.Limits));
        sections.Add(new(L.T("Tarama kapsamı"), scope));
        string title = item is ScanIssue ? L.T("Tarama uyarısı") : item == null ? L.T("Bir kayıt seçin") : RowValues.NameOf(item);
        string path = item == null ? "" : RowValues.PathOf(item);
        string summary = item is FileEntry or FolderEntry ? RowValues.Text(item, "Size") : "";
        var result = new SelectionDetails(title, path, summary, sections, "");
        return result with { FullText = path + "\n\n" + result.PlainText };
    }
}
