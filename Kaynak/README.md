# YerelDisk 1.31.0 — kaynak ve geliştirici rehberi

Windows x64 ve .NET 11 SDK ile `Derle.cmd` çalıştırın. Pencere sonuçtan sonra kapanmaz; hata metnini kopyalayabilirsiniz. Alternatif: PowerShell'de `& '.\Derle.ps1'`.

Çıktı `Derleme/YerelDisk.exe` ve yanındaki DLL/JSON dosyalarıdır. Derleme ana uygulamayı kendiliğinden güncellemez. Çalıştırmak için .NET 11 Windows Desktop Runtime yeterlidir; derleme/test için SDK gerekir. NuGet kaynakları kapalıdır, dış paket yoktur. WindowsDesktop referans paketi SDK'da yoksa çevrimdışı derleme hata verir. CMD başlatıcıları yürütme ilkesini yalnız başlattıkları PowerShell süreci için ayarlar.

## Katmanlar

- `Core/`: native metadata taraması, ölçüm modelleri ve aday kuralları; ağ, arayüz veya rapor yazma bağımlılığı yok.
- `Application/`: tarama hizmeti, görünüm/sorgu durumu, açıklamalar, sonuç özeti ve CSV; WPF bağımlılığı yok. `Inventory/` isteğe bağlı yerel registry sağlayıcısı, yol indeksi ve oturum yaşam döngüsünü taşır.
- `Wpf/`: tek arayüz, XAML, sistem diyalogları, açık kullanıcı isteğiyle pano/Explorer.

Tarama akışı `NativeScanService → VerifiedScan → ScanRun`. İlk tarama ve ölçüm `ScanRun`, paralel doğrulama ve hedefli yenileme `ScanRecovery` partial sınıfındadır. `DirectoryPass` sınırlı kuyruk, DFS ve referanslı parent lease kullanır. Alt ağaç bitmeden parent handle kapanmaz; no-follow/no-recall ve dosya/klasör kimliği kontrolleri korunur.

`FileObservation` bütün dosyaların oturumluk kısa kaydıdır. Toplamlar/top-K snapshot'lardan yeniden kurulur. Çoklu kökte adaylar birleştirme bitene kadar tutulur; taşıma nedeniyle bayat satır çıkarılırsa ilk K dışındaki sağlıklı adaylar bellekten tamamlanır. Normal kökler diskten yeniden okunmaz. İlk tarama sonrası en fazla iki hedefli yenileme turu vardır; model atomik veya sürekli izlenen bir görüntü değildir.

`MeasurementState`, `UnverifiedPaths` ve `LastObservedBytes` güncel, kısmi, bilinmeyen ve önceki ölçümü ayrı taşır. Arayüz bu durumları gösterir; dosya sistemi kurtarma kararları vermez. `ScanPhase` ilerlemede uçtan uca taşınır. Aşama süreleri koordinatörde örtüşmeyen duvar saatiyle ölçülür; işçi süreleri toplanmaz. Hizmetin toplam süresi aday hazırlığını da içerir.

## Mevcut kapsamı yeniden ölçme

1.26.0 altyapısı: `Core/RefreshIndex.cs`, açık pozitif bütçe ile istenen
gözlemleri tek oturumluk değişmez sayfalarda saklar. `ScanRequest` bütçesi
varsayılan 0'dır; WPF yalnız açık oturum tercihiyle indeks ister. Bütçe aşımı/eksik veri/
iptalde yarım payload bırakılmaz. Capture durumu hedefli yenileme izni
değildir. 1.27.0 karar katmanı aşağıdadır. Ayrıntı:
`Core/RefreshIndex.md`. Normal tarama açılışları ve hakları değişmedi.

1.27.0: `Core/RefreshPlanner.cs` seçili alanı ölç / tam kapsamı ölç / eski sonucu
koru kararını metadata üzerinden verir. Seçili ölçüm sonrası ikinci kontrol
birleştirme uygunluğunu belirler; kök kimliği, dış hard link ilişkisi ve birlikte
tutulan metadata bütçeleri denetlenir. Yürütücü 1.28.0 bölümündedir; UI bağlantısı 1.29.0 bölümündedir.
İç politika toplam süreç RAM sınırı değildir. Sözleşme: `Core/RefreshPlanner.md`.

