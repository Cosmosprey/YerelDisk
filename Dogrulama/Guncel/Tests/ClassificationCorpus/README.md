# Sınıflandırma karşı örnekleri

02.11.2026 — v1, 44 sentetik metadata senaryosu. Bu dosyalar geliştirici
doğrulaması içindir; normal YerelDisk uygulaması bunları yüklemez veya okumaz.

`Cases.json` beklenen sonuçların gözden geçirilebilir kaydıdır. `Facts` yalnız
senaryoda bilinen olayı anlatır; uygulamanın bulduğu kanıt değildir ve ürün
metotlarına verilmez. Örneğin aynı Gradle konumu hem kullanılan hem bırakılmış
bir proje senaryosunda aynı belirsiz kullanım sonucunu üretmelidir. Bu ayrım
uygulamanın göremediği durumu tahmin etmiş gibi sunmasını engeller.

## Alanlar ve kapsam

- `Id`, `Theme`, `Facts`: kimlik, değerlendirme grubu ve fixture senaryosu.
- `Path`: test kullanıcısı / konumları; `$HOME`, `$LOCAL`, `$DATA`, `$WINDOWS`
  yalnız test harness'inde genişletilir. Kullanıcının gerçek yolu kullanılmaz.
- `Rule`, `Kind`, `Risks`: beklenen amaç kuralı, karar koşulu ve isim/uzantı riski.
  Rule yoksa eşleşme beklenmez; bu, gereksizliğe dair bir etiket değildir.
- `Files`, `Markers`: in-memory dosya / klasör metadata'sı. İçerik oluşturulmaz,
  okunmaz ve gerçek kullanıcı diski taranmaz. `Unverified` dosya kimliği belirsizdir.
- `Source`: `final`, `retained`, `empty-final`. Final gözlemler top-K listesinden
  bağımsız; empty-final bayat retained risk adını belirleyici kanıt saymaz.
- `Excluded`, `Unverified`, `Partial`, `ScopeChanged`, `Cancelled`: kapsam ve
  ölçüm koşulları. Hariç ad, pozitif risk kanıtına dönüşmemelidir.
- `Consequence`, `Guidance`, `Signal`: kaybolmaması gereken sonuç / kontrol / uyarı
  anlamları. Ürün çıktısından otomatik üretilen bir altın etiket yoktur.
- `FutureRisk`: yalnız sunum dayanıklılığı testi. Bugünkü motorun üretmediği
  enum bitini mevcut modele ekler; gerçek bir yeni tespit kabiliyeti değildir.

Dokuz grup: paylaşılan kullanım, kaldırılmış uygulama, karışmış kişisel veri,
korunan alan, yanıltıcı ad/konum, yapı benzerliği, kapsam/gözlem, kültür ve harf,
geleceğe uyum. Çıktı: `matrix.csv` (tek senaryo başına bir satır), `corpus.txt`
(örnek kümesi hash'i ve kapsam), `results.txt` (44 senaryonun sonucu).

## Kabul ve sınır

Yeni örnek eklerken önce gözlenebilir veriyi ve testin dışarıdan bildiği olayı
ayırın. Beklentiyi ürünün o anki çıktısına göre değiştirmeyin; nedenini açıklayın.
Yanlış amaç, kaybolan kişisel veri riski, korunan alana temizlik yönlendirme,
kapsam dışı kanıt ve bilinmeyeni kesinmiş gibi sunma ayrı hata sınıflarıdır.
Yeni bir dosya adının gerçek biçim/içerik kanıtı olmadığını koruyun.

Bu küme bağımsız etiketlenmiş gerçek kullanıcı verisi değildir. 44/44 geçmesi
genel doğruluk, precision/recall veya güvenli silme yüzdesi vermez. Kural kapsamı
dışında kalan taşınmış / portable konumlar burada özellikle gösterilebilir;
amacı bilinen bir fixture'ın kural bulamaması ilan edilen destek sınırıdır.
Gerçek kullanıcı doğrulaması ve yeni bilgi kaynakları ayrı çalışmadır.

Çalıştırma: ana geliştirici girişi `Kaynak/Dogrula.cmd` veya `-All`.
Geçmiş başarısız baseline ve düzeltme karşılaştırması:
`Dogrulama/Dogruluk-1.16.1-2026-11-02/`.
