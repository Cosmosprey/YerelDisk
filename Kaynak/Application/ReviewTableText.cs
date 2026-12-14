namespace YerelDisk.Presentation;

// Compact presentation of the existing rules/evidence. No new classification,
// machine inspection, content reading or path-keyed cache.
internal static class ReviewTableText
{
    // Claude 1.31.0 dil: built per call (a static table would keep the language of its first use).
    static string RiskLabel(int index)
    {
        var risk = (FileDataRisk)index;
        var names = new List<string>(4);
        if ((risk & FileDataRisk.VirtualDisk) != 0) names.Add(L.T("Sanal disk"));
        if ((risk & FileDataRisk.Mail) != 0) names.Add(L.T("Posta"));
        if ((risk & FileDataRisk.Model) != 0) names.Add(L.T("Model"));
        if ((risk & FileDataRisk.Diagnostics) != 0) names.Add(L.T("Döküm"));
        return string.Join(" / ", names);
    }

    internal static string Purpose(ReviewCandidate c) => c.RuleId switch
    {
        "GRADLE-CACHES" => L.T("Gradle paket / derleme önbelleği"),
        "GRADLE-DISTS" => L.T("Gradle sürüm indirmeleri"),
        "NPM-CACHE" => L.T("npm paket önbelleği"),
        "NUGET-PACKAGES" => L.T("NuGet ortak paket deposu"),
        "NUGET-HTTP" or "NUGET-PLUGINS" => L.T("NuGet yardımcı önbelleği"),
        "CARGO-ARCHIVES" => L.T("Cargo paket arşivleri"),
        "CARGO-SOURCES" => L.T("Cargo paket kaynakları"),
        "HF-HUB" => L.T("Hugging Face model / veri deposu"),
        "OLLAMA-MODELS" => L.T("Ollama yerel modelleri"),
        "ANDROID-AVD" => L.T("Android sanal cihaz verileri"),
        "ANDROID-SDK-STRUCTURE" => L.T("Olası Android SDK yapısı"),
        "WINDOWS-OLD" => L.T("Önceki Windows / eski dosyalar"),
        "PIP-CACHE" => L.T("Python paket önbelleği"),
        "CRASH-DUMPS" => L.T("Uygulama hata dökümleri"),
        "NVIDIA-DX" or "NVIDIA-GL" => L.T("Grafik önbelleği"),
        "USER-TEMP" or "WINDOWS-TEMP" => L.T("Geçici çalışma / kurtarma alanı"),
        "PACKAGE-CACHE" => L.T("Uygulama kurulum paketleri"),
        "WINDOWS-INSTALLER" => L.T("Windows Installer bakım paketleri"),
        "WINDOWS-COMPONENTS" => L.T("Windows bileşen deposu"),
        "GAME-Naughty Dog" or "GAME-Hogwarts Legacy" => L.T("Oyunla ilişkili veriler"),
        "BROWSER-CACHE" => L.T("Tarayıcı profil önbelleği"),
        _ => L.T("Amaç belirlenemedi")
    };

