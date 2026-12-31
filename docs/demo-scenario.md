# 10 dakikalık sunum senaryosu

## Hazırlık

1. [README](../README.md) adımlarıyla veritabanını kurun ve `--setup-demo-data` komutunu çalıştırın.
2. Komutu sunumdan bir gün önce veya aynı sabah ilk kez çalıştırın. Açık işlerin tarihi ilk kuruluma göre belirlenir; tekrar çalıştırmak tarihleri yenilemez.
3. Bütün hesapların parolası `Demo12345!`. Rol değiştirmek için menüdeki **Oturumu kapat** kullanılır.

## Akış

| Süre | Hesap | Gösterilecek adım | Beklenen sonuç |
|---|---|---|---|
| 0:00 | `demo.sorumlu` | Ana sayfa: KPI kartları, grafikler, kritik arıza, stok uyarısı | Rulman stoğu düşük; pompada kritik arıza var |
| 1:15 | `demo.sorumlu` | Ekipman: Ege Üretim Tesisi > Montaj Hattı A > Sirkülasyon Pompası. Arızalar, QR ve Maliyet sekmesi | Altı aylık geçmiş ve maliyet görünür |
| 2:15 | `demo.operator` | Torna için fotoğraflı arıza bildirimi | Arıza "Açık" olarak listeye düşer; operatörde iş emri düğmesi yoktur |
| 3:00 | `demo.sorumlu` | Yeni arızadan iş emri oluşturma; Mert Aydın'a, pompa işiyle çakışan saate atama | Çakışma uyarısı onay ister |
| 4:15 | `demo.teknisyen` | Ana sayfada kendi işleri; pompa işine parça ekleyip tamamlama | Maliyet, analiz ve rapor menüsü görünmez; stok düşer |
| 5:30 | `demo.sorumlu` | CNC işi rulman bekliyor: Stok ekranında rulman girişi, sonra işi sürdürme | Durum "Parça bekliyor"dan "Devam ediyor"a döner |
| 6:30 | `demo.sorumlu` | Torna kapı anahtarı işini kapatma; zaman çizelgesi | Durum geçmişi tamdır |
| 7:00 | `demo.sorumlu` | Takvimde bir işi sürükleme; bakım motorunu iki kez çalıştırma | İkinci çalıştırma yeni iş emri üretmez |
| 7:45 | `demo.sorumlu` | Advisor: pompa için tekrarlayan arıza önerisi ve kanıtları; bir öneride karar | Karar kaydedilir |
| 8:30 | `demo.sorumlu` | Aylık maliyet raporu ve QR'lı iş emri formu, PDF | Dosya açılır |
| 9:15 | `maintainiq.demo` | Kullanıcı oluşturma ve denetim kaydında eski/yeni değer | Yapılan işlemler listelenir |

## Hazır açık işler

| Ekipman | Durum | Kullanımı |
|---|---|---|
| Pompa | Devam ediyor (Mert Aydın) | Teknisyen akışı |
| CNC dik işlem | Parça bekliyor | Stok girişi |
| Hidrolik pres | Atanmamış | Atama veya takvim |
| Konveyör | Yarına atanmış | Takvimde taşıma |
| CNC torna | Tamamlandı | Kapatma |
| Kompresör | İş emri açılmamış arıza | Yedek anlatım |

Bir adım aksarsa aynı durumdaki başka bir işle sürdürün. Verileri baştan istiyorsanız boş bir veritabanında kurulumu yineleyin.
Senaryo gerçek SQL Server'da henüz prova edilmedi; prova [son kabul listesinin](final-acceptance.md) parçasıdır.
