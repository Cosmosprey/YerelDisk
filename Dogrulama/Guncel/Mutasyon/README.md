# Kontrollü hata deneyi

Bu geliştirici aracı testlerin bazı kritik hataları gerçekten yakaladığını
sınar. Uygulamaya yeni özellik eklemez ve kurulu EXE/DLL'lere yazmaz.
PowerShell **7** ve yerel .NET SDK gerekir. Normal `Dogrula.ps1` PowerShell
5.1 desteğini korur. NuGet kaynakları kapalı; yeni dış paket bağımlılığı yok.

YerelDisk klasöründe, PowerShell 7 ile:

```powershell
& .\Dogrulama\Guncel\Mutasyon\Run.ps1
& .\Dogrulama\Guncel\Mutasyon\Run.ps1 -Only M01,M03
& .\Dogrulama\Guncel\Mutasyon\Run.ps1 -KeepWork
```

Önce değişmemiş kaynak kopyası derlenir; eşlenmiş testlerin hepsi bu sağlam
üründe geçmelidir. Sonra her varyant için ayrı kopyada tek katalog değişikliği
uygulanır. Kaynak dizesinin eşleşme sayısı kontrol edilir; kaynak değişirse
eski yamayı sessizce uygulamak yerine durur. Derleme kopyası üst dizindeki
geliştirici test ayarlarını devralmaz. Test DLL'lerinin bağımlılık hash'leri,
o varyantın ürün DLL'leriyle karşılaştırılır. Üretim/test kaynakları ve kurulu
sekiz uygulama dosyasının başlangıç/bitiş bütünlüğü kontrol edilir.

## Sonuçların anlamı

- **KILLED:** Bozulmuş ürün derlendi; test süreci çıkış 1 verdi ve katalogda
  adı yazılı beklenen kontrol başarısız oldu. Rasgele exception yeterli değildir.
- **SURVIVED:** Bozulmuş ürün bütün eşlenmiş kontrolleri geçti. İncelenmesi
  gereken test boşluğudur; değiştirilmemiş uygulamada aynı hata bulunduğunu göstermez.
- **INVALID / TIMEOUT / INCOMPLETE / SKIPPED / UNEXPECTED_FAILURE / ERROR:**
  Yakalama başarısı sayılmaz. Baseline hatası da çalışmayı geçersiz kılar.
- Çıkış 0 yalnız seçilen varyantların tamamı KILLED olduğunda verilir.

Sonuçlar `../Mutasyon-Kosular/<koşu>/` altında saklanır. `summary.json`, katalog
kopyası, kaynak/test/kurulu ürün hash'leri ve her varyantın derleme/sonuç günlükleri
korunur. İşlem başına varsayılan 120 saniye zaman aşımı vardır; yalnız aracın
kendi başlattığı süreç ağacı durdurulur. Windows gerekli dosya sistemi özelliğini
sağlayamıyorsa sağlam baseline geçmez; bu bir mutant yakalaması sayılmaz.

Beklenen hata kanıtı kaydedildikten sonra üretilmiş fixture'lar Geri Dönüşüm
Kutusu'na taşınabilir. Tüm deney başarılıysa kaynak/derleme kopyalarını içeren
`own-fixtures` da kutuya taşınır; `-KeepWork` bunu engeller. SURVIVED, beklenmeyen
hata ve eksik koşularda çalışma kopyaları tanı için korunur. Kalıcı silme yoktur.

## Kapsam ve sınır

Katalog; küçük girdide bütün liste sınırını rezerve etme, hard link alanını çift sayma, top-K yönü, yol öneki sınırı, dış alanla
ortak kimlik, geç iptal, son lease doğrulaması, özgün/gelecek kapsam karışması,
OOM'un tam taramaya dönüşmesi ve gerçek WPF inceleme hücresinde zaman niteliğinin
kaybını kapsar. Her varyantın beklenen başarısız kontrolü açıkça belirtilir.

Bu seçilmiş on hata bir genel mutation coverage yüzdesi değildir. Eşlenmiş
testten kaçmak, bütün diğer testlerden de kaçtığını kanıtlamaz. Mutantlar yalnız
tanımlı yanlış davranış örnekleridir; tüm olası kod değişikliklerini temsil etmez.
AccountingOracle ayrıca 64 sabit tohumlu sentetik örnekte bağımsız aritmetik
beklentileri sınar; gerçek disk, kullanıcı verisi veya ML doğruluk veri seti değildir.

M11, taşınmış tek kimliğin elenen gözlemini yeniden toplamlara ekleyen bozuk varyanttır. Yeni bağımsız sayım kontrolü bu hatayı yakalamalıdır.