    internal static bool Attention(ReviewCandidate c) => c.Kind == ReviewKind.Protected || c.Incomplete || c.ExcludedSubtrees > 0
        || c.Evidence is { DataRisks: not FileDataRisk.None }
        || c.Evidence?.Match is not (ReviewMatchKind.KnownLocation or ReviewMatchKind.FolderStructure);
    internal static string Signal(ReviewCandidate c)
    {
        var risk = c.Evidence?.DataRisks ?? FileDataRisk.None;
        int known = (int)(risk & ReviewRiskText.Known);
        string label = ReviewRiskText.HasUnknown(risk) ? (known == 0 ? L.T("Ek tür") : RiskLabel(known) + L.T(" / Ek tür")) : RiskLabel(known);
        return ReviewText.Kind(c.Kind) + (risk == FileDataRisk.None ? ""
            : " · " + label + L.T(" ipucu")) + (c.Incomplete ? L.T(" · Kısmi") : "")
            + (c.Evidence?.Match is not (ReviewMatchKind.KnownLocation or ReviewMatchKind.FolderStructure) ? L.T(" · Dayanak belirsiz") : "")
            + (c.Evidence?.Usage != ReviewUsageState.NotExamined ? L.T(" · Kullanım bilinmiyor") : "");
    }
    internal static string Context(ReviewCandidate c)
    {
        string relation = c.Evidence?.Match switch
        {
            ReviewMatchKind.KnownLocation => L.T("Konum ipucu"),
            ReviewMatchKind.FolderStructure => L.T("Yapı ipucu"),
            _ => L.T("Dayanak belirsiz")
        };
        return relation + L.T(" · Kullanım: ") + ReviewText.UsageLabel(c);
    }
    internal static string Effect(ReviewCandidate c)
    {
        if (c.Evidence is { DataRisks: not FileDataRisk.None })
            return c.Kind == ReviewKind.Protected ? L.T("Özel / gerekli veri riski; elle silmeyin.")
                : L.T("Özel veya gerekli veri kaybolabilir; F6 ile inceleyin.");
        if (c.Kind == ReviewKind.Protected && c.RuleId is not ("WINDOWS-OLD" or "PACKAGE-CACHE" or "WINDOWS-INSTALLER" or "WINDOWS-COMPONENTS"))
            return L.T("Elle silmeyin; kaldırma etkisi belirsiz.");
        return c.RuleId switch
        {
            "GRADLE-CACHES" or "GRADLE-DISTS" or "NPM-CACHE" or "NUGET-HTTP" or "NUGET-PLUGINS"
                or "CARGO-ARCHIVES" or "PIP-CACHE" => L.T("Yeniden indirme / hazırlık gerekebilir."),
            "NUGET-PACKAGES" => L.T("Projelerin paket erişimi etkilenebilir."),
            "CARGO-SOURCES" => L.T("Derleme kaynakları / yerel değişiklikler kaybolabilir."),
            "HF-HUB" or "OLLAMA-MODELS" => L.T("Gerekli model veya veri sürümleri kaybolabilir."),
            "ANDROID-AVD" => L.T("Sanal cihazın kullanıcı / test verileri kaybolabilir."),
            "ANDROID-SDK-STRUCTURE" => L.T("Android araçları ve derlemeler etkilenebilir."),
            "WINDOWS-OLD" => L.T("Eski dosyalar / Windows'a dönüş olanağı kaybolabilir."),
            "CRASH-DUMPS" => L.T("Hata incelemesi için gerekli kanıt kaybolabilir."),
            "NVIDIA-DX" or "NVIDIA-GL" => L.T("İlk açılışlarda hazırlık ve takılma olabilir."),
            "USER-TEMP" or "WINDOWS-TEMP" => L.T("Etkin işlem veya kurtarma verisi etkilenebilir."),
            "PACKAGE-CACHE" or "WINDOWS-INSTALLER" => L.T("Onarım, güncelleme veya kaldırma bozulabilir."),
            "WINDOWS-COMPONENTS" => L.T("Windows bakımı ve özellikleri bozulabilir."),
            "GAME-Naughty Dog" or "GAME-Hogwarts Legacy" => L.T("Kayıt, ayar veya önbellek kaybolabilir."),
            "BROWSER-CACHE" => L.T("Sayfa / grafik verileri tekrar indirilebilir."),
            _ => L.T("Kaldırma etkisi belirsiz; F6 ile inceleyin.")
        };
    }
    // Header sorting only. This is warning order, never a safe-deletion score.
    internal static int WarningOrder(ReviewCandidate c) => c.Kind == ReviewKind.Protected ? 0
        : c.Evidence is { DataRisks: not FileDataRisk.None } ? 1 : c.Incomplete ? 2 : c.Kind == ReviewKind.Conditional ? 3 : c.Kind == ReviewKind.Temporary ? 4 : 5;
    internal static string Tooltip(ReviewCandidate c) => c.Path + "\n" + Purpose(c) + "\n" + Signal(c)
        + "\n" + Context(c) + "\n" + Effect(c) + L.T("\nİlk kontrol: ") + ReviewGuidance.FirstStep(c) + "\n" + RowValues.MeasurementOf(c)
        + "\n" + ReviewText.ClueCoverage(c) + L.T("\nTam açıklama: F6.");
}
