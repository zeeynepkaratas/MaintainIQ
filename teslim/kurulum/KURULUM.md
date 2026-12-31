# MaintainIQ kurulum kılavuzu

## Sistem gereksinimleri

- 64 bit Windows 10 (1809) veya üzeri
- SQL Server Express, `.\SQLEXPRESS` örneği ve Windows kimlik doğrulaması
- `sqlcmd` ve PowerShell
- Uygulama için yaklaşık 330 MB boş alan

## Setup EXE oluşturma

> **Engel:** DevExpress deneme sürümüyle derlenen dosyalar dağıtılamaz. Bu nedenle depoda EXE yoktur. Betik, derlemede DX1000 lisans uyarısı görürse durur.

1. .NET 9 SDK ve [Inno Setup](https://jrsoftware.org/isinfo.php) (6 veya 7) kurun.
2. DevExpress 25.2 sürümünü kapsayan geçerli lisansı DevExpress hesabınızdaki yönergeyle kaydedin. Lisans dosyasını depoya koymayın.
3. Depo klasöründe çalıştırın:
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\teslim\kurulum\setup-olustur.ps1
   ```
4. Çıktı: `artifacts\setup\MaintainIQ-Setup-1.0.0.exe`. Bu klasör Git'e eklenmez.

`-Deneme` seçeneği kurulum betiğini yalnızca aynı bilgisayarda sınamak içindir. Ürettiği `DENEME-DAGITMAYIN.exe` dosyası teslim edilmez ve paylaşılmaz.

## Kurulum ve ilk çalıştırma

1. Kurulum dosyasını çalıştırın, klasörü seçin ve **Kur** düğmesine basın.
2. Kurulum klasöründe PowerShell açıp veritabanını oluşturun. Var olan bir `MaintainIQ` veritabanınız varsa önce yedekleyin.
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\db\deploy.ps1
   sqlcmd -S .\SQLEXPRESS -E -b -d MaintainIQ -i .\db\verify.sql
   ```
3. MaintainIQ'yu açın. Hiç hesap yoksa ilk yönetici hesabını oluşturmanız istenir.

## Sık karşılaşılan durumlar

| Belirti | Yapılacak |
|---|---|
| "Veritabanı bağlantısını kontrol edip yeniden deneyin" | SQL Server (SQLEXPRESS) hizmetinin çalıştığını ve 2. adımın tamamlandığını denetleyin. |
| Betik DX1000 ile durdu | Geçerli DevExpress lisansını kaydedin. |
| Inno Setup bulunamadı | Kurun veya `-Iscc` ile `ISCC.exe` yolunu verin. |

## Doğrulama durumu (31 Aralık 2026)

- Sihirbaz, dosya kopyalama ve giriş ekranının açılması deneme derlemesiyle sınandı.
- Veritabanı adımı SQL Server bulunmadığı için bu sürümle **denenmedi**.
