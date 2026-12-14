# Güncel YerelDisk doğrulaması

Tek giriş: `Kaynak/Dogrula.cmd` veya `Kaynak/Dogrula.ps1`. Bu klasör geliştirici
testleridir; uygulamayı kullanmak için çalıştırılması gerekmez. Windows x64,
.NET 11 SDK (global.json: 11.0.100, latestPatch) ve WindowsDesktop referansları gerekir. Ağdan paket indirilmez.

Kaynak klasöründe:

```powershell
.\Dogrula.cmd                 # Normal: güncel asgari kontroller Suites.psd1 içinde
.\Dogrula.cmd -Native         # Ek ortam özellikleri isteyen motor kontrolleri: asgari 201
.\Dogrula.cmd -All            # Her iki grup
.\Dogrula.cmd -All -List      # Çalıştırmadan paketleri göster
.\Dogrula.cmd -All -KeepFixtures # Başarılı testlerin örnek dosyalarını da sakla
```

PowerShell yürütme ilkesi PS1'i engellerse CMD başlatıcısını kullanın. Başlatıcı
ilkeyi yalnız kendi PowerShell süreci için ayarlar; sistem ayarını değiştirmez.
Native seçimi otomatik yükseltme istemez. Sandbox veya dosya sistemi özellikleri
testi engelleyebilir; bu her zaman yönetici olmayı gerektirdiği anlamına gelmez.

Başarılı paketlerin ürettiği `fixtures`, `own-fixtures`, `native-fixture-*`
gibi tanınan örnek dosya ağaçları Windows Geri Dönüşüm Kutusu'na taşınır.
Sonuçlar, ekran görüntüleri, CSV'ler, test/ürün derlemeleri ve hash kayıtları
korunur. Başarısız veya atlanan paketlerin girdileri otomatik temizlenmez.
`-KeepFixtures` bütün örnek girdileri saklar. Taşıma kaydı koşu klasöründeki
`fixture-cleanup.csv` dosyasındadır. Kutuya taşıma doğrulanamazsa kalıcı silme
denenmez; uyarı verilir. Alanı geri almak için kutuyu ayrıca boşaltmak gerekir.
Bu davranış yalnız geliştirici testleri içindir.

## Seçilen kapsam

