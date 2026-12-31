using System.ComponentModel;
using System.Text.Json;
using DevExpress.XtraEditors;
using DevExpress.XtraTab;
using MaintainIQ.Data.ReadModels;
using MaintainIQ.Domain.Common;
using MaintainIQ.Domain.Entities;
using MaintainIQ.Domain.Enums;
using MaintainIQ.Services.Auditing;
using MaintainIQ.Services.Security;
using MaintainIQ.Services.Users;

namespace MaintainIQ.UI;

internal sealed class AdminPresenter(IUserManagementService users, IAuditQueryService audit, IPermissionService permissions)
{
    public bool CanManageUsers => permissions.HasPermission(Permission.ManageUsers);
    public Task<IReadOnlyList<UserListItemDto>> UsersAsync() => users.GetListAsync();
    public Task<IReadOnlyList<Technician>> FreeTechniciansAsync() => users.GetTechniciansWithoutAccountAsync();
    public Task CreateAsync(CreateUserCommand command) => users.CreateAsync(command);
    public Task UpdateAsync(UpdateUserCommand command) => users.UpdateAsync(command);
    public Task SetActiveAsync(int id, bool active) => users.SetActiveAsync(id, active);
    public Task ResetPasswordAsync(int id, string password) => users.ResetPasswordAsync(id, password);
    public Task<IReadOnlyList<AuditListItemDto>> AuditAsync(AuditFilter filter) => audit.SearchAsync(filter);
}

internal sealed class AdminForm : ModuleForm
{
    private readonly AdminPresenter _presenter;
    private readonly ListGrid _users;
    private readonly ListGrid _audit;
    private readonly MemoEdit _old = Json();
    private readonly MemoEdit _new = Json();
    private readonly XtraTabControl _tabs = new() { Dock = DockStyle.Fill };
    private readonly DateEdit _from = FilterBar.Date(DateTime.Today.AddDays(-7));
    private readonly DateEdit _to = FilterBar.Date(DateTime.Today);
    private readonly ComboBoxEdit _entity = UiEditors.Combo(new[] { "WorkOrder", "Equipment", "Failure", "SparePart", "Supplier", "Technician", "MaintenancePlan", "UserAccount", "Attachment", "AdvisorRecommendation" }
        .Select(x => new Option<string?>(x, UiLabels.AuditEntity(x))).Prepend(new Option<string?>(null, "Tüm kayıtlar")));

