# Faz 0 kontrol listesi

## Tamamlananlar

- [x] Visual Studio 2022 ve .NET masaüstü geliştirme ortamı kurulu.
- [x] Visual Studio 2022 17.14 ile uyumlu .NET 9.0.305 SDK kurulu ve `global.json` ile sabitlendi.
- [x] SQL Server Express çalışıyor.
- [x] Boş `MaintainIQ` veritabanı oluşturuldu ve `ONLINE` durumda doğrulandı.
- [x] DevExpress WinForms 25.2.3 kurulu ve proje paketi çözülüyor.
- [x] GitHub deposu public ve `main` dalı mevcut.
- [x] Beş projeli solution doğru bağımlılık yönüyle derleniyor.
- [x] Domain başka MaintainIQ projesine bağlı değil.
- [x] xUnit örnek testi geçiyor.
- [x] Bağlantı dizesi Windows kimlik doğrulamasıyla `appsettings.json` içinde.
- [x] Geliştirme sırları `.gitignore` kapsamındaki `appsettings.Development.json` için ayrıldı.
- [x] Public GitHub Projects panosu repoya bağlandı.
- [x] Faz 0-11 için 12 milestone oluşturuldu.
- [x] Conventional Commits ve `feature/*` dal düzeni başladı.

## Bekleyenler

- [x] [#2 Proje kararlarını ve hoca cevaplarını tamamla](https://github.com/zeeynepkaratas/MaintainIQ/issues/2) ve `docs/hoca-sorulari.md` dosyasına yaz.
- [ ] [#1 Geçerli DevExpress kullanım yöntemini belirle](https://github.com/zeeynepkaratas/MaintainIQ/issues/1).
  - Uygulama açılışında doğrudan gözlem: "Evaluation expired (05 Mar 2026)", v25.2.3. Derleyicide DX1000 değerlendirme uyarısı var. Geçerli lisans doğrulanmadı; uygulamanın açılması bu maddeyi kapatmaz.
- [x] [#3 GridControl ve tema görünümünü doğrula](https://github.com/zeeynepkaratas/MaintainIQ/issues/3): çalışan uygulamada genel bakış ve ekipman ekranları kontrol edildi; görseller docs/screenshots altında. Bu yerel doğrulama GitHub issue durumunu otomatik değiştirmez.
- [ ] Bekleyen maddeler tamamlanınca `v0.0-setup` etiketi oluştur.

Faz 0'ın karar ve altyapı kapsamı tamamlanmıştır. DevExpress erişimi ile görsel doğrulama, açıkça Faz 7 sonundaki geçiş kapısına ertelenmiştir. `v0.0-setup` etiketi bu iki madde tamamlandıktan sonra oluşturulur.

