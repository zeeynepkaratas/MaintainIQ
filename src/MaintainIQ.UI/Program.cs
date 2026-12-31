using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;

namespace MaintainIQ.UI;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => UiErrors.Show(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => UiErrors.Log(e.ExceptionObject as Exception);
        UiTheme.Apply();
        try
        {
            UiSplash.Show();
            using var config = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "appsettings.json")));
            using var provider = new ServiceCollection().AddApplication(config.RootElement).AddScreens().BuildServiceProvider();
            // Oturum kapatılınca giriş ekranına dönülür; pencere kapatılınca uygulama biter.
            while (true)
            {
                using (var login = provider.GetRequiredService<LoginForm>())
                    if (login.ShowDialog() != DialogResult.OK) return;
                using var main = provider.GetRequiredService<MainForm>();
                Application.Run(main);
                if (!main.SignedOut) return;
            }
        }
        catch (Exception exception) { UiSplash.Close(); UiErrors.Show(exception); }
    }
}

internal sealed record EngineSettings(bool RunOnStartup, int TimerIntervalMinutes);
