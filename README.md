# MaintainIQ

MaintainIQ, ekipman arızalarını, iş emirlerini, yedek parçaları ve planlı bakımı takip etmek için geliştirilen bir Windows masaüstü uygulamasıdır. NTP dönem projesidir.

## Çalıştırma

Visual Studio'da `MaintainIQ.sln` dosyasını aç. Başlangıç projesi olarak `MaintainIQ.UI` seçilebilir. Komut satırından:

```powershell
dotnet build MaintainIQ.sln
dotnet test MaintainIQ.sln
dotnet run --project src/MaintainIQ.UI
```

Proje .NET 9 ve DevExpress WinForms 25.2.3 kullanır. Bu hedef, kurulu Visual Studio 2022 17.14 ile uyumludur.
Uygulama giriş ekranıyla açılır. Veritabanında hiç hesap yoksa ilk yönetici hesabını kullanıcı kendisi oluşturur;
kurulum varsayılan parola atamaz ve otomatik giriş yoktur.

**Durum:** Faz 8-11 kapsamındaki ekranlar kodlandı ve SQL gerektirmeyen testlerden geçti. SQL Server gerektiren
kontroller henüz yapılmadığı için bu fazlar tamamlanmış sayılmaz: [son kabul listesi](docs/final-acceptance.md).

## Modüller

| Modül | İçerik | Görebilen roller |
|---|---|---|
| Genel bakış | Role göre KPI kartları, grafikler, açık işler, kritik arızalar, yaklaşan bakım, stok uyarısı, hızlı işlemler | Tümü |
| İş emirleri | Liste ve durum panosu, atama ve çakışma uyarısı, parça, yorum, zaman çizelgesi, kapatma, yeniden açma, iptal | Tümü (işlemler yetkiye bağlı) |
| Arızalar | Bildirim, fotoğraf, birleşik filtre, kabul, iş emrine dönüştürme, çözme | Tümü |
| Ekipman | Ağaç ve kart görünümü, sürükle-bırak taşıma, QR etiketi, garanti, geçmiş, maliyet | Tümü (maliyet teknisyene kapalı) |
| Bakım takvimi, bakım planları | Teknisyen satırlı takvim, periyodik ve çalışma saatine bağlı planlar, bakım motoru | Tümü (yönetim yetkiye bağlı) |
| Stok, teknisyenler, Advisor | Parça, hareket, tedarikçi; iş yükü; kanıtlı öneriler ve kararları | Yönetici, sorumlu |
| Analiz, raporlar | KPI, Pareto, pivot; altı rapor ve PDF/Excel çıktısı | Yönetici, sorumlu, operatör |
| Yönetim / denetim | Kullanıcı, rol, etkinlik ve parola sıfırlama; eski/yeni değerli denetim kaydı | Yönetici (denetim: sorumlu da) |

Yetkiler menüde gizlenir ve ayrıca servis katmanında denetlenir: [rol-yetki matrisi](docs/permissions.md).

## Yerel sunum kurulumu

Yalnızca `.\SQLEXPRESS / MaintainIQ` veritabanında ve elle çalıştırılır:

```powershell
dotnet run --project tools/ConsoleSmoke -- --setup-demo        # yalnızca dört rolün hesapları
dotnet run --project tools/ConsoleSmoke -- --setup-demo-data   # hesaplar + altı aylık ilişkili veri
```

| Kullanıcı | Rol |
|---|---|
| `maintainiq.demo` | Yönetici |
| `demo.sorumlu` | Bakım sorumlusu |
| `demo.teknisyen` | Teknisyen |
| `demo.operator` | Operatör |

Dördünün parolası `Demo12345!` olur. Bu hesaplar yalnızca yerel sunum içindir; gerçek kullanımda oluşturulmamalıdır.
Komut boş bir hesap tablosu veya parolası aynı olan `maintainiq.demo` hesabı ister. Var olan hesapların parolasını
değiştirmez, kayıtları silmez ve tekrar çalıştırıldığında aynı kayıtları yeniden eklemez.
Akış: [10 dakikalık sunum senaryosu](docs/demo-scenario.md).

