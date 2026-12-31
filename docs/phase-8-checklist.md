# Faz 8: UI temeli (devam ediyor)

- [x] ADR-007 presenter kararı ve DI composition root.
- [x] Gerçek AuthService ile giriş; boş veritabanında ilk yönetici oluşturma akışı.
- [x] Ortak kullanıcı hata mesajı ve global exception handler.
- [x] Ribbon ana pencere, oturum/rol bilgisi, DevExpress tema seçimi.
- [x] Bakım planı listesi, arama/filtre satırı, F5 yenileme.
- [x] Bakım motoru giriş sonrası / saatlik / elle tetikleme, çakışma koruması ve kapanış iptali.
- [x] İlk yönetici ekranının açıldığı ve veritabanına bağlandığı görsel olarak kontrol edildi.
- [x] Yerel demo hesabı gerçek AuthService ile doğrulandı; UiSmoke test penceresinde ana ekran açıldı.
- [x] AccordionControl ve DocumentManager sekmeli navigasyonu; aynı modül ikinci kez açılmıyor.
- [x] Ekipman TreeList, kök/alt ekipman ekleme, düzenleme, servis üzerinden taşıma/silme eylemleri eklendi. Boş liste ve yeni ekipman formu görsel olarak kontrol edildi.
- [x] Arıza grid'i, bildiren/neden/bağlı iş emri, sütun filtreleri, bildirim formu, kabul ve iş emri oluşturma eylemleri bağlandı.
- [x] Arıza listesinde kullanıcı başına düzen kaydet/yükle ve Excel/PDF/CSV dışa aktarma kodu eklendi; dosya çıktılarının manuel kontrolü bekliyor.
- [x] UiColors, ortak başlık/özet kartları/boş durumlar, SVG ikonları; lacivert-turkuaz görsel dil uygulandı.
- [x] Giriş ekranı iki panelli marka/form düzenine alındı; yeni Debug sürümü derlendi.
- [x] Ekipman Genel / Arızalar / Bakım / Fotoğraflar sekmeleri, QR PNG kaydetme ve etiket önizleme servislere bağlandı.
- [x] Fotoğraf yükleme ve küçük resim galerisi servise bağlandı; gerçek dosya seçerek UI manuel testi bekliyor.
- [x] Genel bakış ve ekipman/QR görünümü demo verileriyle görsel olarak kontrol edildi; `screenshots/phase8-overview.png` ve `screenshots/phase8-equipment.png` kaydedildi.
- [x] TileView temel ekipman kartları ve kart/ağaç geçişi kodlandı; karta tıklama ekipman detayına döner. Görsel kabul testi açık.
- [x] Arıza tarih/ekipman/alt ağaç/ciddiyet/durum filtre paneli servis üzerinden çalışacak şekilde bağlandı. Alt ağaç, gün sınırı, birleşik filtre ve yetki testleri geçti.
- [x] Arıza fotoğraf galerisi, tam boy önizleme ve bildirimde isteğe bağlı fotoğraf seçimi eklendi; gerçek dosya ile UI testi açık.
- [x] Kodlandı, SQL doğrulaması bekliyor: kartlarda fotoğraf/sonraki bakım bilgisi, onaylı sürükle-bırak taşıma, iş emri ve maliyet detay sekmeleri.
- [x] Kodlandı, SQL doğrulaması bekliyor: düzen kaydet/geri yükle ve Excel/PDF/CSV yardımcıları bakım planı, ekipman ve arıza listelerinde ortak.
- [x] Kodlandı, SQL doğrulaması bekliyor: açılış splash ekranı, uzun işlem göstergesi, AlertControl bildirimleri, giriş/ekipman/arıza formlarında DXValidationProvider.
- [ ] Rol bazında uçtan uca manuel testler ve ekran görüntüleri.

## SQL Server bekleyen doğrulamalar

31 Aralık 2026 çalışması SQL Server olmayan bir bilgisayarda yapıldı. Aşağıdakiler **çalıştırılmadı**:

- [ ] `db/deploy.ps1`, `db/verify.sql` ve 15 SQL entegrasyon testi.
- [ ] Gerçek giriş; dört rolün menü, düğme, sekme ve sürükle-bırak yetkileri.
- [ ] Sürükle-bırak: alt ekipmana taşıma, boş alana bırakıp köke taşıma, iptal, alt ekipmanına bırakma uyarısı ve kalıcılık.
- [ ] Kartlarda gerçek fotoğraf ve bakım vadesi; çok sayıda ekipmanda kart fotoğraflarının yüklenme süresi (ekipman başına ayrı sorgu).
- [ ] İş emirleri ve Maliyet sekmelerinin gerçek kayıtlarla karşılaştırılması.
- [ ] Bakım motoru ve kayıt bildirimlerinin (AlertControl) ve işlem göstergesinin çalışan uygulamada görülmesi.
- [ ] Excel, PDF ve CSV çıktılarının gerçek kayıtlarla manuel kabulü.

