using DevExpress.LookAndFeel;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraGrid.Localization;

namespace MaintainIQ.UI;

/// <summary>Uygulama genelinde görünüm, yazı tipi ve DevExpress düğme metinleri. İlk pencereden önce çağrılır.</summary>
internal static class UiTheme
{
    public static void Apply()
    {
        WindowsFormsSettings.DefaultFont = new Font("Segoe UI", 10);
        UserLookAndFeel.Default.SetSkinStyle("Office 2019 Colorful");
        Localizer.Active = new EditorTexts();
        GridLocalizer.Active = new GridTexts();
        DevExpress.XtraPivotGrid.Localization.PivotGridLocalizer.Active = new PivotTexts();
    }

    private sealed class EditorTexts : Localizer
    {
        public override string GetLocalizedString(StringId id) => id switch
        {
            StringId.XtraMessageBoxYesButtonText => "&Evet",
            StringId.XtraMessageBoxNoButtonText => "&Hayır",
            StringId.XtraMessageBoxOkButtonText or StringId.OK => "Tamam",
            StringId.XtraMessageBoxCancelButtonText or StringId.Cancel => "İptal",
            StringId.DateEditToday => "Bugün",
            StringId.DateEditClear => "Temizle",
            _ => base.GetLocalizedString(id)
        };
    }

    private sealed class PivotTexts : DevExpress.XtraPivotGrid.Localization.PivotGridLocalizer
    {
        public override string GetLocalizedString(DevExpress.XtraPivotGrid.Localization.PivotGridStringId id) => id switch
        {
            DevExpress.XtraPivotGrid.Localization.PivotGridStringId.GrandTotal => "Genel toplam",
            DevExpress.XtraPivotGrid.Localization.PivotGridStringId.TotalFormat => "{0} toplamı",
            _ => base.GetLocalizedString(id),
        };
    }

    private sealed class GridTexts : GridLocalizer
    {
        public override string GetLocalizedString(GridStringId id) => id switch
        {
            GridStringId.FindControlFindButton => "Bul",
            GridStringId.FindControlClearButton => "Temizle",
            GridStringId.MenuColumnSortAscending => "Artan sırala",
            GridStringId.MenuColumnSortDescending => "Azalan sırala",
            GridStringId.MenuColumnClearSorting => "Sıralamayı kaldır",
            GridStringId.MenuColumnGroup => "Bu sütuna göre grupla",
            GridStringId.MenuColumnColumnCustomization => "Sütun seçici",
            GridStringId.MenuColumnBestFit => "En uygun genişlik",
            GridStringId.MenuColumnBestFitAllColumns => "Tüm sütunları sığdır",
            GridStringId.CustomizationCaption => "Sütunlar",
            _ => base.GetLocalizedString(id)
        };
    }
}
