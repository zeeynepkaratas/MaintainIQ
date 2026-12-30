using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using MaintainIQ.Data.ReadModels;
using MaintainIQ.Domain.Enums;
using MaintainIQ.UI;

internal static class ExportCheck
{
    public static void CheckValues()
    {
        var zone = TimeZoneInfo.Local;
        foreach (var utc in new[]
        {
            new DateTimeOffset(2026, 12, 9, 1, 7, 56, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 11, 22, 32, 18, TimeSpan.Zero)
        })
        {
            var source = new FailureListItemDto { Id = 17, ReportedAt = utc,
                Severity = FailureSeverity.Medium, Status = FailureStatus.InReview };
            var row = new FailureGridRow(source);
            var expected = TimeZoneInfo.ConvertTime(utc, zone).DateTime;
            if (row.ReportedAt != expected || !ReferenceEquals(row.Item, source)
                || row.Id != source.Id || row.Status != "İncelemede" || row.Severity != "Orta")
                throw new InvalidOperationException("Export mapping check failed.");
            Console.WriteLine($"UTC {utc:yyyy-MM-dd HH:mm:ss} -> local {row.ReportedAt:yyyy-MM-dd HH:mm:ss}; command DTO preserved");
        }
    }
    // Uses the production row mapping and export path without SQL or credentials.
    public static void Run(string outputPath)
    {
        using var grid = new GridControl();
        using var view = new GridView(grid);
        grid.MainView = view;
        grid.BindingContext = new BindingContext();
        grid.DataSource = new[] { new FailureGridRow(new FailureListItemDto
        {
            Id = 1, EquipmentId = 1, EquipmentName = "Saat kontrolü",
            Description = "UTC tarihinin yerel saatle aktarım kontrolü",
            Severity = FailureSeverity.Medium, Status = FailureStatus.InReview,
            ReportedAt = new DateTimeOffset(2026, 12, 9, 1, 7, 56, TimeSpan.Zero),
            WorkOrderNumber = "WO-EXPORT-CHECK"
        }) };
        grid.CreateControl();
        grid.ForceInitialize();
        view.PopulateColumns();
        FailureGridExport.ConfigureDate(view);
        FailureGridExport.Xlsx(grid, outputPath);
        grid.ExportToCsv(Path.ChangeExtension(outputPath, ".csv"));
        File.WriteAllText(Path.ChangeExtension(outputPath, ".expected.txt"),
            new DateTimeOffset(2026, 12, 9, 1, 7, 56, TimeSpan.Zero).LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss"));
    }
}