SQL gerektirmeyen sonuçlar: 243 birim testi (227 mevcut + 16 yeni) ve `UiSmoke --ui-check` 9/9 başarılı.
Örnek verili ekranlar `UiSmoke --render` ile çizilip gözle kontrol edildi.

Kapanan karar: maliyet sekmesi artık `ViewPlantAnalytics` yetkisine bağlıdır. Teknisyen genel maliyeti ne ekranda görür
ne de servisten alabilir. Güncel test sayıları ve bekleyen SQL kontrolleri [son kabul listesindedir](final-acceptance.md).

Faz 8 tamamlandı olarak etiketlenmedi. Eski v0.7 etiketi değiştirilmedi.

## Son yerel kullanıcı kontrolleri

Önceki görsel test notlarından sonra, gerçek uygulama üzerinden kullanıcı tarafından doğrulananlar:

- Başlık, logo ve özet kartlarındaki DPI taşmaları; geniş ekranda arıza sütunlarının alana yayılması.
- Ekipman detayları, kart/ağaç geçişi, ekleme, düzenleme ve tesis altına taşıma.
- Ekipman ve arıza fotoğrafı ekleme; yeniden açıldığında görselin yüklenmesi; arızada büyük önizleme.
- QR PNG kaydetme/açma ve ekipman adı/kodu/QR içeren etiket önizlemesi.
- Arıza ekleme, kabul etme, bağlı iş emri oluşturma ve ikinci iş emrini engelleyen uyarı.
- Kritik ciddiyet filtresi; PDF kaydında satırların görünmesi ve sütunların sayfaya sığması.
- Bakım motorunda sıfır başarısız işlem; ardışık çalıştırmada sıfır yeni iş emri.

Bu kontroller tüm rolleri, silmeyi, dar pencere düzenini veya tamamlanmamış sonraki fazları doğrulamaz.
Excel UTC/yerel saat eşlemesi kodda düzeltildi; tarih ve gün sınırı için değer kontrolü geçti.
Düzeltilmiş Excel dosyasının manuel kabulü ve DevExpress lisans geçişi açıktır. CSV kabul testi yapılmadı.

GitHub gönderimi öncesi yeniden doğrulama: UI ve UiSmoke derlemesi sıfır hatayla tamamlandı;
Release çekirdek testlerinde 227 başarılı, sıfır başarısız ve sıfır atlanan test var.
Bu çalıştırmada SQL entegrasyon testleri filtre dışında bırakıldı. DevExpress DX1000 ve
NuGet güvenlik verisi erişimi NU1900 uyarıları devam ediyor.

11 Aralık güncel doğrulaması: çözüm Debug derleniyor; 227 birim testi başarılı, atlanan yok.
15 SQL entegrasyon testi yerel SQLEXPRESS bağlantısında error 26 nedeniyle başarısız; bu kontroller açık.
Önceki 235 testlik (220 birim + 15 SQL) başarılı sonuç tarihsel ölçümdür ve güncel SQL onayı değildir.
Görsel test penceresi DevExpress Expired bildirimlerinden sonra kapandı; son kart/filtre/fotoğraf
değişiklikleri görsel olarak kabul edilmedi. Yeni ekran görüntüleri alınmış sayılmıyor.
Yeni SQL testi arıza bildirimi → kabul → iş emri oluşturma → birleşik liste alanlarını doğrular.
Saniye kesri yuvarlama hatası BaseEntity/SystemClock ve arıza bildirim zamanında düzeltildi.
Görsel testte boş ekipman ağacı kolon hatası ve araç çubuğunun tablo başlığını örtmesi düzeltildi.

Yerel görsel test (demo hesabı önceden kurulmuş olmalı):

```powershell
dotnet run --project tools/UiSmoke --configuration Release
```

Bu araç normal uygulamaya otomatik giriş eklemez; sadece yerel demo hesabıyla gerçek AuthService'i kullanır.

SQL bağlantısı gerektirmeyen, yalnızca örnek görüntü verisi kullanan salt okunur test modu:

```powershell
dotnet run --project tools/UiSmoke --configuration Debug -- --layout-only
```

Etkileşimsiz arayüz kontrolleri ve aynı örnek verili ekranların PNG çıktısı (SQL gerekmez):

```powershell
dotnet run --project tools/UiSmoke -- --ui-check
dotnet run --project tools/UiSmoke -- --render C:\Temp\maintainiq-ekranlar
```

Önizleme modu normal uygulamada bulunmaz; gerçek giriş/SQL/kalıcı kayıt doğrulaması yapmaz.
Başlıkta GÖRSEL ÖNİZLEME yazar ve yazma eylemleri gizlidir. Örnek görseller gerçek fotoğraf değildir.

Demo veri kurulumu [README](../README.md) ve [sunum senaryosunda](demo-scenario.md) anlatılır.
Türkçe referans adlarının bozulmasına karşı db/deploy.ps1 UTF-8 okur; V006 yalnızca bozulmuş
hazır neden adlarını onarır. db/verify.sql şema sürümü 6 ile PASS verir.
