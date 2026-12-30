using System.ComponentModel;
using MaintainIQ.Data.ReadModels;

namespace MaintainIQ.UI;

// Bind the same local DateTime to the screen and the exporter. Keep the original
// DTO for commands; persisted timestamps remain DateTimeOffset in UTC.
internal sealed class FailureGridRow(FailureListItemDto item)
{
    [Browsable(false)]
    public FailureListItemDto Item => item;
    public int Id => item.Id;
    public int EquipmentId => item.EquipmentId;
    public string EquipmentName => item.EquipmentName;
    public string CauseName => item.CauseName;
    public string ReportedBy => item.ReportedBy;
    public string Severity => UiLabels.Severity(item.Severity);
    public string Status => UiLabels.Failure(item.Status);
    public string Description => item.Description;
    public DateTime ReportedAt => item.ReportedAt.LocalDateTime;
    public string? WorkOrderNumber => item.WorkOrderNumber;
}

internal static class FailureGridExport
{
    public static void ConfigureDate(DevExpress.XtraGrid.Views.Grid.GridView view)
    {
        var column = view.Columns[nameof(FailureGridRow.ReportedAt)];
        column.DisplayFormat.FormatType = DevExpress.Utils.FormatType.DateTime;
        column.DisplayFormat.FormatString = "dd.MM.yyyy HH:mm";
    }

    public static void Xlsx(DevExpress.XtraGrid.GridControl grid, string path) =>
        grid.ExportToXlsx(path, new DevExpress.XtraPrinting.XlsxExportOptionsEx
        {
            ExportType = DevExpress.Export.ExportType.DataAware,
            SheetName = "Arızalar",
            AllowLookupValues = DevExpress.Utils.DefaultBoolean.False
        });
}
