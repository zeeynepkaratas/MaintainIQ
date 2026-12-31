# Faz 9-11: Operasyon, analiz ve yayın hazırlığı

`[x]` işareti "kodlandı ve SQL gerektirmeyen kontrolleri geçti" demektir. Gerçek SQL Server kabulü yapılmadı;
bu yüzden fazlar tamamlanmış sayılmaz. Bekleyenler tek yerde: [son kabul listesi](final-acceptance.md).

## Faz 9: Operasyon ekranları

- [x] İş emri listesi, durum panosu, filtreler ve ayrıntı: parçalar, yorumlar, zaman çizelgesi (UC-07 - UC-14).
- [x] Atamada iş yükü ve çakışma uyarısı; onay olmadan çakışan atama yapılmaz.
- [x] Parça ekleme, parça bekleme, tamamlama, kapatma, gerekçeli yeniden açma ve iptal. Yeniden açma kullanılan stoğu iade eder.
- [x] Parça kartı, stok girişi, gerekçeli düzeltme, hareket geçmişi, tedarikçiler ve minimum stok uyarısı (UC-17, UC-18).
- [x] Teknisyen kaydı, uzmanlık, etkinlik ve iş yükü.
- [x] Bakım planı ekleme, düzenleme, etkinlik, çalışma saati girişi ve motorun elle çalıştırılması (UC-15, UC-16).
- [x] Kullanıcı oluşturma, düzenleme, rol, etkinlik ve parola sıfırlama; kendi parolasını değiştirme (UC-24).
- [x] Denetim kaydı: kullanıcı, varlık, işlem ve tarih filtresi; eski ve yeni değer (UC-22).

## Faz 10: Ana sayfa, takvim ve raporlar

- [x] Role göre ana sayfa: KPI kartları, grafikler, açık işler, kritik arızalar, yaklaşan bakım, stok uyarısı.
- [x] Bir bölüm yüklenemezse diğerleri çalışır; veri yoksa sıfır yerine "Veri yok" yazar.
- [x] Teknisyen satırlı takvim; sürükleyerek yeniden planlama yetki, onay ve çakışma kontrolünden geçer (F-14).
- [x] Analiz: KPI kartları, trend, Pareto ve PivotGrid (F-19).
- [x] Altı rapor ve QR kodlu iş emri formu; önizleme, PDF ve Excel (F-15).
- [x] Advisor önerileri: kanıt, eyleme geçme ve gerekçeyle kapatma. Kararlar denetim kaydında tutulur (UC-23).
- [x] QR ile ekipman bulma (UC-21).

## Faz 11: Kalite ve sunum

- [x] Dört rollü, tekrar çalıştırılabilir yerel demo kurulumu ve sunum senaryosu.
- [x] Yeni davranışların birim testleri ve SQL gerektirmeyen arayüz kontrolleri.
- [x] README, yetki matrisi, UI yönergeleri ve kararların güncellenmesi.
- [ ] SQL Server gerektiren bütün kontroller, performans ölçümü ve gerçek ekran görüntüleri.
- [ ] DevExpress lisansı, sürüm etiketi ve teslim paketi.

## Bilinen sınırlar

- İlk girişte parola değiştirmeye zorlama yoktur; şema değişikliği gerektirir. Kullanıcı parolasını menüden değiştirebilir.
- LLM Advisor isteğe bağlı bir taslaktır; varsayılan olarak kapalıdır ve kurallara döner (F-24, P3).
