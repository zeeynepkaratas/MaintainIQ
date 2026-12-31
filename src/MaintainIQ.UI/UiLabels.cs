using MaintainIQ.Domain.Enums;
using MaintainIQ.Services.Maintenance;

namespace MaintainIQ.UI;

internal static class UiLabels
{
    public static string Equipment(EquipmentStatus status) => status switch
    {
        EquipmentStatus.Operational => "Çalışır durumda", EquipmentStatus.Faulty => "Arızalı",
        EquipmentStatus.UnderMaintenance => "Bakımda", EquipmentStatus.Retired => "Hizmet dışı", _ => status.ToString()
    };
    public static string Period(MaintenancePeriodUnit unit) => unit switch
    {
        MaintenancePeriodUnit.Day => "gün", MaintenancePeriodUnit.Week => "hafta",
        MaintenancePeriodUnit.Month => "ay", MaintenancePeriodUnit.Year => "yıl", MaintenancePeriodUnit.WorkingHour => "çalışma saati", _ => unit.ToString()
    };
    public static string WorkOrder(WorkOrderStatus status) => status switch
    {
        WorkOrderStatus.Created => "Oluşturuldu", WorkOrderStatus.Assigned => "Atandı", WorkOrderStatus.InProgress => "Devam ediyor",
        WorkOrderStatus.WaitingForParts => "Parça bekliyor", WorkOrderStatus.Completed => "Tamamlandı",
        WorkOrderStatus.Closed => "Kapatıldı", WorkOrderStatus.Cancelled => "İptal", _ => status.ToString()
    };
    public static string Priority(Priority priority) => priority switch
    {
        Domain.Enums.Priority.Low => "Düşük", Domain.Enums.Priority.Normal => "Normal",
        Domain.Enums.Priority.High => "Yüksek", Domain.Enums.Priority.Critical => "⚠ Kritik", _ => priority.ToString()
    };
    public static string Role(UserRole role) => role switch
    {
        UserRole.Admin => "Yönetici", UserRole.Supervisor => "Sorumlu", UserRole.Technician => "Teknisyen", _ => "Operatör"
    };
    public static string Movement(StockMovementType type) => type switch
    {
        StockMovementType.Receipt => "Giriş", StockMovementType.Consumption => "Kullanım",
        StockMovementType.Adjustment => "Düzeltme", _ => "İade"
    };
    /// <summary>Denetim kaydındaki teknik adların kullanıcıya gösterilen karşılığı.</summary>
    public static string AuditEntity(string name) => name switch
    {
        "WorkOrder" => "İş emri", "Equipment" => "Ekipman", "Failure" => "Arıza", "SparePart" => "Yedek parça", "Supplier" => "Tedarikçi",
        "Technician" => "Teknisyen", "MaintenancePlan" => "Bakım planı", "UserAccount" => "Kullanıcı", "Attachment" => "Fotoğraf",
        "AdvisorRecommendation" => "Advisor önerisi", _ => name
    };
    public static string AuditAction(string name) => name switch
    {
        "Created" => "Oluşturuldu", "Updated" => "Güncellendi", "Deleted" => "Silindi", "Moved" => "Taşındı", "Activated" => "Etkinleştirildi",
        "Deactivated" => "Devre dışı bırakıldı", "Assigned" => "Atandı", "Started" => "Başlatıldı", "WaitingForParts" => "Parça bekleniyor",
        "Resumed" => "Devam edildi", "PartAdded" => "Parça eklendi", "Completed" => "Tamamlandı", "Closed" => "Kapatıldı",
        "Reopened" => "Yeniden açıldı", "Cancelled" => "İptal edildi", "CommentAdded" => "Yorum eklendi", "Received" => "Stok girişi",
        "Adjusted" => "Stok düzeltildi", "LoginSucceeded" => "Giriş yapıldı", "LoginFailed" => "Başarısız giriş",
        "PasswordChanged" => "Parola değiştirildi", "PasswordReset" => "Parola sıfırlandı", "Reported" => "Bildirildi",
        "Acknowledged" => "Kabul edildi", "Resolved" => "Çözüldü", "CompletionRecorded" => "Bakım tamamlandı", "StatusChanged" => "Durum değişti",
        "OperatingHoursRecorded" => "Çalışma saati girildi", "Applied" => "Uygulandı", "Dismissed" => "Kapatıldı",
        "InitialAdministratorCreated" => "İlk yönetici oluşturuldu", _ => name
    };
    public static string Maintenance(NextMaintenance? next) => next switch
    {
        null => "Bakım planı yok",
        { IsDue: true } => "⚠ Bakım vadesi geldi",
        { DueDate: { } date } => $"Sonraki bakım: {date:dd.MM.yyyy}",
        { RemainingHours: { } hours } => $"Bakıma kalan: {hours:0.##} saat",
        _ => "Bakım sayacı girilmedi"
    };
    public static string Severity(FailureSeverity severity) => severity switch
    {
        FailureSeverity.Low => "Düşük", FailureSeverity.Medium => "Orta", FailureSeverity.High => "Yüksek", FailureSeverity.Critical => "⚠ Kritik", _ => severity.ToString()
    };
    public static string Failure(FailureStatus status) => status switch
    {
        FailureStatus.Open => "Açık", FailureStatus.InReview => "İncelemede", FailureStatus.Resolved => "Çözüldü", FailureStatus.Cancelled => "İptal", _ => status.ToString()
    };
}
