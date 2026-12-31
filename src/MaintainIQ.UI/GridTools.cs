using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Base;
using DevExpress.XtraPrinting;
using DevExpress.XtraTreeList;

namespace MaintainIQ.UI;

/// <summary>Kullanıcıya özel tablo düzeni (sütun sırası, genişlik, filtre).</summary>
internal sealed class GridLayoutFile
{
    private readonly string _path;
    private readonly Action<string> _save;
    private readonly Action<string> _restore;

    private GridLayoutFile(string path, Action<string> save, Action<string> restore) =>
        (_path, _save, _restore) = (path, save, restore);

    public static GridLayoutFile For(BaseView view, string path) => new(path, view.SaveLayoutToXml, view.RestoreLayoutFromXml);
    public static GridLayoutFile For(TreeList tree, string path) => new(path, tree.SaveLayoutToXml, tree.RestoreLayoutFromXml);

    public static string PathFor(int userId, string module) => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MaintainIQ", "layouts", userId.ToString(), module + ".xml");

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        _save(_path);
    }

    /// <summary>Kayıtlı düzen yoksa veya dosya bozuksa varsayılan düzenle devam edilir.</summary>
    public bool TryRestore()
    {
        if (!File.Exists(_path)) return false;
        try { _restore(_path); return true; }
        catch (Exception exception) { UiErrors.Log(exception); return false; }
    }
}

internal static class GridExport
{
    public static bool Prompt(IWin32Window owner, string fileName, GridControl grid, string sheet) =>
        Prompt(owner, fileName, path => Save(grid, path, sheet));

    public static bool Prompt(IWin32Window owner, string fileName, TreeList tree, string sheet) =>
        Prompt(owner, fileName, path => Save(tree, path, sheet));

    public static bool Prompt(IWin32Window owner, string fileName, DevExpress.XtraPivotGrid.PivotGridControl pivot) =>
        Prompt(owner, fileName, path =>
        {
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".xlsx": pivot.ExportToXlsx(path); break;
                case ".pdf": pivot.ExportToPdf(path); break;
                case ".csv": pivot.ExportToCsv(path, new CsvExportOptionsEx { Encoding = new System.Text.UTF8Encoding(true), ExportType = DevExpress.Export.ExportType.WYSIWYG }); break;
                default: throw Unsupported();
            }
        });

    public static void Save(GridControl grid, string path, string sheet)
    {
        switch (Path.GetExtension(path).ToLowerInvariant())
        {
            case ".xlsx": grid.ExportToXlsx(path, Xlsx(sheet)); break;
            case ".pdf": grid.ExportToPdf(path); break;
            case ".csv": grid.ExportToCsv(path, Csv(DevExpress.Export.ExportType.DataAware)); break;
            default: throw Unsupported();
        }
    }

    public static void Save(TreeList tree, string path, string sheet)
    {
        switch (Path.GetExtension(path).ToLowerInvariant())
        {
            case ".xlsx":
                // Ağaçta enum değerleri ekrandaki Türkçe metinle aktarılır; tarih sütunu yoktur.
                tree.ExportToXlsx(path, new XlsxExportOptionsEx
                {
                    ExportType = DevExpress.Export.ExportType.WYSIWYG, TextExportMode = TextExportMode.Text, SheetName = sheet
                });
                break;
            case ".pdf": tree.ExportToPdf(path); break;
            case ".csv": tree.ExportToCsv(path, Csv(DevExpress.Export.ExportType.WYSIWYG)); break;
            default: throw Unsupported();
        }
    }

    private static XlsxExportOptionsEx Xlsx(string sheet) => new()
    {
        ExportType = DevExpress.Export.ExportType.DataAware,
        SheetName = sheet,
        AllowLookupValues = DevExpress.Utils.DefaultBoolean.False
    };

    // BOM, Türkçe karakterlerin Excel'de doğru açılmasını sağlar.
    private static CsvExportOptionsEx Csv(DevExpress.Export.ExportType type) => new()
    {
        ExportType = type, TextExportMode = TextExportMode.Text, Encoding = new System.Text.UTF8Encoding(true)
    };

    private static bool Prompt(IWin32Window owner, string fileName, Action<string> save)
    {
        using var dialog = new SaveFileDialog { Filter = "Excel|*.xlsx|PDF|*.pdf|CSV|*.csv", FileName = fileName, AddExtension = true };
        if (dialog.ShowDialog(owner) != DialogResult.OK) return false;
        save(dialog.FileName);
        return true;
    }

    private static Domain.Common.DomainValidationException Unsupported() =>
        new("Dosya uzantısı .xlsx, .pdf veya .csv olmalıdır.");
}