SQL Server olmadan, örnek veriyle ekranlara bakmak için (başlıkta GÖRSEL ÖNİZLEME yazar, kayıt yapmaz):

```powershell
dotnet run --project tools/UiSmoke -- --layout-only Admin      # Supervisor, Technician veya Operator da olabilir
```

## Teslim ve kurulum

Rapor, sunum, konuşma notları ve kurulum betiği [teslim](teslim/README.md) klasöründedir. Kurulum adımları [KURULUM.md](teslim/kurulum/KURULUM.md) dosyasındadır.

Depoda Setup EXE yoktur: DevExpress deneme sürümüyle derlenen dosyalar dağıtılamaz. Geçerli lisansla `teslim/kurulum/setup-olustur.ps1` betiği dosyayı üretir.

Belgelerdeki örnek verili ekran görüntüleri SQL Server olmadan yeniden üretilebilir:

```powershell
dotnet run --project tools/UiSmoke -- --render .\artifacts\ekranlar dialogs
```

## Başka bilgisayara taşıma

Çalışan veritabanındaki kayıtlar ve yüklenen fotoğraflar Git ile taşınmaz. Yeni bilgisayarda önce
veritabanını kurun, ardından istenirse demo komutunu çalıştırın; fotoğrafları ayrıca yedekleyin.

Yerel açılışta DevExpress "Evaluation expired (05 Mar 2026)" ve derlemede DX1000 gözlemlendi.
Uygulamanın açılması lisansın geçerli olduğunu göstermez; lisans geçiş maddesi açık tutulur.

Yerel SQL Server Express veritabanını oluşturmak ve güncellemek için:

```powershell
pwsh -File .\db\deploy.ps1
sqlcmd -S .\SQLEXPRESS -E -b -d MaintainIQ -i .\db\verify.sql
```

Ayrıntılar için [veritabanı kurulum rehberine](db/README.md) bakılabilir.

Veri katmanı ADO.NET bağlantı/transaction yönetimi ile Dapper satır eşlemesini birlikte kullanır. SQL,
`UPDLOCK`, rowversion ve Unit of Work sınırları açıkça yönetilir; Dapper domain nesnelerine doğrudan
yazmaz. UI olmadan repository doğrulaması için:

```powershell
dotnet run --project tools/ConsoleSmoke/ConsoleSmoke.csproj
```

## Transaction tasarımı

Servis katmanı her yazma kullanım senaryosunda yeni bir veri oturumu ve `UnitOfWork` açar. Repository'ler
transaction başlatmaz; aynı bağlantı ve transaction'ı kullanır. `WorkOrderService.CompleteAsync` parçaları
kimlik sırasıyla `UPDLOCK` kullanarak kilitler, stoku düşer, stok hareketlerini yazar, iş emrini tamamlar,
durum geçmişini ve ekipman durumunu günceller, audit kaydını ekler ve en son commit eder. Adımların herhangi
birinde hata oluşursa bütün değişiklikler geri alınır.

Yetki kontrolleri merkezi `IPermissionService` rol matrisiyle servis katmanında uygulanır. Parolalar
PBKDF2-SHA256, 120.000 yineleme ve 16 bayt rastgele tuzla saklanır; doğrulama sabit zamanlı karşılaştırma
kullanır. Ayrıntılı akış için [transaction tasarımına](docs/transaction-design.md) bakılabilir.

```powershell
dotnet test tests/MaintainIQ.Tests/MaintainIQ.Tests.csproj --filter "Category!=SqlServerIntegration"
dotnet test tests/MaintainIQ.Tests/MaintainIQ.Tests.csproj --filter "Category=SqlServerIntegration"
```

## KPI formülleri

