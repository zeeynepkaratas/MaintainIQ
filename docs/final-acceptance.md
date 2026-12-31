# Son kabul listesi

Aşağıdaki kontrollerin **hiçbiri bu sürüm için çalıştırılmadı**. 31 Aralık 2026 geliştirmesi SQL Server kurulamayan
bir bilgisayarda yapıldı. Faz 8-11 ancak bu liste geçince tamamlanmış sayılır.

## 1. Veritabanı ve otomatik testler

Önce yedek alın; var olan veritabanı yalnızca eksik migration'ları alır.

```powershell
powershell -ExecutionPolicy Bypass -File .\db\deploy.ps1
sqlcmd -S .\SQLEXPRESS -E -b -d MaintainIQ -i .\db\verify.sql
dotnet test tests/MaintainIQ.Tests/MaintainIQ.Tests.csproj --filter "Category=SqlServerIntegration"
dotnet run --project tools/ConsoleSmoke -- --setup-demo-data
dotnet run --project tools/ConsoleSmoke -- --setup-demo-data
```

- [ ] Migration'lar uygulanıyor, `verify.sql` PASS veriyor (şema sürümü 6).
- [ ] 15 SQL entegrasyon testi geçiyor.
- [ ] Demo kurulumu hatasız bitiyor; ikinci çalıştırma kayıt sayılarını değiştirmiyor.
- [ ] Bu sürümde eklenen sorgular gerçek veriyle çalışıyor: iş emri listesi ve ayrıntısı, personel, tedarikçi, kullanıcı listesi, denetim araması.

## 2. Roller

- [ ] Dört demo hesabıyla giriş; menü ve düğmeler [yetki matrisine](permissions.md) uyuyor.
- [ ] Teknisyen Maliyet sekmesini, Analiz ve Raporları görmüyor; yalnızca kendi işini yürütebiliyor.
- [ ] Yönetici kullanıcı oluşturuyor, rol değiştiriyor, hesabı kapatıyor, parola sıfırlıyor; kapalı hesap giriş yapamıyor.
- [ ] Beş hatalı girişte hesap 10 dakika kilitleniyor. Oturumu kapatınca giriş ekranı geliyor.

## 3. İş akışları

- [ ] Arıza → iş emri → atama → başlatma → parça bekleme → stok girişi → tamamlama → kapatma; stok ve maliyet doğru.
- [ ] Çakışan atamada uyarı; iki pencerede aynı kaydı değiştirince eşzamanlılık uyarısı.
- [ ] Yeniden açma stoğu iade ediyor, tekrar tamamlama stoğu bir kez düşüyor.
- [ ] Motor ardışık iki çalıştırmada aynı iş emrini iki kez üretmiyor.
- [ ] Fareyle: takvimde iş taşıma ve ekipmanı ağaçta taşıma (köke taşıma ve iptal dahil).
- [ ] Advisor kararı kaydediliyor ve öneri listesine yansıyor.

## 4. Görünüm, çıktı ve performans

- [ ] Ana sayfa sayıları liste ekranlarıyla aynı; bildirimler ve işlem göstergesi görünüyor.
- [ ] Altı rapor ve QR'lı iş emri formu PDF/Excel olarak açılıyor; Excel tarihleri doğru.
- [ ] %100 ve %150 ölçekte, 1366×768 ekranda taşma yok; klavyeyle kullanım (Tab, F5, Ctrl+N) çalışıyor.
- [ ] 10.000 iş emrinde liste ve ana sayfa 2 saniyenin altında açılıyor (NFR-01).
- [ ] Gerçek ekran görüntüleri `docs/screenshots` altına eklendi.
- [ ] DevExpress lisansı geçerli; DX1000 uyarısı kalktı.

## SQL gerektirmeden yapılanlar (31 Aralık 2026)

| Kontrol | Sonuç |
|---|---|
| Birim testleri | 282/282 başarılı |
| `UiSmoke --ui-check` | 16/16 başarılı |
| Release derlemesi, uyarılar hata sayılarak (test projesi) | Başarılı |
| Çözüm derlemesi | Hatasız; yalnızca DX1000 lisans uyarısı |
| Dört rolün ana sayfası ve on iki modül, örnek veriyle | Çizildi, gözle bakıldı |

Demo senaryosu bellekteki sahte depoyla, gerçek servisler üzerinden iki kez çalıştırıldı. Bu, SQL kısıtlarını doğrulamaz.
