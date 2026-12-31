# ADR-008: Operasyon ekranları ve Advisor kararları

Durum: Kabul edildi; Faz 9-11.

- Grafik, pivot, rapor ve takvim için DevExpress'in aynı 25.2.3 sürümündeki `Charts`, `PivotGrid`, `Reporting` ve `Scheduler`
  paketleri eklendi. F-13, F-14, F-15 ve F-19 bunları gerektirir; başka paket eklenmedi.
- Modüller `Navigator` üzerinden açılır. Menü, `PermissionService` yetkilerine göre kurulur; servisler yetkiyi yeniden denetler.
- Advisor önerileri her seferinde veriden hesaplanır. Yalnızca kullanıcının kararı (eyleme geçti, kapattı) denetim kaydına yazılır.
  Böylece yeni tablo gerekmez ve karar geçmişi değiştirilemez. Bedeli, karar sorgusunun AuditLog üzerinden yapılmasıdır.
- Demo verisi SQL betiğiyle değil, geriye alınmış saatle gerçek servislerden üretilir. İş kuralları ve denetim kaydı atlanmaz.