Çalışma saati planları `WorkingHour` periyoduyla oluşturulur. `RecordOperatingHoursAsync`
planın ekipman sayacından alınan toplam saati kaydeder; okuma geriye gidemez. Sonraki saat eşiği
geçilince motor iş emri üretir. Kaçırılan dönemler tek emirde birleştirilir; aynı plan/gün için
tek emir kuralı korunur. V005 migration sayaç alanlarını ekler. Sayaç, bakım planları ekranındaki "Çalışma saati" ile girilir.

KPI'lar Ek E tanımlarıyla `KpiCalculator` içinde tek yerde hesaplanır. SQL tarafı (`ReportQueries`) kapsamı
özyinelemeli CTE ile seçer (tüm tesis / alt ağaç / tek ekipman), Pareto, trend ve sıralamaları pencere
fonksiyonlarıyla üretir.

| KPI | Formül |
|---|---|
| MTTR | Σ(tamamlanma − başlangıç) / tamamlanan düzeltici iş emri |
| MTBF | (çalışma süresi − Σ duruş) / arıza sayısı; arıza yoksa "arızasız" |
| Availability | (çalışma süresi − Σ duruş) / çalışma süresi |
| PM uyum | tolerans içinde tamamlanan / değerlendirilebilir önleyici iş emri |
| Backlog | açık iş emri sayısı (0-7 / 8-30 / 30+ gün yaş dağılımı) |

Tüm tanımlar, elle hesaplanmış örnek ve yürütme planı notu: [docs/kpi.md](docs/kpi.md).

## Advisor kuralları

Advisor yalnızca önerir; iş emri veya plan değişikliğini kullanıcı onaylar. Her önerinin kanıt listesi vardır
(arıza numaraları, tarihler, iş emirleri). Eşikler `appsettings.json` içindeki `Advisor` bölümündedir.

| Kural | Tetikleyici (varsayılan eşik) | Önerilen eylem |
|---|---|---|
| R1 | Son 183 günde ≥ 3 arıza | Bakım aralığını kısalt |
| R2 | Aynı ekipmanda aynı neden kodu ≥ 3 kez | Kök neden incelemesi |
| R3 | Bir parça son 90 günde ≥ 3 iş emrinde değişti | Minimum stoğu artır |
| R4 | Ortalama onarım süresi > 8 saat (en az 2 onarım) | Süreç incelemesi |
| R5 | Vadesi geçmiş bakım planı (kritik ekipmanda kritik önem) | Bakımı önceliklendir |
| R6 | Garanti bitişine ≤ 30 gün | Garanti bitmeden kontrol |
| R7 | Kritik ekipmanda çözülmemiş kritik arıza | Hemen düzeltici iş emri |

`Advisor:Mode = Llm` isteğe bağlı bir stub'dır. API anahtarı `MAINTAINIQ_LLM_API_KEY` ortam değişkeninden
okunur, repoya girmez. Anahtar ya da bağlantı yoksa sistem otomatik olarak kural moduna düşer.

## Projeler

- `MaintainIQ.Domain`: İş kuralları ve model.
- `MaintainIQ.Data`: SQL Server veri erişimi.
- `MaintainIQ.Services`: Uygulama iş akışları.
- `MaintainIQ.UI`: DevExpress WinForms arayüzü.
- `MaintainIQ.Tests`: xUnit testleri.
- `ConsoleSmoke`: Repository'lerin SQL Server'a karşı kontrolü ve yerel sunum kurulumu.
- `UiSmoke`: SQL gerektirmeyen arayüz kontrolleri (`--ui-check`) ve örnek verili önizleme.

## Belgeler

- [Son kabul listesi](docs/final-acceptance.md)
- [Sunum senaryosu](docs/demo-scenario.md)
- [Kurulum notları](docs/kurulum-notlari.md)
- [Hocaya sorulacaklar](docs/hoca-sorulari.md)
- [Faz 1 analiz ve tasarım belgeleri](docs/README.md)
- [Faz 6 transaction tasarımı](docs/transaction-design.md)