1.28.0: `Core/RefreshExecution.cs` seçili gerçek ölçüm, kimliğe bağlı tam geri
 dönüş ve yeni nesil hazırlama API'sidir. `RefreshRebuild` yeni klasör nesneleri
 oluşturur; `ObservationAggregate` native taramayla ortak hesaptır. Handle lease'i
 Application yayınına kadar tutulmalı, hemen önce ValidateForCommit çağrılmalıdır.
 Application/WPF bağlantısı 1.29.0 ile açıldı. Çalışma alanı tahmini gerçek süreç RAM
 tavanı değildir. Hibrit sonuç tek zamanlı referans olarak kaydedilemez. Ayrıntı:
 `Core/RefreshExecution.md`.

1.29.0: `Application/WorkspaceSelectedRefresh.cs` oturumluk kapalı/64/128 MiB
tercihi ve seçili/açık klasör hedefini yönetir. `RefreshService.cs` native lease'i
aday, query, özet ve yayın doğrulaması boyunca tutar; aynı atomik işlem kullanılır.
`MeasurementProvenance.cs` satır/tooltip/F6/CSV için karma ölçüm zamanlarını açıklar.
Karma sonuç referans/karşılaştırma düğmesini kapatır; tam ölçüm yeniden açar.
İndeksi kapatmak metadata'yı bırakır; ölçümleri ve zaman niteliğini değiştirmez.
Ayrıntı: `Application/SelectedRefresh.md`.

Mevcut kapsamı yeniden ölçme, `Application/WorkspaceRemeasure.cs` içinde ayrı
bir sonuç değiştirme işlemidir. Sonucun kökleri/hariçleri yakalanır; hizmet,
filtre/sunum ve özet ayrı hazırlanır. Başarıda yeni nesil birlikte yayımlanır;
iptal, hata veya kök kimliği uyuşmazlığında eski nesneler ve ölçüm zamanı kalır.
Inventory yalnız başarılı değiştirmede yeni sonuca bağlanır. Core'a sürekli
dosya indeksi eklenmedi. Normal yeni tarama ve mevcut kapsam yenileme farklı
kullanıcı eylemleridir; düzenlenebilir gelecek kapsamı yenilemeden etkilenmez.

## Tarama farkı

`FolderMeasurements` tamamlanan taramanın klasör yollarını, kapsamını ve boyut
toplamlarını sürümlü bir yerel JSON dosyasına alır. `FolderComparison` kapsamı
eşleştirir, belirsiz alanlarda fark üretmez ve en büyük 100 doğrulanmış farkı
sınırlı bir kuyrukla seçer. WPF yalnız açık kaydetme ve açma eylemlerini çağırır.
Karşılaştırma ve gezinme işlemleri arka planda mevcut tarama verisini kullanır.
Biçim 2 köklerin sabit tarama tanıtıcısından alınan Windows birim kimliğini taşır. Eski biçim 1 uyarıyla açılır.
`CompactMeasurementFile` yeni .yereldisk kapsayıcısını akış halinde okur ve yazar.
Açma işlemi kapsayıcıyı dosya içeriğinden tanır. İki JSON biçimi de desteklenir.
Saklanan dosya 128 MiB ile sınırlıdır. Yollar UTF-16 olduğu için açılmış veri
`FolderMeasurements.ExpandedLimit` ile bunun iki katına, 256 MiB'a kadar izinlidir;
böylece uzun yollarda kapasite 1.19.1 JSON'unun altına düşmez.

## Güncel test girişi

