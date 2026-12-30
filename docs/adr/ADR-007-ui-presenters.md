# ADR-007: Presenter tabanlı WinForms

Durum: Kabul edildi; Faz 8 başlangıcı.

Formlar kontrol yerleşimi, kullanıcı olayları ve görüntülemeden sorumludur. LoginPresenter
kimlik doğrulama/ilk kurulum servislerini, MainPresenter bakım planı servisini çağırır.
UI içinde SQL bulunmaz. Program.cs Microsoft.Extensions.DependencyInjection composition root'udur.
Servisler ve oturum uygulama ömründe singleton, formlar/presenter'lar transient olarak kurulur.

Bakım motoru oturum açıldıktan sonra bir kez, ayarlanmış WinForms Timer aralığında ve elle çalışır.
MainPresenter.SemaphoreSlim üst üste gelen motor tetiklerini birleştirir. Pencere kapanınca
zamanlayıcı durur ve bekleyen işlemler iptal edilir. Hatalar ortak UiErrors üzerinden gösterilir;
teknik ayrıntı ve parola ekrana/loga yazılmaz.

İlk kurulum yalnızca hiç UserAccount bulunmadığında açılır. Kullanıcı kendi parolasını belirler;
sabit demo parolası yoktur. Data katmanındaki tek transaction, tablo kilidiyle iki ilk yöneticinin
eşzamanlı oluşturulmasını engeller ve audit kaydını da aynı transaction'da yazar.

Accordion/DocumentManager navigasyonu ve ekipman/arıza presenter'ları eklendi. Modüller
servisleri çağırır; SQL ve birleşik liste sorguları Data katmanında kalır. Arıza listesinin
düzeni kullanıcı kimliğine göre yerel klasöre kaydedilir; Excel/PDF/CSV dışa aktarımı vardır.
Detay sekmeleri, fotoğraf/QR bağlantıları ve genişletilmiş filtreler henüz tamamlanmadı.
