using DevExpress.XtraEditors;
using MaintainIQ.Domain.Common;

namespace MaintainIQ.UI;

internal static class UiErrors
{
    public static void Show(Exception exception)
    {
        Log(exception);
        XtraMessageBox.Show(exception is DomainException ? exception.Message
            : exception is MaintainIQ.Data.Common.ConcurrencyException
                ? "Bu kayıt siz çalışırken başka bir kullanıcı tarafından değiştirildi. Listeyi yenileyip (F5) işlemi tekrar deneyin."
            : "İşlem tamamlanamadı. Veritabanı bağlantısını kontrol edip yeniden deneyin.",
            "MaintainIQ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    public static void Log(Exception? exception)
    {
        try
        {
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MaintainIQ", "logs");
            Directory.CreateDirectory(directory);
            File.AppendAllText(Path.Combine(directory, "application.log"),
                $"{DateTimeOffset.Now:O} {exception?.GetType().FullName}{Environment.NewLine}");
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