1.18.0 isteğe bağlı C1 bileşenleri: `InventoryModels` değişmez kaynak snapshot'ı
ve yalnız gözlenen güvenli klasörlerden kurulan yol indeksidir.
`RegistryInventoryProvider` dört kaynak/dört değer için kademeli ve bütçeli okuyucudur;
`WindowsInventoryRegistryBackend` no-follow/salt okunur Win32 sınırıdır ve native
shim ile sınanır. `InventoryController` açık eylem, scan/nesil/iptal/unutma ve
varsayılan kapalı rapor seçimini yönetir. WPF okuma yapmaz; düğme/gösterim sağlar.
Yeni NuGet paketi yoktur; Core kaynak/DLL aynı kalır. Gerçek kurulum listesi
geliştirme testlerinde okunmaz. Yanlış/eski/eksik kayıt güncel kullanım sayılmaz.
CSV'nin opt-in metadata'sı yalnız rapor satırlarıyla ilgili ilişkileri, en fazla
4096 kayıtla yazar; 19/10 veri sütunu değişmez. Rapor, canlı ipuçları unutulsa da
isteyerek yakalanmış snapshot'ını korur; güvenli bellek sıfırlama garantisi yoktur.
Kapsam ve kanıt: `../YEREL-UYGULAMA-ILISKISI-PLANI.md` ve
`../Dogrulama/Uygulama-Iliskisi-1.18.0-2026-11-02/RAPOR.md`.

Kaynak klasöründe:

```powershell
.\Dogrula.cmd
.\Dogrula.cmd -Native
.\Dogrula.cmd -All
.\Dogrula.cmd -All -List
```

PowerShell'de `& '.\Dogrula.ps1'` de kullanılabilir; yürütme ilkesi engelliyorsa CMD başlatıcısını kullanın. Normal paket Application, özet, kimlik kapasitesi, aday açıklamaları, isteğe bağlı kayıt ilişkisi, tarama karşılaştırması ve ilgili arayüz kontrollerini kapsar (1609 kontrol, 1.30.2). Native paket hard link/junction/ACL/NTFS akışlarını ve kritik motor karşı örneklerini kapsar (195 kontrol). Her koşu güncel kaynağı ayrı ürün klasörüne derler; kurulu ana dosyaları değiştirmez. SDK/derleme hataları FAIL, ayrı ortam kontrolünde kullanılamayan özellikler SKIP olur. Çıkış kodu 0=seçilenlerin tümü geçti, 1=hata, 2=atlanan kontrol var. Seçilmeyen paketler ayrıca belirtilir, geçmişte geçmiş sayılmaz.

Test kaynakları `../Dogrulama/Guncel/Tests/` altındadır. Koşu/kanıt düzeni ve kapsam için `../Dogrulama/Guncel/README.md` okuyun. Testlere ulaşılamayan özel sistem dosyaları, gerçek bulut sağlayıcısı, fiziksel farklı DPI ve bütün tarihsel testler otomatik olarak dahil değildir.

## Paketleme ve geçmiş

Çalıştırılabilir paket sekiz EXE/DLL/JSON dosyasından oluşur; liste üst klasördeki OKU-BENI.txt içindedir. Kaynak ZIP'i için `Core`, `Application`, `Wpf`, manifest, derleme betikleri ve NuGet.Config gerekir. Doğrulama komutunu da paylaşacaksanız `Dogrulama/Guncel` kaynaklarını uygulama köküne göre aynı düzende ekleyin. `Derleme`, `bin`, `obj`, `.build-home`, `.packages` ve `Dogrulama/Guncel/Kosular` kaynak ZIP'ine gerekli değildir.

`Derle-Wpf.ps1` eski komut için yönlendirmedir; ikinci ürün oluşturmaz. Tarihsel raporlar `../Dogrulama` altında korunur. Önceki README ve kullanıcı rehberleri `../Arsiv/Belgeler/2026-10-25-Test-Duzeni-Oncesi/` içindedir. WinForms ve diğer geri dönüş ZIP'leri `../Arsiv/Yedekler/` altındadır; eski doğrudan yollar tarihsel kayıttır. Hiçbir tarihsel kurulum/klasör taşıma betiğini yeniden çalıştırmayın.

1.10.1 kaynak kullanımı raporu: `../Dogrulama/Kaynak-Kullanimi-1.10.1-2026-10-26/RAPOR.md`. Normal dosya kimlikleri için kapasite ön rezervi eklendi; ölçüm ve onarım kuralları aynı. Kıyaslar WPF dahil tüm süreç veya soğuk disk ölçümü değildir.