    public AdminForm(AdminPresenter presenter, ICurrentUser user)
    {
        _presenter = presenter;
        Text = "Yönetim";
        Heading.Title = presenter.CanManageUsers ? "Kullanıcılar ve denetim" : "Denetim kayıtları";
        Heading.Subtitle = "Hesapları ve rolleri yönetin; kim, neyi, ne zaman değiştirdi görün.";
        _users = new ListGrid(GridLayoutFile.PathFor(user.UserAccountId, "users"))
            .Mark<UserRow>(nameof(UserRow.State), x => x.Item.IsActive ? x.Locked ? UiColors.Amber : UiColors.Series1 : UiColors.Muted);
        _audit = new ListGrid(GridLayoutFile.PathFor(user.UserAccountId, "audit"));
        if (presenter.CanManageUsers)
        {
            var page = new XtraTabPage { Text = "Kullanıcılar" };
            page.Controls.Add(_users);
            _tabs.TabPages.Add(page);
        }
        var values = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = 190, ColumnCount = 2, BackColor = UiColors.Canvas };
        values.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        values.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        values.Controls.Add(new Card("Eski değer", "Değişiklikten önce", _old), 0, 0);
        values.Controls.Add(new Card("Yeni değer", "Değişiklikten sonra", _new), 1, 0);
        var auditPage = new XtraTabPage { Text = "Denetim kayıtları" };
        var filters = new FilterBar().Field("Başlangıç", _from, 125).Field("Bitiş", _to, 125).Field("Kayıt türü", _entity, 190);
        filters.Button("Uygula", true).Click += async (_, _) => await ExecuteAsync(ReloadAsync);
        auditPage.Controls.Add(_audit);
        auditPage.Controls.Add(values);
        auditPage.Controls.Add(filters);
        _tabs.TabPages.Add(auditPage);
        Controls.Add(_tabs);
        _tabs.BringToFront();
        _audit.View.FocusedRowChanged += (_, _) => ShowValues();
        var can = presenter.CanManageUsers;
        Action("Yenile (F5)", ReloadAsync);
        SimpleButton[] userActions =
        [
            Action("Yeni kullanıcı", CreateAsync, can, "add", true),
            Action("Düzenle", EditAsync, can),
            Action("Etkinleştir / kapat", ToggleAsync, can, "people"),
            Action("Parola sıfırla", ResetAsync, can, "key"),
        ];
        Action("Dışa aktar", () =>
        {
            var usersOpen = can && _tabs.SelectedTabPageIndex == 0;
            if (GridExport.Prompt(this, usersOpen ? "MaintainIQ-Kullanicilar" : "MaintainIQ-Denetim", usersOpen ? _users : _audit, usersOpen ? "Kullanıcılar" : "Denetim")) Status.Text = "Tablo dışa aktarıldı.";
            return Task.CompletedTask;
        });
        _tabs.SelectedPageChanged += (_, _) => { foreach (var button in userActions) button.Enabled = _tabs.SelectedTabPageIndex == 0; };
        NewRecord = can ? CreateAsync : null;
    }

    private UserListItemDto Selected() => _users.Current<UserRow>()?.Item ?? throw new DomainValidationException("Önce bir kullanıcı seçin.");

    protected override async Task LoadAsync()
    {
        IReadOnlyList<UserListItemDto> users = _presenter.CanManageUsers ? await _presenter.UsersAsync() : [];
        var audit = await _presenter.AuditAsync(new(new DateTimeOffset(_from.DateTime.Date), new DateTimeOffset(_to.DateTime.Date.AddDays(1)), _entity.Value<string?>()));
        if (IsDisposed) return;
        if (_presenter.CanManageUsers) _users.Bind(users.Select(x => new UserRow(x)).ToArray());
        _audit.Bind(audit.Select(x => new AuditRow(x)).ToArray());
        Metric[] changes =
        [
            new("DENETİM KAYDI", audit.Count.ToString(), $"{_from.DateTime:dd.MM} – {_to.DateTime:dd.MM.yyyy}", UiColors.Teal),
            new("BAŞARISIZ GİRİŞ", audit.Count(x => x.Action == "LoginFailed").ToString(), "Seçili dönemde", UiColors.Red)
        ];
        Metrics.Set(_presenter.CanManageUsers
            ? [new("ETKİN HESAP", users.Count(x => x.IsActive).ToString(), $"Toplam {users.Count} kullanıcı", UiColors.Teal),
               new("KİLİTLİ", users.Count(x => x.LockedUntil > DateTimeOffset.Now).ToString(), "Beş hatalı denemeden sonra", UiColors.Amber), .. changes]
            : changes);
        Status.Text = audit.Count == 2000 ? "En yeni 2000 kayıt gösteriliyor; tarih aralığını daraltın." : $"{audit.Count} denetim kaydı";
        ShowValues();
    }

    private void ShowValues()
    {
        var item = _audit.Current<AuditRow>()?.Item;
        _old.Text = Pretty(item?.OldValuesJson);
        _new.Text = Pretty(item?.NewValuesJson);
    }

    internal static string Pretty(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return "—";
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind != JsonValueKind.Object ? json
                : string.Join(Environment.NewLine, document.RootElement.EnumerateObject().Select(x => $"{x.Name}: {(x.Value.ValueKind == JsonValueKind.Null ? "—" : x.Value.ToString())}"));
        }
        catch (JsonException) { return json; }
    }

    private async Task CreateAsync()
    {
        using var dialog = new UserEditor(null, await _presenter.FreeTechniciansAsync());
        if (dialog.ShowDialog(this) == DialogResult.OK) await SaveAsync(() => _presenter.CreateAsync(dialog.Create()), "Kullanıcı oluşturuldu", dialog.Username);
    }

    private async Task EditAsync()
    {
        var user = Selected();
        using var dialog = new UserEditor(user, []);
        if (dialog.ShowDialog(this) == DialogResult.OK) await SaveAsync(() => _presenter.UpdateAsync(dialog.Update(user.Id)), "Kullanıcı güncellendi", dialog.Username);
    }

    private async Task ToggleAsync()
    {
        var user = Selected();
        if (Confirm($"{user.Username} hesabı {(user.IsActive ? "devre dışı bırakılsın" : "etkinleştirilsin")} mı?", "Hesap durumu"))
            await SaveAsync(() => _presenter.SetActiveAsync(user.Id, !user.IsActive), "Hesap durumu güncellendi", user.Username);
    }

    private async Task ResetAsync()
    {
        var user = Selected();
        using var dialog = new ChangePasswordDialog($"{user.Username} • Parola sıfırla", false);
        if (dialog.ShowDialog(this) == DialogResult.OK) await SaveAsync(() => _presenter.ResetPasswordAsync(user.Id, dialog.New), "Parola sıfırlandı", user.Username);
    }

    private static MemoEdit Json()
    {
        var memo = new MemoEdit();
        memo.Properties.ReadOnly = true;
        memo.Properties.BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder;
        memo.Properties.AppearanceReadOnly.BackColor = Color.White;
        memo.Properties.Appearance.Font = new Font("Consolas", 9.5f);
        return memo;
    }

    private sealed class UserRow(UserListItemDto item)
    {
        [Browsable(false)] public UserListItemDto Item => item;
        [Browsable(false)] public int Id => item.Id;
        [Browsable(false)] public bool Locked => item.LockedUntil > DateTimeOffset.Now;
        [DisplayName("Kullanıcı adı")] public string Username => item.Username;
        [DisplayName("Ad soyad")] public string Name => item.FullName;
        [DisplayName("Personel no")] public string Number => item.EmployeeNumber;
        [DisplayName("Rol")] public string Role => UiLabels.Role(item.Role);
        [DisplayName("Durum")] public string State => !item.IsActive ? "Devre dışı" : Locked ? $"Kilitli ({item.LockedUntil!.Value.LocalDateTime:HH:mm})" : "Etkin";
    }

    private sealed class AuditRow(AuditListItemDto item)
    {
        [Browsable(false)] public AuditListItemDto Item => item;
        [Browsable(false)] public long Id => item.Id;
        [DisplayName("Zaman")] public DateTime At => item.PerformedAt.LocalDateTime;
        [DisplayName("Kullanıcı")] public string By => item.PerformedBy;
        [DisplayName("İşlem")] public string Action => UiLabels.AuditAction(item.Action);
        [DisplayName("Kayıt türü")] public string Entity => UiLabels.AuditEntity(item.EntityName);
        [DisplayName("Kayıt no")] public string EntityId => item.EntityId;
    }
}

