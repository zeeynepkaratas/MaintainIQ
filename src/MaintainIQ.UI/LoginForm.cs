using DevExpress.XtraEditors;
using DevExpress.XtraEditors.DXErrorProvider;
using MaintainIQ.Services.Authentication;

namespace MaintainIQ.UI;

internal sealed class LoginPresenter(IAuthService auth, InitialSetupService setup)
{
    public Task<bool> NeedsSetupAsync() => setup.IsRequiredAsync();
    public async Task SubmitAsync(bool firstRun, string username, string password, string confirmation)
    {
        if (firstRun) await setup.CreateAdministratorAsync(username, password, confirmation);
        await auth.LoginAsync(username, password);
    }
}

internal sealed class LoginForm : XtraForm
{
    private readonly LoginPresenter _presenter;
    private readonly TextEdit _username = new();
    private readonly TextEdit _password = new();
    private readonly TextEdit _confirmation = new();
    private readonly LabelControl _confirmationLabel = new() { Text = "Parola tekrar" };
    private readonly LabelControl _hint = new() { Text = "Bağlantı kontrol ediliyor…", AutoSizeMode = LabelAutoSizeMode.Vertical };
    private readonly SimpleButton _submit = new() { Text = "Giriş yap", Enabled = false, Height = 42, Dock = DockStyle.Fill };
    private readonly DXValidationProvider _validation = new() { ValidationMode = ValidationMode.Manual };
    private bool _firstRun;

    public LoginForm(LoginPresenter presenter)
    {
        _presenter = presenter;
        Text = "MaintainIQ • Oturum aç";
        ClientSize = new Size(880, 540);
        Font = new Font("Segoe UI", 11);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        _password.Properties.UseSystemPasswordChar = true;
        _confirmation.Properties.UseSystemPasswordChar = true;
        BackColor = Color.White;
        var intro = new Panel { Dock = DockStyle.Left, Width = 330, BackColor = UiColors.Navy };
        var story = new Panel { Dock = DockStyle.Fill, Padding = new Padding(26, 30, 20, 20) };
        story.Controls.Add(new Label
        {
            Dock = DockStyle.Fill, Padding = new Padding(0, 16, 0, 0),
            Text = "Ekipman envanteri\n\nArıza ve iş emri takibi\n\nPlanlı bakım yönetimi",
            Font = new Font("Segoe UI", 11), ForeColor = Color.FromArgb(187, 207, 223)
        });
        story.Controls.Add(new Label
        {
            Dock = DockStyle.Top, Height = 108, Text = "Bakım,\nkontrol altında.",
            Font = new Font("Segoe UI", 20, FontStyle.Bold), ForeColor = Color.White
        });
        intro.Controls.Add(story);
        intro.Controls.Add(new BrandPanel());
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(44, 42, 44, 28), ColumnCount = 1, RowCount = 10, BackColor = Color.White };
        foreach (var height in new[] { 64, 52, 26, 42, 26, 42, 26, 42, 48 })
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        layout.Controls.Add(new LabelControl { Text = "Hoş geldin", Font = new Font("Segoe UI", 25, FontStyle.Bold) });
        layout.Controls.Add(_hint);
        layout.Controls.Add(new LabelControl { Text = "Kullanıcı adı" });
        layout.Controls.Add(_username);
        layout.Controls.Add(new LabelControl { Text = "Parola" });
        layout.Controls.Add(_password);
        layout.Controls.Add(_confirmationLabel);
        layout.Controls.Add(_confirmation);
        layout.Controls.Add(_submit);
        foreach (Control control in layout.Controls) control.Dock = DockStyle.Fill;
        _hint.Appearance.ForeColor = UiColors.Muted;
        foreach (var field in new[] { _username, _password, _confirmation })
        {
            field.Properties.Appearance.Font = new Font("Segoe UI", 11);
            field.Properties.Appearance.BackColor = UiColors.Canvas;
            field.Properties.Appearance.Options.UseBackColor = true;
            field.Properties.AutoHeight = false;
            field.Properties.BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.Simple;
        }
        UiDesign.Button(_submit, true);
        Controls.Add(layout);
        Controls.Add(intro);
        AcceptButton = _submit;
        _validation.SetValidationRule(_username, FieldRule.Text("Kullanıcı adı zorunludur.", 80));
        _validation.SetValidationRule(_password, new FieldRule(value => PasswordError(value?.ToString() ?? "", _firstRun)));
        _validation.SetValidationRule(_confirmation, new FieldRule(value =>
            _firstRun && (value?.ToString() ?? "") != _password.Text ? "Parolalar eşleşmiyor." : null));
        Shown += async (_, _) => { UiSplash.Close(); Activate(); await InitializeAsync(); };
        _submit.Click += async (_, _) => await SubmitAsync();
    }

    internal static string? PasswordError(string password, bool firstRun) =>
        password.Length == 0 ? "Parola zorunludur."
            : firstRun && password.Length < 8 ? "Parola en az 8 karakter olmalıdır." : null;

    protected override void Dispose(bool disposing)
    {
        if (disposing) _validation.Dispose();
        base.Dispose(disposing);
    }

    private async Task InitializeAsync()
    {
        try
        {
            _firstRun = await _presenter.NeedsSetupAsync();
            _confirmation.Visible = _confirmationLabel.Visible = _firstRun;
            _hint.Text = _firstRun ? "İlk kurulum: kendi yönetici hesabını oluştur.\nParola en az 8 karakter olmalıdır." : "Bakım operasyonlarını yönetmek için oturum aç.";
            _submit.Text = _firstRun ? "Yönetici hesabını oluştur" : "Giriş yap";
            _submit.Enabled = true;
            _username.Focus();
        }
        catch (Exception exception) { UiErrors.Show(exception); _hint.Text = "Bağlantı kurulamadı. Uygulamayı yeniden açıp deneyin."; }
    }

    private async Task SubmitAsync()
    {
        if (!_validation.ValidateAndFocus()) return;
        _submit.Enabled = false;
        try
        {
            await UiOverlay.RunAsync(this, () => _presenter.SubmitAsync(_firstRun, _username.Text, _password.Text, _confirmation.Text));
            _password.Text = _confirmation.Text = string.Empty;
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception exception) { UiErrors.Show(exception); }
        finally { _submit.Enabled = true; }
    }
}