1.10.2 bağımsız K1 denetim düzeltmesi: `Core/IdentityCapacity.cs` ilk rezerv tahminini sınırlar; kayıt sayısı sınırlanmaz. Normal testlere 10 kapasite regresyonu eklendi. Rapor: `../Dogrulama/Kapasite-Denetim-Duzeltmesi-2026-10-26/RAPOR.md`. 1.10.1 performans rakamları bu sürüme otomatik taşınmaz.

1.11.0 aday açıklamaları: `Core/ReviewEvidence.cs` konum/yapı eşleşmesini ve yalnız tutulan dosya listesinden ad/uzantı ipuçlarını taşır. `FileHints.RiskFor` ile dosya açıklaması aynı tür eşlemesini paylaşır. İçerik veya kullanım teşhisi yapılmaz; ipucu bulunmaması güvence değildir. Örnekler tür başına bir, en çok dörttür. Application göreli örnekleri ve kapsam sınırlarını ayrıntı/CSV'ye yansıtır; CSV'nin ilk 15 sütun sırası korunarak 16. sütun eklenmiştir. Tür hücresi karar koşulu ile amaç kategorisini birlikte gösterir.

25 aday örneği ve olumsuz sınırlar kalıcı Review paketinde sınanır. Tarama/native motoru değiştirilmedi; Scanner.cs içinde yalnız FileHints bölümü değişti. Normal 287 ve ayrıca eski dosya açıklamalarıyla 77 uyumluluk kontrolü geçti. Bu sürümde native grup tekrar koşulmadı ve bağımsız denetim yapılmadı. Rapor: `../Dogrulama/Inceleme-1.11.0-2026-10-26/RAPOR.md`.
1.12.0 kapsam tercihi: `Core/ScanExclusions.cs` değişmez yerel yol kurallarını normalize eder. Kök ve kapsam dışı yollar reddedilir; iç içe kurallar sadeleşir. Girdi hedefleri açılmaz. Ebeveyn/yaprak adı sözlükleri ilk tarama, doğrulama parmak izi ve hedefli yenilemede aynı atlamayı uygular; giriş başına tam yol metni üretmez. Hariç tutulan hedefe ait kayıt, kimlik veya hard link tahsisi oluşturulmaz. Mevcut no-follow ve kök kimliği kontrolleri korunur.

`ScanRequest` tercihleri kopyalar; sonuç `ExcludedPaths` listesini saklar. Ölçülen üst klasörlerde ve adaylarda `ExcludedSubtrees` ayrı bir kapsam işaretidir; intentional atlama erişim hatasına veya sıfır boyutlu satıra dönüşmez. Application özet/F6/CSV'yi ölçülmüş sonucun tercihlerinden üretir; CSV üstbilgisi tarama köklerini, hariç tutulan ve doğrulanamayan yolları görünüm filtresinden bağımsız taşır. WPF kapsam penceresi iki listeyi yalnız kabul edilirse ana modele geçirir. Kurallar yola bağlıdır, fiziksel kimliğe değil; bu bir güvenlik sınırı veya sürekli izleme değildir.

Yeni kalıcı paketler: Exclusions (yerel fixture ve sunum), ExclusionsUi (iki tema/boyut ve kapsam düzenleme), ExclusionsNative (hard link/junction/ACL). Ayrıntı ve ham koşular için `../Dogrulama/Haric-Tutma-1.12.0-2026-10-26/RAPOR.md`.
1.13.0 görsel dağılım: `Application/SpaceDistribution.cs` seçili klasör ve uygulanmış sorgu satırlarından en büyük 12 eşleşen alt klasörü sınırlı ara listeyle seçer; kalan eşleşenler, arama dışı ve doğrudan veri için en fazla üç grup üretir. Toplam en fazla 15 sunum kaydıdır. Bilinmeyen çocukların kalan gözlemleri doğrudan veriye atanmaz; bilinmeyen/tutarsız toplamların payları gösterilmez. Payda arama sonucu değil seçili klasörün ölçülen mantıksal toplamıdır. Yüzdeler fiziksel alan veya geri kazanılabilir alan değildir.