internal sealed class UserEditor : EditDialog
{
    private readonly LookUpEdit _person;
    private readonly TextEdit _username = new();
    private readonly ComboBoxEdit _role = UiEditors.Combo(Enum.GetValues<UserRole>().Select(x => new Option<UserRole>(x, UiLabels.Role(x))));
    private readonly TextEdit _number = new();
    private readonly TextEdit _first = new();
    private readonly TextEdit _last = new();
    private readonly TextEdit _specialty = new();
    private readonly TextEdit _password = ChangePasswordDialog.Password();
    private readonly TextEdit _again = ChangePasswordDialog.Password();
    public string Username => _username.Text.Trim();
    private bool Linked => _person.Id() > 0;
    private string? Specialty => _role.Value<UserRole>() == UserRole.Technician && _specialty.Text.Trim() is { Length: > 0 } text ? text : null;

    public UserEditor(UserListItemDto? user, IReadOnlyList<Technician> free) : base(user is null ? "Yeni kullanıcı" : "Kullanıcıyı düzenle")
    {
        ClientSize = new Size(640, user is null ? 560 : 400);
        _person = UiEditors.Lookup(free.Select(x => new Option<int>(x.Id, $"{x.EmployeeNumber} • {x.FullName}")).Prepend(new Option<int>(0, "Yeni personel")), 0, "Yeni personel");
        _role.Choose(user?.Role ?? UserRole.Operator);
        _username.Text = user?.Username ?? "";
        _number.Text = user?.EmployeeNumber ?? "";
        _number.ReadOnly = user is not null;
        _first.Text = user?.FirstName ?? "";
        _last.Text = user?.LastName ?? "";
        _specialty.Text = user?.Specialty ?? "";
        if (free.Count > 0) Field("Mevcut teknisyen", _person);
        Field("Kullanıcı adı *", _username);
        Field("Rol *", _role);
        Field("Personel no *", _number);
        Field("Ad *", _first);
        Field("Soyad *", _last);
        Field("Uzmanlık", _specialty);
        if (user is null)
        {
            Field("Parola *", _password);
            Field("Parola tekrar *", _again);
            Rule(_password, new FieldRule(value => LoginForm.PasswordError(value?.ToString() ?? "", true)));
            Rule(_again, new FieldRule(value => (value?.ToString() ?? "") != _password.Text ? "Parolalar eşleşmiyor." : null));
        }
        void Toggle()
        {
            if (Linked) _role.Choose(UserRole.Technician);
            _role.Enabled = _number.Enabled = _first.Enabled = _last.Enabled = !Linked;
            _specialty.Enabled = !Linked && _role.Value<UserRole>() == UserRole.Technician;
        }
        _person.EditValueChanged += (_, _) => Toggle();
        _role.SelectedIndexChanged += (_, _) => Toggle();
        Toggle();
        Rule(_username, FieldRule.Text("Kullanıcı adı zorunludur.", 80));
        foreach (var (field, message, length) in new[] { (_number, "Personel numarası zorunludur.", 30), (_first, "Ad zorunludur.", 80), (_last, "Soyad zorunludur.", 80) })
            Rule(field, new FieldRule(value =>
            {
                var text = value?.ToString()?.Trim() ?? "";
                return Linked ? null : text.Length == 0 ? message : text.Length > length ? $"En fazla {length} karakter girilebilir." : null;
            }));
    }

    public CreateUserCommand Create() => new(Username, _password.Text, _role.Value<UserRole>(), _number.Text.Trim(), _first.Text.Trim(), _last.Text.Trim(), Specialty, Linked ? _person.Id() : null);
    public UpdateUserCommand Update(int id) => new(id, Username, _role.Value<UserRole>(), _first.Text.Trim(), _last.Text.Trim(), Specialty);
}
