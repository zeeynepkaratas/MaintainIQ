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
Faz 8 başlangıcında giriş ekranı açılır; veritabanında hiç hesap yoksa kullanıcı kendi yönetici
hesabını oluşturur. Normal kurulum parola atamaz. Giriş sonrası Ribbon ana pencere bakım planlarını
listeler; motor bir kez, saatlik ve "Şimdi çalıştır" ile tetiklenir. Ekipman ve arıza ekranları
kullanılabilir; Faz 8 kabul kontrolleri ve sonraki operasyon/raporlama ekranları henüz tamamlanmadı.

Yerel sunum için isteğe bağlı demo hesabı:

```powershell
dotnet run --project tools/ConsoleSmoke -- --setup-demo
```

Kullanıcı: `maintainiq.demo`, parola: `Demo12345!` (yalnızca yerel demo).
Komut sadece `.\SQLEXPRESS / MaintainIQ` üzerinde çalışır. Hiç hesap yoksa yönetici demo hesabı
oluşturur; tekrar çalıştırıldığında aynı hesabın girişini doğrular. Var olan başka hesapların
parolalarını değiştirmez. Uygulama otomatik giriş yapmaz; gerçek AuthService doğrulaması kullanılır.

Sunum için tekrar eklenmeyen DMO örnek kayıtları: `dotnet run --project tools/ConsoleSmoke -- --setup-demo-data`.
Görsel tasarımın ilk ekran görüntüsü [genel bakış](docs/screenshots/phase8-overview.png) altında bulunur.

Faz 8'de ekipman kart/ağaç görünümü, birleşik arıza filtreleri ve arıza fotoğraf galerisi kodlandı.
Güncel kabul durumu ve doğrulanmamış UI/SQL kontrolleri [Faz 8 kontrol listesinde](docs/phase-8-checklist.md) tutulur.

Yerel arayüz denemelerinde ekipman ekleme/düzenleme/taşıma, kart-ağaç geçişi, ekipman ve arıza
fotoğraflarının yeniden yüklenmesi, QR kaydetme/etiket önizleme, kritik arıza filtresi,
arıza kabulü/iş emri oluşturma, mükerrer iş emri uyarısı ve PDF çıktısı kullanıcı tarafından doğrulandı.
Excel tarihleri ekranla aynı yerel DateTime değerine bağlandı; düzeltilmiş dosyanın manuel kabulü açıktır.

Depo kaynak kodu, SQL şema/göç betiklerini, demo veri oluşturma aracını, testleri ve belgeleri içerir.
Çalışan SQL veritabanındaki son kullanıcı kayıtları ve `%LOCALAPPDATA%/MaintainIQ/attachments`
altındaki yüklenen fotoğraflar Git ile taşınmaz. Yeni bilgisayarda önce veritabanı kurulumunu,
ardından istenirse yukarıdaki demo komutlarını çalıştırın; yüklenen fotoğraflar ayrıca yedeklenmelidir.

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
tek emir kuralı korunur. V005 migration sayaç alanlarını ekler. Saat sayacı girişi için UI henüz yoktur.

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
- `ConsoleSmoke`: Repository'lerin SQL Server'a karşı uçtan uca kontrolü.

## Belgeler

- [Kurulum notları](docs/kurulum-notlari.md)
- [Hocaya sorulacaklar](docs/hoca-sorulari.md)
- [Faz 1 analiz ve tasarım belgeleri](docs/README.md)
- [Faz 6 transaction tasarımı](docs/transaction-design.md)