Hazırlık yalnız grafik istendiğinde, mevcut query ile aynı iptal/sürüm kontrolü altında arka planda çalışır. Mod değişiminde ve yeni taramada eski grafik bırakılır. `Wpf/DistributionView` yalnız bu küçük modeli çizer, seçim/gezinmeyi mevcut WorkspaceViewModel'e iletir. Tablo/CSV tam uygulanmış sorgu satırlarını korur; CSV grup barlarını satır saymaz. Grafik görünümünde genel toplam kartları, küçük pencerede ayrıca yinelenen sayfa başlığı kaldırılır; tarama özeti korunur. Core ve native tarama kodu bu tur değişmedi.

Kalıcı Distribution ve DistributionUi paketleri hesap/filtre/CSV, 100 bin klasörde nesne/tahsis sınırı, iki tema/boyut, ilk çubuğun görünürlüğü ve seçim/gezinmeyi sınar. Kaynak kullanımı örneği tüm uygulama/disk benchmark'ı değildir. Rapor: `../Dogrulama/Dagilim-1.13.0-2026-10-26/RAPOR.md`.
1.14.0 sınıflandırma A+B: `ObservedFileEvidence` son `FileCandidates` snapshot'larını kök/çapraz kök doğrulama sonrasında ve snapshot bırakılmadan özetler. Yalnız risk bulunan owner için dört tür sayacı ve tür başına tek mevcut ad örneği saklar; yeni I/O veya dosya başına tam yol/UI nesnesi yoktur. Bellek riskli owner sayısıyla büyür; sabit toplam bellek iddiası değildir. Unknown/Previous, unverified, kapsam dışı, canonical olmayan ve hariç gözlemler süzülür. `ReviewFileEvidence` bu özetin canlı Parent zincirinden adayları besler; eski modelde retained-list fallback açık `FileClueSource` etiketi taşır. `ReviewUsageState.NotExamined` amaç ilişkisini aktif kullanım kanıtından ayırır. Application aynı ilişki/kullanım/kapsam bilgisini yan panel, F6, önizleme ve CSV'de üretir. CSV 19 alanlı; ilk16 veri konumu korunur.

NativeTraversal/ScanRun/ScanRecovery/DirectoryPass değiştirilmedi. `VerifiedScan.Merge` özetleme yaşam döngüsü ekler. `CanUsePath` kapsam ve exclusion kontrollerinden sonra belirsiz yol listesi boşsa erken döner; dolu listede eski ata kontrolü korunur. Terra P2 düzeltmesi 14 hedefli kontrolde doğrulandı. Güncel All: 526 normal + 117 native = 643 PASS. Rapor: `../Dogrulama/Siniflandirma-1.14.0-2026-10-27/RAPOR.md`. Kullanıcı A+B'yi onayladı; envanter/proje okuma aşamaları uygulanmadı.
1.14.1 tablo sunumu: `ReviewTableText` mevcut RuleId, tür, ölçüm ve kanıttan kısa amaç/sinyal/ilişki-kullanım/etki üretir; yeni sınıflandırma veya I/O yoktur. `RowValues` aynı metinleri hücre ve sıralamaya verir. WPF dört varsayılan sütunda çok satırlı şablonlar, otomatik satır yüksekliği ve piksel kaydırmayı kullanır; sanallaştırma korunur. Uyarı sıralaması silme güven puanı değildir. Teknik sütunlar önceki tür/dayanak/yolu gösterir; F6/CSV tam içeriği korur. Core kaynak ve DLL aynı kaldı; 568 normal PASS, native tekrar koşulmadı. Rapor: `../Dogrulama/Tablo-1.14.1-2026-10-27/RAPOR.md`.
1.15.0 kullanım: `ReviewGuidance` Application katmanında mevcut kurallardan kısa ilk
adım ve ayrıntılı kontroller üretir. Korunan veri / eksik kapsam / tür ipuçları
korunur; sınıflandırmayı veya dosya sistemini değiştirmez. CSV 19 alanlıdır; mevcut
inceleme alanı yeni kontroller ile özgün öneriyi birlikte korur. Tablo ortak
kullanım cümlesini sayfa başlığında tutar, eksik dayanağı satırda ayrıca belirtir.
Amaç/etki tek satır önizleme, sinyal/ilk adım sarılabilir; tam metin tooltip/F6'dadır.
Normal katalog 611 (ReviewGuidance 31, ReviewTable 54), native 117.
Rapor: `../Dogrulama/Kullanim-1.15.0-2026-10-31/RAPOR.md`.

