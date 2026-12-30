using MaintainIQ.Domain.Enums;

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
    public static string Severity(FailureSeverity severity) => severity switch
    {
        FailureSeverity.Low => "Düşük", FailureSeverity.Medium => "Orta", FailureSeverity.High => "Yüksek", FailureSeverity.Critical => "⚠ Kritik", _ => severity.ToString()
    };
    public static string Failure(FailureStatus status) => status switch
    {
        FailureStatus.Open => "Açık", FailureStatus.InReview => "İncelemede", FailureStatus.Resolved => "Çözüldü", FailureStatus.Cancelled => "İptal", _ => status.ToString()
    };
}
