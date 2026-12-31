# UI yönergeleri

## Uygulanan görsel dil

- Lacivert navigasyon: #122032; turkuaz birincil eylem: #008580.
- Çalışma zemini: #F4F7FB; beyaz kartlar ve #E2E9F0 ayırıcılar.
- Ortak `UiColors`, `UiDesign`, `PageHeading`, `MetricCards`, `EmptyState` bileşenleri kullanılır.
- Başlıklar 23 pt; tablo satırları 10 pt / 38 px; üst bilgi ve metadata 9 pt.
- Bir ekranda tek belirgin birincil eylem bulunur. Yenileme ve ikincil eylemler beyazdır.
- Kodla üretilen SVG ikonları çözünürlükten bağımsızdır. Rastgele emoji veya bitmap ikon karışımı yoktur.
- Kartlardaki tüm sayılar servis verisinden hesaplanır; örnek veriler DMO kodu/Demo açıklamasıyla ayrılır.
- Görsel kontrolün ilk çıktısı: `screenshots/phase8-overview.png`.

Ekipman detay paneli Genel / Arızalar / Bakım / Fotoğraflar sekmelerini, QR kaydetmeyi ve
etiket önizlemesini içerir. Fotoğraf arşivi `%LOCALAPPDATA%/MaintainIQ/attachments` altında
normal uygulama ve yerel UiSmoke tarafından ortak kullanılır; dosyalar Git'e girmez.

## Navigasyon

Ana pencere bir Ribbon ve sol modül menüsü kullanır. Modüller Dashboard, Ekipman, Arızalar, İş Emirleri, Yedek Parça, Teknisyenler, Bakım Takvimi, Analiz, Raporlar, Advisor ve Yönetim olarak gruplanır. Yetkisiz modül görünmez, servis katmanı ayrıca yetki doğrular.

## Renkler

| Anlam | Renk | Hex |
|---|---|---|
| Created / nötr | Gri | `#9E9E9E` |
| Assigned | Mavi | `#1976D2` |
| InProgress | Turuncu | `#F57C00` |
| WaitingForParts | Sarı | `#FBC02D` |
| Completed | Açık yeşil | `#66BB6A` |
| Closed | Koyu yeşil | `#2E7D32` |
| Cancelled / hata | Soluk kırmızı | `#E57373` |
| Kritik | Kırmızı | `#D32F2F` |

Renk tek başına bilgi taşımaz. Her durumda metin ve ikon birlikte gösterilir.

## Öncelik

| Öncelik | İkon yaklaşımı | Görünüm |
|---|---|---|
| Low | Aşağı ok | Nötr gri |
| Medium | Eşittir | Mavi |
| High | Yukarı ok | Turuncu |
| Critical | Ünlem üçgeni | Kırmızı |

## Tipografi ve yerleşim

- Varsayılan UI yazısı 10-11 pt, ekran başlığı 18 pt, bölüm başlığı 13-14 pt.
- Formlar `LayoutControl` ile hizalanır. Zorunlu alan etiketi ve doğrulama mesajı birlikte gösterilir.
- Birincil eylem sağ altta, iptal eylemi yanında yer alır. Silme ve iptal gerekçe ister.
- Grid'lerde arama, filtre satırı, kolon seçici ve dışa aktarma aynı sırada bulunur.
- Klavye odağı görünürdür. `Ctrl+F` arama, `Ctrl+N` yeni kayıt, `Ctrl+S` kaydetme için ayrılır.
- Yüksek DPI'da sabit piksel konumlandırması kullanılmaz.

## Ortak davranışlar

- `ModuleForm.ReloadAsync` ve yazma işlemleri 250 ms'den uzun sürerse işlem göstergesi açılır.
- Başarılı kayıtlar sağ altta 5 saniyelik AlertControl bildirimiyle gösterilir. Otomatik bakım motoru yalnızca yeni iş emri veya hata olduğunda bildirir.
- Zorunlu alan ve uzunluk kontrolleri `FieldRule` ile yapılır; kesin kurallar domain/servis katmanındadır.
- Tablo düzeni kullanıcı başına `%LOCALAPPDATA%/MaintainIQ/layouts` altında saklanır. Yenileme düzeni sıfırlamaz, bozuk dosya yok sayılır.
- Sürükle-bırak her zaman "hedefin altına" taşır ve onay ister; boş alana bırakmak köke taşır.

## Modül kuralları

- Tema, yazı tipi ve Türkçe DevExpress metinleri `UiTheme.Apply` ile tek yerden verilir.
- Grafik renkleri sabittir: turkuaz `#009089`, turuncu `#c9741a`, mavi `#3d6fb6`. Durum renkleri grafik serisi olarak kullanılmaz.
- Ana sayfa bölümleri birbirinden bağımsız yüklenir. Hata, boş liste ve veri yokluğu ayrı metinlerle gösterilir.
- Rolün yapamayacağı eylem gizlenir; kaydın durumuna uymayan eylem pasif olur.
- Örnek veri yalnızca `UiSmoke` önizlemesinde bulunur ve başlıkta GÖRSEL ÖNİZLEME yazar.

## Mesajlar

- Domain kuralı mesajları kullanıcının neyi nasıl düzelteceğini söyler.
- Teknik exception ve SQL ayrıntıları ekranda gösterilmez.
- Başarılı kayıtlar kısa bildirimle, geri alınamaz eylemler açık onayla bildirilir.