1.16.0 diğer alanlar: `Application/UnrecognizedAreas` yalnız mevcut scan metadata'sı
ve tüm kural eşleşmeleriyle ayrık bir frontier hazırlar. Kural eşleşmeleri ve
unsafe / Unknown / Previous dallar ataları böler; bilinen alt ağaç yeniden
etiketlenmez. Seçili kökler çocukluysa bir kez açılır, frontier altındaki torunlar
tekrar satır olmaz. Köklerin / bölünen ataların kendi dosyaları listeye dahil
satır değildir; kapsam bunu ve Büyük dosyalar listesinin sınırını açıklar.
Hazırlık ilk kullanımda arka plandadır, iptal destekler; cache yalnız o scan'e
ait FolderEntry referansları tutar. Yeni tarama / superseded query eski cache'i
kullanamaz. Mode'ların arama/sıralama/seçimi ayrıdır; kind filtresi/not yalnız
eski adaylar içindir. CSV immutable snapshot'ta mode'u taşır: diğer alanlar10,
eski adaylar19 sütun. UI küçük Review penceresinde yinelenen kök özetini kaldırır,
kapsam sayıları kısa uyarıda ve tam F6 metninde korunur. Core kaynak/DLL aynı;
yeni I/O/registry/process/content/network yok. Normal katalog681 / native117.
Kanıt: `../Dogrulama/Diger-Alanlar-1.16.0-2026-11-01/RAPOR.md`.

1.16.1 doğruluk örnekleri: `Dogrulama/Guncel/Tests/ClassificationCorpus/Cases.json`
44 sentetik metadata senaryosu, dokuz tema ve gözden geçirilebilir beklenti içerir.
Facts alanı ürüne verilmez; paylaşılan / bırakılmış projelerin aynı gözlenen
metadata ile kullanım belirsizliği üretmesi korunur. Her örnek CSV matrisinde
ayrı satırdır; corpus SHA256 kaydı vardır. Gerçek etiketli kullanıcı veri seti veya
genel güvenli silme doğruluk oranı değildir; README kapsam ve bakım ilkesini açıklar.
`ReviewEvidence` retained fallback artık yalnız exclusions olduğunda da CanUsePath
kontrol eder. Final observed metadata yolu aynı. Native traversal kaynakları aynı;
Core DLL sınıflandırma guard'ı nedeniyle değişti. Application `ReviewRiskText`
çevrilen dört bitin dışındakini açık ek tür olarak korur. Yeni tespit türü,
registry/envanter veya içerik okuma eklenmedi. Normal729 / Native117 katalog.
Kanıt: `../Dogrulama/Dogruluk-1.16.1-2026-11-02/RAPOR.md`.

1.17.0 filtre/klavye: `QueryFilterCounts` aynı filtre geçişinde Available, BySize,
ByKind, BySearch üretir; her gizli kayıt ilk etkin nedenine yazılır. VM AppliedQuery
ile birlikte yayınlar ve mode/browse/scan geçişinde bırakır. Sayaç kaynağı mevcut
uygun listedir; tüm klasör / dosyaların veya geri kazanılabilir alanın hesabı değildir.
Review footer gösterilen / uygun / filtrelenen sayıyı, tooltip nedenleri gösterir;
CSV immutable metadata'ya aynı uygulanmış sayıları kopyalar. ClearReviewFiltersAsync
pending sorguyu iptal edip güncel arama, ortak minimum ve yalnız bilinen modda tür
tercihini temizler; scan hizmeti çağrılmaz. ResultsGrid PreviewKeyDown yalnız
Enter/normal modifier/uygun FolderEntry satırından ortak EnterFolderAsync yoluna
gider. Başlık, başka kontrol, bilinen aday ve unsafe/Unknown/Previous engellenir.
Core ve tarama/classification değişmedi. Normal778 / Native117 katalog.
Rapor: `../Dogrulama/Filtre-Klavye-1.17.0-2026-11-02/RAPOR.md`.