| Paket | Grup | Asgari PASS | Kapsam |
|---|---|---:|---|
| AccountingOracle | Normal | 84 | Bağımsız beklenen toplamlar, hard link/disk kimliği/kimliksiz dosyalar, top-K, akışlar, iptal ve 64 sabit tohumlu metadata ağacı |
| SelectedRefresh | Normal | 48 | İndeks tercihi, scope/ayar dondurma, lease/yayın/iptal/hata/kapanış, karma zaman/CSV/referans, gerçek native UI hizmeti ve cache bırakma |
| SelectedRefreshUi | Normal | 54 | Gerçek ayar/düğme, hedef, kilitler, satır/tooltip/F6/banner, iki tema/boyut, iptal/tam kapsam ve binding |
| RefreshExecution | Normal | 43 | Gerçek seçili tarama, yeni nesil/top-K/kanıt/sayaç aktarımı, eski sonuç ve iptal, geç yayın denetimi, fallback, sayfa dilimleri ve büyüme bütçesi |
| RefreshExecutionNative | Native | 20 | Tam tarama eşliği, hard link/ADS/junction, çoklu kök, sınır aşan hareket, beklenen kök ve zaman kaydı sınırı |
| RefreshPlanner | Normal | 51 | İki aşamalı karar, sabit kapsam, kimlik/cache tutarlılığı, dış kimlik ilişkisi, seçili/eski/yeni bütçeler, iptal ve bozuk veri |
| RefreshPlannerNative | Native | 13 | Gerçek yeni/eski hard link, seçili değişiklik, hariç, çoklu kök, bilinmeyen junction ve kök değiştirme |
| RefreshIndex | Normal | 40 | Varsayılan kapalı yol, değişmez snapshot, sayfalar ve owner aralıkları, tek/global bütçe, tam sınır ve bırakma, eksik/bozuk kaynak, iptal, belirsizlik ve 100 bin benzersiz adda tahsis hesabı |
| RefreshIndexNative | Native | 20 | Gerçek tek/çoklu kök, hard link, dosya/klasör ADS, hariçler, bütçe geri dönüşü, eski ölçüm/top-K eşliği, referans gizliliği, application opt-in/default, junction belirsizliği ve iptal |
| Remeasure | Normal | 46 | Sonuç kapsamını dondurma, eski ölçümü koruma, iptal/geç yanıt/servis ve hazırlama hatası, kök/disk kimliği, normal kısmi ölçüm, query/CSV/Inventory nesli, çoklu kök gezinme, disposal ve kendi gerçek dosya ağacı |
| RemeasureUi | Normal | 39 | Gerçek düğme, iki tema/boyut, eski tablo/kartlar, ilerleme ve geç ilerleme engeli, eylem/gezinti/inceleme filtresi engeli, başarı/iptal sonrası filtre-sorgu eşliği, normal filtre değişimi, kapatma ve binding |
| ScanProfiles | Normal | 77 | Oturum / açık hatırlama, immutable kapsam, lexical yollar, ad/sayı/boyut sınırları, iki pencere birleştirmesi, taban içerikle çakışma denetimi, taslağı koruyan iki çözüm, gerçek iki süreç, kapatılmış onayın yeniden açılmaması, bozuk/kilitli kayıt, bozuk dosyada hatırlamayı kapatma ve atomik koruma |
| ScanProfilesUi | Normal | 34 | Ekle/güncelle/kaldır/kullan, iki tema/boyut, hatırlama seçimi, yazma/kapatma, mevcut sonuç koruma, çakışma eylemleri, dar görünüm ve binding |
| Appearance | Normal | 32 | Dil + tema tercih dosyası: açılışta yazma yok, yalnız iki değer (yol/tarama verisi yok), değerlerin birleşmesi, iki pencere, sıfırlama dosyayı kaldırır, bozuk/yanlış/aşırı büyük içerik varsayılana düşer ve dokunulmaz, kilitli dosya/eksik klasör/kurallara uymayan yol sessiz, klasör adındaki hedef korunur |
| AppearanceNative | Native | 9 | Aynı dosya için parent junction, dizin/junction taklidi, bulut/offline yer tutucu ve ReadData ACL koruması |
| ScanProfilesNative | Native | 14 | Kendi tercih dosyasında veri okuma, tarama metadata yetkisinin değişmemesi, parent junction/dizin/bulut kapatma koruması, ReadData ACL ve dosya bütünlüğü |
| Population | Normal | 35 | Tüm metadata / top-K ayrımı, küçük ve boş dosyalar, uzantı / alan eşliği, sürücü kökü adı ve pay sınırları, belirsiz / önceki / hariç kapsam, Diğer grubu belirsizliği regresyonu, sayı sınırı, owner / tür bütçeleri, iptal ve 200 bin sentetik girdide tahsis kontrolü |
| PopulationUi | Normal | 22 | Seçili / gezinilen klasör, iki tema / boyut, F6 kısa özeti, iki tablo ve metrikler, eksik veri, kapanış / iptal ve binding |
| PopulationNative | Native | 10 | Gerçek hard link, çoklu kök, hariç tutma, junction, ADS, hedefli onarım ve iptal; yalnız kendi girdileri |
| CompactMeasurements | Normal | 39 | JSON uyumluluğu, sıkıştırılmış kayıt, uzun yollar, bozulma, kayıt ve genişleme sınırları, kilitli hedef ve geçici dosya temizliği |
| Comparison | Normal | 70 | Kapsam, harf büyüklüğü uyarısı, birim kimliği, eski biçim, derin dal, erken yazma sınırı, gerçek örnek taramalar ve referans tercihleri |
| ComparisonUi | Normal | 52 | Referans kaydetme/açma, son referanslar, iki boyut/tema, farktan ana klasöre geçiş, eksik/önceki/hariç konum engelleri, eski sorgu yarışı, eski biçim, birim uyuşmazlığı ve hata durumları |
| Inventory | Normal | 63 | Fake/shim ile dört alan/kaynak, bütçe sınırında toplanan kayıtların korunması, bağlantı/boyut/tür sınırı, yol gözlemi, iptal/geç sonuç ve varsayılan kapalı/yalnız ilgili CSV; gerçek registry okunmaz |
| InventoryUi | Normal | 27 | İki tema/boyut, açık düğme, tablo/F6 risk/kapsamı, CSV tercihi, unutma/yeni tarama/kapatma yarışları; gerçek registry okunmaz |
| Filtering | Normal | 24 | Uygun/gizlenen kayıt ve tekil nedenler, scope sınırı, tek adımda temizleme, pending-query yarışı, scan reset ve immutable CSV |
| FilteringUi | Normal | 27 | İki tema/boyut, erişilebilir footer, gerçek düğme/routed-key eventleri, başlık/aday/ölçülemeyen satırda Enter engeli, gezinme ve binding |
| ClassificationCorpus | Normal | 44 | Gözden geçirilebilir JSON senaryoları; paylaşılan veri, yanıltıcı konum, koruma, kapsam ve bilinmeyen tür. Sentetik örnekler, gerçek doğruluk yüzdesi değil |
| OtherAreas | Normal | 40 | Ayrık alt ağaçlar, tanınan/korunan/kapsam dışı dallar, doğrudan dosya sınırı, filtre/CSV, mode yarışı, cache yenileme ve 100 bin klasör maliyeti |
| OtherAreasUi | Normal | 30 | İki tema/boyut, uyarılı dar pencerede görünür satır, kontrol gizleme, seçim/F6/CSV, gezinme, mode geçişi ve 2002 klasörde sanallaştırma |
| ReviewGuidance | Normal | 31 | Adaya özel ilk kontrol, dört tür riski, koruma/kısmi/hariç/eksik dayanak ve F6/CSV uyumu |
| ReviewTable | Normal | 58 | Satırda amaç/sinyal/etki/ilk adım, ortak kullanım belirsizliği, iki tema/boyut, bilinmeyen riskin dar tabloda/F6/CSV'de görünürlüğü ve 2006 adayda sanallaştırma |
| ReviewMetadata | Normal | 55 | K dışı tür ipuçları, son snapshot, onarım/taşıma/iptal, kanıt alanları ve çok sayıda riskli owner tahsisi |
| ReviewMetadataUi | Normal | 26 | İki tema/boyut, başlıkta kullanım belirsizliği, F6/yan panel ve 19 alanlı CSV |
| ReviewMetadataNative | Native | 6 | Hard link adları ile fiziksel sayım ayrımı, junction/ACL kapsamı ve veri koruma |
| Distribution | Normal | 45 | Paylar ve sınır etiketleri, gruplar, bilinmeyen/son gözlem, arama/CSV, gezinme ve 100 bin klasörde sınırlı sunum modeli |
| DistributionUi | Normal | 28 | İki tema/boyut, ilk çubuk görünürlüğü, kaydırma, seçim, gezinme ve tabloya dönüş |
| Exclusions | Normal | 61 | Yol sınırları, tek/çoklu kök, taşıma/yenileme, iptal, aday kapsamı, CSV ve tahsis yapmayan giriş kontrolü |
| ExclusionsUi | Normal | 26 | İki tema/boyut, kapsam listelerini düzenleme, hata, özet ve F6 |
| ExclusionsNative | Native | 9 | Hariç tutulan hard link/junction/ACL hedefleri, fiziksel sayım ve içerik koruma |
| Application | Normal | 61 | UI bağımsız akış, boyut yuvarlama sınırları, sorgu/atomik CSV rapor, seçim, iptal, kapanış durumu ve küçük gerçek fixture |
| Summary | Normal | 41 | Aşama süreleri, yerel onarım, iptal, çoklu kök, özet ve CSV |
| IdentityCapacity | Normal | 10 | Bayat kimliklerin rezervi, 40 bin ID'de büyüme, sıfır/null tahsis ve erken çıkış |
| Review | Normal | 140 | Tanıma dayanağı, alt kapsam, SDK işaretleri, dosya adı riskleri, CSV/filtre ve olumsuz örnekler |
| ReviewUi | Normal | 19 | İki tema, dar/geniş pencere, uzun yol, F6 ve aday ipuçları |
| SummaryUi | Normal | 39 | İki tema ve pencere boyutu, uyarı bandı, CSV ipucu, kapanış korumaları, boyut sıralaması, kaydırma okları ve küçük tekerlek olayları |
| Localization | Normal | 33 | Dil kataloğu: yer tutucu ve Türkçe harf denetimi, koddan/XAML'den (tüm XAML dosyaları) kataloğa ve kataloğdan koda eşlik, sarılmamış Türkçe metin taraması (yalnız ASCII yazılmış Türkçe sözcükler dahil), Türkçe varsayılanın değişmemesi, İngilizce yüzde/sıralama/çoğul biçimleri, baştaki/sondaki boşluk ve dosya iletişim kutusu süzgeci eşliği, "elle silme" uyarısının her kural/tür/risk birleşiminde Türkçe ve İngilizcede aynı sayıda çıkması, Windows dilinin L.Use ile değişmemesi, sayıya bağlı İngilizce metinlerde (1 root / 2 roots, was / were) tekil-çoğul işaretleri ve işaretsiz çoğul ad taraması |
| LocalizationUi | Normal | 38 | TR / EN geçişi: model, oturumluk listeler ve olay aboneliği korunur; İngilizce pencere, sütun başlıkları, kapsam penceresi iki boyutta kenar çubuğu sığması ve İngilizce modda tüm görünümlerde ile altı pencerede Türkçe metin kalmadığı taraması; TR→EN→TR gidiş-dönüşte yedi seçim listesi ve kişisel not kutusu dile uyar ve seçili notu korur; geçici dosyayla dil/tema kaydı (kullanıcı değişikliğinde yazılır, açılışta yazılmaz, yeniden açılışta okunur, Varsayılanlara dön dosyayı kaldırır, gerçek %LocalAppData% dosyasına dokunulmaz); İngilizce ilk açılan modelde korumalı aday + dosya türü ipuçları, tarama uyarısı, uygulama kaydı ve üç CSV çıktısında Türkçe metin kalmadığı taraması |
| Movement | Native | 20 | Kökler arası taşıma-küçülme, top-K tamamlama, gerçek hard link |
| Recovery | Native | 60 | Yenileme, kararsız ağaç, iptal, kök/klasör değişimi, harfe duyarlı kardeşler, metadata akış/fallback eşliği, ACL ve hard link |
| Regression | Native | 17 | NTFS akışları, hard link, kök/alt klasör junction yarışı |
| Errors | Native | 12 | Hata önceliği, kök hatası, iptal, çoklu kök |

