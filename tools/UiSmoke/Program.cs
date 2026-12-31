using MaintainIQ.Services.Authentication;
using MaintainIQ.UI;
using Microsoft.Extensions.DependencyInjection;

// Local manual QA host. Uses real demo authentication, never modifies credentials,
// and is not an entry point or an automatic-login mode of the shipped application.
internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        try { Run(args); }
        catch(Exception exception)
        {
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory,"UiSmoke.error.log"),exception.ToString());
            Console.Error.WriteLine(exception.GetType().Name+": "+exception.Message);
            Environment.ExitCode=1;
        }
    }

    private static void Run(string[] args)
    {
        if (args is ["--export-value-check"])
        {
            ExportCheck.CheckValues();
            return;
        }
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        UiTheme.Apply();
        if (args is ["--export-check", var outputPath])
        {
            ExportCheck.Run(outputPath);
            return;
        }
        if (args is ["--ui-check"])
        {
            Environment.ExitCode = UiCheck.Run();
            return;
        }
        if (args is ["--render", var renderDirectory, "roles" or "modules" or "dialogs"])
        {
            LayoutPreview.Render(renderDirectory, args[2]);
            return;
        }
        if (args is ["--layout-only", ..])
        {
            LayoutPreview.Run(args.Length > 1 ? Enum.Parse<MaintainIQ.Domain.Enums.UserRole>(args[1], true) : MaintainIQ.Domain.Enums.UserRole.Admin);
            return;
        }
        using var config = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "appsettings.json")));
        using var provider = new ServiceCollection().AddApplication(config.RootElement).AddScreens().BuildServiceProvider();
        provider.GetRequiredService<IAuthService>().LoginAsync("maintainiq.demo", "Demo12345!").GetAwaiter().GetResult();
        Application.Run(provider.GetRequiredService<MainForm>());
    }
}