1.29.2: Yeni tam tarama editable kapsamı baştan tarar; Tümünü yeniden ölç
sonucun kapsamını koruyan replacement işlemidir. Klasör yenileme hedefi görünür;
kök düğmesi Tüm kapsamı yenile der. Core Full sınırı ScanProgress.FullRefreshReason
ile gerçek kararı bildirir; Application bunu Türkçe açıklamaya çevirir. Bu alan
yalnız tanıdır; planlayıcı, kimlik/pin/bütçe ve yayın kuralları değişmedi.

1.29.3: ObservationAggregate yalnız gerçek isim sayısı / liste sınırı /32768
ile sınırlı aday-kuyruğu ilk rezervi yapar; top-K algoritması aynı. Dev liste
ayarında küçük/boş girdiye aşırı rezerv yapılmaması AccountingOracle'da sınanır.
Dogrulama/Olcum-Araci/Run.ps1 geliştirici ölçümüdür; uygulamada sürekli izleme
açmaz. Ayrıntı aynı klasördeki README ve Bellek-Tamponu-1.29.3 raporundadır.

1.30.0: Hedef .NET 11 (`net11.0-windows`). YerelDisk kökündeki `global.json` SDK 11.0.100 /
`latestPatch` sabitler; uygun SDK yoksa derleme başka bir ana sürüme sessizce geçmez.
Kaynak davranışı 1.29.4 ile aynıdır. Rapor: Dogrulama/Claude-Net11-1.30.0-2026-11-29/RAPOR.md.

1.30.1: Fare tekerleği adımı Windows satır başına 12 px (varsayılan 3 satır = 36 px; önceki 24 px).
En küçük pencerede kapsam uyarısı görünürken sayfa başlığı gizlenir; tablo yaklaşık 1,5 yerine en az 3 satır kalır.
Takma (SUBST) sürücü seçilirse tarama nedeni açıkça söyler. Dogrulama/Claude-Genis-Denetim-1.30.0-2026-12-13/RAPOR.md.


1.30.2: Kenar çubuğu sürüm kartı kompakt yükseklikte gizlenir; derlemeler DLL'leri yalnız System32'den yükler
(DefaultDllImportSearchPaths); kullanılmayan FileEntry.Extension kaldırıldı.

1.31.0: Türkçe + İngilizce arayüz (Kaynak/Core/Localization.cs, Core/Localization/en.json ~1.100 giriş, XAML `{local:Loc}`);
kenar çubuğundaki TR / EN düğmesi pencereyi aynı modelle yeniler. Yalnız dil ve renk teması hatırlanır:
%LocalAppData%\YerelDisk-ayarlar.json (Application/AppearancePreferences.cs; yol veya tarama verisi içermez, açılışta yazılmaz, Varsayılanlara dön siler).
Bu sürüm 1.30.3 denetim düzeltmelerini ve .NET 11.0.1 çalışma zamanını da içerir (1.30.3 ayrıca yayınlanmadı).
Dil mimarisi: Dogrulama/Dil-Ingilizce-Pilot-2026-12-14/RAPOR.md.

1.30.3: Dış gözle (Gemini) bulunan ve doğrulanan düzeltmeler: Ayarlar'dan tarama başlatırken pencere kapanırsa
ObjectDisposedException engellendi; harfe duyarlı klasörde atlanan kardeşin satırı korunur (UnknownChild Ordinal);
sürücü kökü adı, Limited envanter okunabilirliği, boyut/yüzde sınır yuvarlaması; bozuk profil dosyasıyla Hatırla
kapatma; CSV atomik yazma ve üstbilgi ipucu; yenileme sayaçları; FileStandardInfo tembel okuma; ReferenceLibrary bulut
bayrakları. Paket .NET 11.0.1 ile üretilir (GitHub kopyasında). Rapor: Dogrulama/Claude-Genis-Denetim-1.30.0-2026-12-13/
GEMINI-BULGULARI-DOGRULAMA-VE-DUZELTME.md ve Dogrulama/Gemini-Duzeltmeleri-1.30.3-2026-12-13/.