Normal grupta da yalnız testin ürettiği sıradan klasörler taranır. Native grup
kendi test klasörlerinde bağlantı ve ACL değişiklikleri yapar; kullanıcının
gerçek klasörlerinde izin değiştirmez veya gerçek C:/D: tam taraması yapmaz.
Recovery içindeki 12 bin dosya kontrolü toplam eşliğini sınar; bir performans
garantisi veya kapsamlı kaynak tüketimi benchmark'ı değildir.

Bu seçim bütün tarihsel testlerin birleşimi değildir. Özellikle tüm eski WPF
akışları, geniş stres/bellek paketleri, gerçek bulut sağlayıcısı ve fiziksel
DPI/çoklu monitör doğrulaması dahil sayılmaz. İlgili alana dokunulduğunda bu
paketlere ayrıca başvurulabilir. Test kaynaklarının kökeni KAYNAK-GECMISI.csv
içindedir; aktif kopyalar Tests altındadır, tarihli klasörlere referans vermez.

## PASS / FAIL / SKIP

- **PASS:** Süreç başarılı çıktı, beklenen kapanış satırı var, FAIL/FINDING
  bulunmadı ve asgari sayıda gerçek PASS satırı üretildi.
- **FAIL (çıkış 1):** Derleme/SDK/altyapı hatası, eksik sonuç, başarısız kontrol
  veya test sırasında değişen ürün kaynağı. İzin testi geçtikten sonra gerçek
  regresyonun başarısız olması SKIP'e çevrilmez.
