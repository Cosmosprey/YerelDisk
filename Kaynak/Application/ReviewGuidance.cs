namespace YerelDisk;

// Presentation guidance from existing evidence only. Never inspects a machine,
// executes a cleanup command, or interprets absence of clues as safe deletion.
internal static class ReviewGuidance
{
    internal static string FirstStep(ReviewCandidate c)
    {
        if (c.Kind == ReviewKind.Protected) return L.T("Elle silme; desteklenen yönetimi incele.");
        if (c.Incomplete || c.ExcludedSubtrees > 0) return L.T("Önce ölçüm eksiklerini kontrol et.");
        if (c.Evidence is { DataRisks: not FileDataRisk.None }) return L.T("Önce işaretli dosyaları incele.");
        if (c.Evidence?.Match is not (ReviewMatchKind.KnownLocation or ReviewMatchKind.FolderStructure)) return L.T("Önce klasörün amacını doğrula.");
        return c.RuleId switch
        {
            "GRADLE-CACHES" or "GRADLE-DISTS" or "NUGET-PACKAGES" or "NUGET-HTTP" or "NUGET-PLUGINS"
                or "NPM-CACHE" or "PIP-CACHE" => L.T("Projelerini ve çevrimdışı ihtiyacını kontrol et."),
            "CARGO-ARCHIVES" or "CARGO-SOURCES" => L.T("Projelerini ve yerel değişiklikleri kontrol et."),
            "HF-HUB" or "OLLAMA-MODELS" => L.T("Gerekli / özel modellerini kontrol et."),
            "ANDROID-AVD" => L.T("Sanal cihazdaki çalışmalarını kontrol et."),
            "ANDROID-SDK-STRUCTURE" => L.T("SDK kullanan diğer araçlarını kontrol et."),
            "USER-TEMP" or "WINDOWS-TEMP" => L.T("Açık işleri ve kurtarma verilerini kontrol et."),
            "CRASH-DUMPS" => L.T("Süren hata / destek incelemesini kontrol et."),
            "NVIDIA-DX" or "NVIDIA-GL" => L.T("İlk açılışta yeniden hazırlık etkisini değerlendir."),
            "GAME-Naughty Dog" or "GAME-Hogwarts Legacy" => L.T("Oyun kayıtlarını ve ayarlarını kontrol et."),
            "BROWSER-CACHE" => L.T("Tarayıcıdaki önbellek temizliğini incele."),
            _ => L.T("Önce klasörün amacını doğrula.")
        };
    }

