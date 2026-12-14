# Yerel kaynak ölçümü

PowerShell 7 ve .NET SDK ile YerelDisk klasöründe:

```powershell
& .\Dogrulama\Olcum-Araci\Run.ps1
# Aynı fixture üzerinde eski/yeni sırası dönüşümlü eşlenmiş karşılaştırma:
& .\Dogrulama\Olcum-Araci\Run.ps1 -CompareProductDirectory 'aday-klasoru' -Workers 4 -Workloads many -Operations scan,selected-small,selected-half,remeasure
```

Varsayılan: 50.000 küçük gerçek dosya / 1.013 klasör ve 32 adet 1 GiB seyrek
dosya. Seyrek dosyalar büyük mantıksal boyut için ayrılmamış aralık kullanır;
gerçek büyük video okuma/yazma testi değildir. İlk grup yalnız 1–31 bayt içerir;
Yalnız seçili senaryoların kullandığı veri kümeleri oluşturulur: `-Workloads many`
seyrek dosya oluşturmaz, yalnız sparse seçimi küçük dosya ağacını oluşturmaz.
Ortak ısınma için 100 küçük dosya vardır. Yeniden kullanılan fixture istenen
kümeleri içermelidir; özet sayıları oluşturulan veri kaydından alınır. Seyrek
dosyalar Explorer/Geri Dönüşüm Kutusu'nda mantıksal 32 GiB olarak görünebilir.
NTFS metadata alanı ve derleme çıktıları ayrıca alan tüketir. Üretim yalnız yeni
`Dogrulama/Olcum-Kosular/<koşu>/own-fixtures` altında yapılır. Kullanıcı C: taraması,
registry incelemesi veya sistem cache temizliği yapılmaz.

1/4/8 işçi, indeks kapalı/128 MiB: iki veri kümesinde tam tarama; ayrıca %10/%50
alan yenileme, kökte tam yenileme, indekssiz tam geri dönüş ve atomik tam yeniden
ölçüm. Her yapılandırma üç tur, turlar arasında ters sıra. Her örnek ayrı bir
süreçte aynı ayarda küçük ısınma taramasından sonra ölçülür. Dosya sistemi cache'i
sıcaktır; HDD/soğuk cache veya Windows genelindeki kaynak tüketimi ölçülmez.
Refresh başlangıç taraması ölçüm dışında, eski sonuç çalışma belleğinde tutulur.
Test dosyalarındaki kontrollü boyut değişiklikleri ölçüm dışında yapılır ve
sonunda geri alınır. Toplam / dosya sayısı / tam veya karma zaman / fallback nedeni
beklentisi doğrulanmayan ölçüm kabul edilmez. WPF çizimi ve fiziksel DPI ölçülmez;
aynı Application view-model ve native hizmetler çalışır.

Süre, süreç CPU zamanı, GC tahsis/duraklama ve 50 ms örneklemeli managed heap /
private bytes / working set kaydedilir. Örneklemeli tepe kısa sıçramaları kaçırabilir.
Ölçüm iş parçacığının maliyeti süreç CPU/tahsis sayısına dahildir. Tam GC yalnız
işlem öncesi ve sonrasında yapılır; zamanlanan işlemin ortasında zorlanmaz.
`retained_managed_bytes` model açıkken GC sonrası canlı managed bellektir;
working set / private bytes farklı kavramlardır. Eski neslin zayıf referansı
bekleme ve GC sonrasında kontrol edilir; tek bir canlı referans bir sızıntı ispatı
değildir. Native süreler alt taramanın süreleridir, bütün yenileme işlemini bölmez.

`GetProcessIoCounters` süreç I/O muhasebesidir; fiziksel SSD/NAND trafiği değildir.
Read ve Other ayrı tutulur. `physical_ssd_bytes_read` bilerek `null` kalır.
İndeksin MetadataBytes değeri muhafazakâr retained veri hesabıdır; süreç RAM sınırı
değildir. Toplam tahsis, canlı heap, örneklemeli tepe ve indeks hesabı karıştırılmaz.

- [Windows I/O counters](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-getprocessiocounters)
- [GC allocation counter](https://learn.microsoft.com/en-us/dotnet/api/system.gc.gettotalallocatedbytes)
- [Sparse file operation](https://learn.microsoft.com/en-us/windows/win32/api/winioctl/ni-winioctl-fsctl_set_sparse)

Ham JSON/CSV, ürün ve ölçüm kaynağı hash'leri koşu dizininde kalır. Varsayılan
başarılı fixture temizliği yalnız Geri Dönüşüm Kutusu'na; `-KeepFixtures` korur.
Başarısız örnekler tanı için bırakılır. Kaynak/kurulu uygulama değiştirilmez.
`-ProductDirectory` ayrı derlenmiş adayla aynı karşılaştırmayı yapabilmek içindir.
Sonuçlar tek bilgisayardaki kontrollü örneklerdir; genel hız garantisi değildir.
Karşılaştırmada her çiftin toplamları, sayı/boyut sırası ve bütün dosyalar listede
tutuluyorsa yol/alan/uyarı/ipucu hash'i eşleşmelidir. K sınırındaki eşit boyutlu
dosyaların paralel geliş sırası farklı olabilir; kesilmiş listede boyut hash'i
kullanılır. `-FileLimit 10000` küçük tutulan listeyle aynı deneyi yapar.
`-ExistingFixtureRun '<koşu-kimliği>'` yalnız bu aracın ürettiği bir örneği yeniden
kullanır; boyut/marker ve gerçek üst dizinler doğrulanır. Fixture kilidi aynı
örneği iki ölçümün birlikte değiştirmesini engeller. `-KeepFixtures` açık değilse
başarılı kullanım sonunda bu eski fixture da Geri Dönüşüm Kutusu'na taşınır.