- **SKIP (çıkış 2):** Ayrı ortam probunda gereken hard link/junction/ACL/NTFS
  akışı kullanılamadı veya paket açıkça kontrol atladı. Atlanan paket sıfır
  geçen kontrolle ve nedeniyle raporlanır. Bu sonuç bütün seçimin geçtiği değildir.
- **Çıkış 0:** Yalnız seçilen paketlerin hepsi geçti. Seçilmeyen grup ayrıca
  NotSelected alanındadır; varsayılan komut native kontrolleri geçmiş saymaz.

Native proba ait ACL geri yüklenemezse altyapı hatasıdır; SKIP sayılmaz.
Çalıştırıcı kendiliğinden yetki yükseltmez veya SDK/iş yükü güncellemez.

## Koşu ve derleme düzeni

Her çağrı `Kosular/<tarih-saat-rastgele-id>/` altında yeni bir klasör açar.
Güncel uygulama kaynağı bu koşunun `product` klasörüne derlenir; ana EXE/DLL'ler
kurulmaz veya değiştirilmez. Testler bu ürünün DLL'lerine bağlanır. Bağımlılık
hash'leri karşılaştırılır; aynı friend assembly adını kullanan testlerin `obj`
ve çıktı dizinleri ayrı tutulur. Önceki koşudan test EXE'si kullanılmaz.