    internal static string Details(ReviewCandidate c)
    {
        string step = c.RuleId switch
        {
            "GRADLE-CACHES" or "GRADLE-DISTS" => L.T("Gradle kullanan projelerin gereken sürüm ve paketlerini kontrol et. Android Studio'yu kaldırmak başka projelerin Gradle ihtiyacını ortadan kaldırmaz. Çevrimdışı çalışma ve yeniden indirme olanağını değerlendir."),
            "NUGET-PACKAGES" or "NUGET-HTTP" or "NUGET-PLUGINS" => L.T(".NET projelerinin paket ihtiyacını, özel paket kaynaklarına erişimini ve çevrimdışı çalışma gereksinimini kontrol et. Bir IDE'nin kaldırılması ortak paketin kullanılmadığını göstermez."),
            "NPM-CACHE" or "PIP-CACHE" => L.T("İlgili projelerin paketlerini yeniden edinebilip edinemeyeceğini ve çevrimdışı ihtiyacını kontrol et. Kurulu ortam / proje verisi ile önbelleği ayır; tüm üst klasörü aynı amaçta sayma."),
            "CARGO-ARCHIVES" or "CARGO-SOURCES" => L.T("Cargo projelerinin paket ihtiyacını ve yeniden indirme olanağını kontrol et. Özellikle kaynak klasöründe yaptığın yerel değişikliklerin ayrı kopyası olup olmadığını incele."),
            "HF-HUB" or "OLLAMA-MODELS" => L.T("Kullandığın model / veri sürümlerini ve özel çalışmalarını ilgili araçta kontrol et. Yeniden erişilemeyen veya özel modellerin kopyasını koru; depo parçalarını rastgele silme."),
            "ANDROID-AVD" => L.T("İlgili sanal cihazdaki uygulama, test, kullanıcı verisi ve anlık görüntülere hâlâ ihtiyacın olup olmadığını kontrol et. Cihazı yeniden oluşturmak bu çalışmaları geri getirmez."),
            "ANDROID-SDK-STRUCTURE" => L.T("Önce gerçekten bir SDK olduğunu doğrula; ardından Flutter, Unity, ADB ve komut satırı projelerinin bu konumu kullanıp kullanmadığını kontrol et. Android Studio'nun olmaması tek başına yeterli değildir."),
            "WINDOWS-OLD" => L.T("Elle silme. Eski kullanıcı dosyalarının taşındığını ve önceki Windows'a dönüş ihtiyacını kontrol et; ardından Windows'un desteklediği depolama temizliğindeki seçeneği incele."),
            "PACKAGE-CACHE" => L.T("Elle silme. Tek bir uygulamaya ait olduğunu varsayma; ilgili ürünün yükleyicisinin desteklediği bakım / önbellek seçeneklerini incele. Bu paketler onarım ve kaldırma için gerekli olabilir."),
            "WINDOWS-INSTALLER" => L.T("Elle silme. İlgili uygulamanın desteklediği bakım veya kaldırma yolunu kullan; burada dosya seçip silmek güvenilir bir temizlik yöntemi değildir."),
            "WINDOWS-COMPONENTS" => L.T("Elle silme. Windows'un desteklediği Depolama / bileşen temizleme seçeneklerini incele; görünen toplamın tamamını geri kazanılabilir alan sayma."),
            "USER-TEMP" or "WINDOWS-TEMP" => L.T("Önce açık çalışmalarını kaydet ve tamamlanmamış kurulum / dışa aktarma işlemlerini kontrol et. Gerekebilecek kurtarma dosyalarını incele; temizlik için uygulamanın veya Windows'un desteklediği yöntemi tercih et."),
            "CRASH-DUMPS" => L.T("Devam eden bir arıza, destek talebi veya hata incelemesi varsa gerekli dökümleri koru. Gerekiyorsa ayrıca bir kopya ayır; aynı arıza yeniden üretilemeyebilir."),
            "NVIDIA-DX" or "NVIDIA-GL" => L.T("Yeniden hazırlığın ilk oyun / uygulama açılışında daha uzun yükleme ve takılma yaratabileceğini değerlendir. Desteklenen önbellek yönetimini incele; bu açıklamayı tüm NVIDIA klasörlerine uygulama."),
            "GAME-Naughty Dog" or "GAME-Hogwarts Legacy" => L.T("Önce oyun kayıtları, ayarlar ve özel dosyaların ayrı kopyasını kontrol et. Oyunun kaldırılmış olması bu verilerin değersiz olduğunu göstermez; bu tarama kayıt ile önbelleği ayırmadı."),
            "BROWSER-CACHE" => L.T("Tarayıcının kendi tarama verisi temizleme ekranında yalnız önbellek seçeneğini incele. Profil, parola, çerez ve geçmişi aynı şey sayma; bu öneri profilin tamamını kaldırmaya yönelik değildir."),
            _ => L.T("Klasörün hangi uygulama veya çalışmaya ait olduğunu önce kendin doğrula. Amaç ve kaldırma etkisi belirlenemediği için bu kayda dayanarak kaldırma kararı verme.")
        };
        // Claude 1.30.3 dil: "already starts with the manual-deletion warning" is decided from the rule (Turkish source), never from the
        // translated text, so the warning is added exactly once in every language.
        bool warnsAlready = c.RuleId is "WINDOWS-OLD" or "PACKAGE-CACHE" or "WINDOWS-INSTALLER" or "WINDOWS-COMPONENTS";
        if (c.Kind == ReviewKind.Protected && !warnsAlready)
            step = L.T("Elle silme. İlgili uygulamanın veya Windows'un desteklediği yönetim yolunu incele. ") + step;
        var risks = c.Evidence?.DataRisks ?? FileDataRisk.None;
        if (risks != FileDataRisk.None)
        {
            string checks = L.T("Önce F6'daki ek dosya adı ipuçlarını incele. Ad / uzantı gerçek içeriği doğrulamaz. ");
            if ((risks & FileDataRisk.VirtualDisk) != 0) checks += L.T("Sanal diskin bağlı olduğu sistemi ve içindeki kişisel / proje verilerini kontrol et. ");
            if ((risks & FileDataRisk.Mail) != 0) checks += L.T("Posta dosyasının arşiv / yerel kopya olup olmadığını ve başka yerde bulunup bulunmadığını kontrol et. ");
            if ((risks & FileDataRisk.Model) != 0) checks += L.T("Modelin gerekli, özel veya yeniden erişilemeyen bir sürüm olup olmadığını kontrol et. ");
            if ((risks & FileDataRisk.Diagnostics) != 0) checks += L.T("Dökümün süren hata incelemesi için gerekip gerekmediğini ve hassas veri içerebileceğini değerlendir. ");
            if (ReviewRiskText.HasUnknown(risks)) checks += L.T("Ek dosya türü çözümlenemedi; dosyanın amacını ve veri ihtiyacını ayrıca doğrula. ");
            step = (c.Kind == ReviewKind.Protected ? L.T("Elle silme. ") : "") + checks + "\n" + step;
        }
        if (c.Evidence?.Match is not (ReviewMatchKind.KnownLocation or ReviewMatchKind.FolderStructure))
            step = L.T("Amaç ilişkisi için dayanak eksik; aşağıdaki yönlendirme bu kuralın genel açıklamasıdır.\n") + step;
        if (c.Incomplete || c.ExcludedSubtrees > 0)
            step = L.T("Önce ölçümün sınırını kontrol et: ") + (c.Incomplete ? L.T("kısmi / uyarılı alanlar var. ") : "")
                + (c.ExcludedSubtrees > 0 ? L.T("Hariç tutulan alanlar incelenmedi; gerekiyorsa kapsamı kendin değiştirip yeniden tara. ") : L.T("Gerekiyorsa ilgili alanı yeniden tara. "))
                + L.T("Eksik gözlemi ipucu yokluğu veya boş alan olarak yorumlama.\n") + step;
        return step;
    }

    internal static string Inspection(ReviewCandidate c) => Details(c) + L.T("\n\nEk inceleme notu:\n") + c.Advice;
}
