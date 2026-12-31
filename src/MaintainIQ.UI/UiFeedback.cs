using DevExpress.XtraBars.Alerter;
using DevExpress.XtraSplashScreen;
using MaintainIQ.Services.Maintenance;

namespace MaintainIQ.UI;

internal static class UiSplash
{
    public static void Show() => SplashScreenManager.ShowFluentSplashScreen(
        title: "MaintainIQ", subtitle: "Bakım operasyon merkezi",
        leftFooter: "NTP dönem projesi", rightFooter: "Başlatılıyor…");

    // Hata penceresi splash ekranının arkasında kalmasın diye her çıkış yolunda çağrılır.
    public static void Close() => SplashScreenManager.CloseForm(false);
}

internal static class UiOverlay
{
    private static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(250);

    /// <summary>İşlem kısa sürerse titreme olmaması için gösterge yalnızca gecikmeden sonra açılır.</summary>
    public static async Task RunAsync(Control owner, Func<Task> action)
    {
        var work = action();
        if (await Task.WhenAny(work, Task.Delay(Delay)) != work && owner is { IsDisposed: false, IsHandleCreated: true, Visible: true })
        {
            var overlay = SplashScreenManager.ShowOverlayForm(owner);
            try { await work; }
            finally { SplashScreenManager.CloseOverlayForm(overlay); }
            return;
        }
        await work;
    }
}

internal sealed class UiNotifier : IDisposable
{
    private readonly AlertControl _alerts = new() { AutoFormDelay = 5000, FormLocation = AlertFormLocation.BottomRight, AllowHtmlText = false };

    public void Show(Form owner, string title, string text)
    {
        var host = owner.MdiParent ?? owner;
        if (!host.IsDisposed && host.Visible) _alerts.Show(host, title, text);
    }

    public void Dispose() => _alerts.Dispose();
}

internal sealed record EngineNotice(string Title, string Text)
{
    /// <summary>Otomatik çalışmada yalnızca yeni iş emri veya hata bildirilir; elle çalıştırma her zaman yanıt verir.</summary>
    public static EngineNotice? Create(PlanGenerationResult result, bool manual)
    {
        if (result.FailedCount > 0)
            return new("Bakım motoru: dikkat gerekiyor", $"{result.FailedCount} plan işlenemedi, {result.CreatedCount} iş emri oluşturuldu.");
        if (result.CreatedCount > 0)
            return new("Yeni bakım iş emirleri", $"{result.CreatedCount} önleyici iş emri oluşturuldu.");
        return manual ? new("Bakım motoru çalıştı", "Vadesi gelen yeni bakım bulunmadı.") : null;
    }
}