- `summary.json` / `summary.csv`: seçilenler, sonuçlar, sayılar ve nedenler.
- `InstalledPackageMatches`: test derlemesinin sekiz kurulu dosyayla eşitliği.
  False ise başarılı test kurulu EXE için kanıt değildir.
  Sonradan kurulum yapıldıysa ayrı kurulum hash kaydı eşitliği gösterebilir;
  önceki koşu JSON'u geriye dönük değiştirilmez.
- `product-SHA256SUMS.csv`, `source-SHA256SUMS.csv`: test edilen ürün/kaynak.
- `capabilities.json`: native ortam probu; native seçilmemişse bulunmaz.
- `build-*.txt`, `results/<paket>/results.txt`, `console.txt`: ham kanıtlar.
- `SON-KOSU.txt`: en son koşunun kimliği; başarılı olduğu anlamına gelmez.

Koşu klasörleri otomatik silinmez. Test verileri, günlük ve PNG'ler yalnız bu
açık geliştirici komutuyla oluşturulur; ürünün gizlilik davranışı değişmez.
Eski doğrulama ve kurulum betiklerini bu komutun yerine çalıştırmayın.

## Testlerin yakalama gücü

`Mutasyon/Run.ps1` ayrı PowerShell 7 geliştirici komutudur; normal testlerin
parçası olarak her seferinde bozuk ürün derlemez. On kontrollü semantik
hatanın testler tarafından reddedilmesini sınar. Uygulama kaynaklarına veya
kurulu dosyalara yazmaz; yalnız ayrı kopyaları bozar. `Mutasyon/README.md`.
Genel koşu başında 17 altyapı karşı örneği ve bu tablonun katalog ile tutarlılığı
kontrol edilir. Üretim kaynaklarına ek olarak test/destek dosyalarının başlangıç
ve bitiş hash'leri de karşılaştırılır; ekleme/silme/değişiklik sonucu geçersiz kılar.
AccountingOracle, motorun tam tarama sonucunu beklenen değer olarak kullanmaz;
bildirilen örneklerden bağımsız LINQ gruplama/sıralama ile sayısal beklenti üretir.
Bu, gerçek dosya sistemi testlerinin yerini almaz. Sınıflandırma doğruluğu,
fiziksel DPI/donanım çeşitliliği veya genel hata yakalama yüzdesi ölçümü değildir.