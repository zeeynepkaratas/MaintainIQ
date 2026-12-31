using System.ComponentModel;
using DevExpress.XtraEditors;
using MaintainIQ.Data.ReadModels;
using MaintainIQ.Domain.Common;
using MaintainIQ.Services.Advisor;
using MaintainIQ.Services.Security;

namespace MaintainIQ.UI;

internal sealed class AdvisorPresenter(IRecommendationService recommendations, AdvisorSelection selection)
{
    public string Mode => selection.EffectiveMode == AdvisorMode.Rules ? "Kural motoru" : "Kural motoru + LLM özeti";
    public string? FallbackReason => selection.FallbackReason;
    public Task<IReadOnlyList<TrackedRecommendation>> LoadAsync() => recommendations.GetAsync(AnalyticsScope.Plant);
    public Task DecideAsync(Recommendation item, RecommendationDecision decision, string note) => recommendations.DecideAsync(item, decision, note);
}

internal sealed class AdvisorRow(TrackedRecommendation item)
{
    [Browsable(false)] public TrackedRecommendation Item => item;
    [DisplayName("Önem")] public string Severity => Label(item.Recommendation.Severity);
    [DisplayName("Kural")] public string Rule => item.Recommendation.RuleCode;
    [DisplayName("Öneri")] public string Title => item.Recommendation.Title;
    [DisplayName("Önerilen eylem")] public string Suggestion => item.Recommendation.SuggestedAction;
    [DisplayName("Durum")] public string State => item.Decision switch { RecommendationDecision.Applied => "Uygulandı", RecommendationDecision.Dismissed => "Kapatıldı", _ => "Bekliyor" };

    public static string Label(RecommendationSeverity value) => value switch { RecommendationSeverity.Critical => "⚠ Kritik", RecommendationSeverity.Warning => "Uyarı", _ => "Bilgi" };
    public static Color Color(RecommendationSeverity value) => value switch
    {
        RecommendationSeverity.Critical => UiColors.Of(Domain.Enums.Priority.Critical), RecommendationSeverity.Warning => UiColors.Of(Domain.Enums.Priority.High), _ => UiColors.Of(Domain.Enums.Priority.Normal)
    };
}

internal sealed class AdvisorForm : ModuleForm
{
    private readonly AdvisorPresenter _presenter;
    private readonly Navigator _navigator;
    private readonly ListGrid _grid;
    private readonly MemoEdit _detail = new() { Dock = DockStyle.Fill };
    private readonly ComboBoxEdit _scope = UiEditors.Combo([new Option<bool>(true, "Karar bekleyenler"), new Option<bool>(false, "Tüm öneriler")]);
    private readonly Card _detailCard;

    public AdvisorForm(AdvisorPresenter presenter, Navigator navigator, ICurrentUser user)
    {
        _presenter = presenter;
        _navigator = navigator;
        Text = "Advisor";
        Heading.Title = "Bakım danışmanı";
        Heading.Subtitle = "Kayıtlardan çıkarılan öneriler; her önerinin kanıtı yanında. Kararı siz verirsiniz.";
        _grid = new ListGrid(GridLayoutFile.PathFor(user.UserAccountId, "advisor")).Mark<AdvisorRow>(nameof(AdvisorRow.Severity), x => AdvisorRow.Color(x.Item.Recommendation.Severity));
        _detail.Properties.ReadOnly = true;
        _detail.Properties.BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder;
        _detail.Properties.Appearance.Font = new Font("Segoe UI", 10.5f);
        _detail.Properties.AppearanceReadOnly.BackColor = Color.White;
        _detailCard = new Card("Neden öneriliyor?", "Kanıt ve önerilen eylem", _detail);
        var split = new SplitContainer { Dock = DockStyle.Fill, Size = new Size(1200, 500), SplitterDistance = 760, SplitterWidth = 6, BackColor = UiColors.Canvas };
        split.Panel1.Controls.Add(_grid);
        split.Panel2.Controls.Add(_detailCard);
        Controls.Add(split);
        UiDesign.KeepRight(split, this, 400);
        var filters = new FilterBar().Field("Kapsam", _scope, 180);
        Controls.Add(filters);
        Controls.SetChildIndex(filters, Controls.GetChildIndex(Toolbar));
        split.BringToFront();
        _scope.SelectedIndexChanged += async (_, _) => await ExecuteAsync(ReloadAsync);
        _grid.View.FocusedRowChanged += (_, _) => ShowDetail();
        Action("Yenile (F5)", ReloadAsync);
        Action("İlgili kaydı aç", OpenRelatedAsync, icon: "equipment", primary: true);
        Action("Uygulandı", () => DecideAsync(RecommendationDecision.Applied, "Yapılan eylem"), icon: "check");
        Action("Öneriyi kapat", () => DecideAsync(RecommendationDecision.Dismissed, "Kapatma nedeni"), icon: "close");
        ListActions(_grid, "Advisor");
    }

    private Recommendation Selected() => _grid.Current<AdvisorRow>()?.Item.Recommendation ?? throw new DomainValidationException("Önce bir öneri seçin.");

    protected override async Task LoadAsync()
    {
        var all = await _presenter.LoadAsync();
        if (IsDisposed) return;
        var pending = all.Where(x => x.Decision is null).ToArray();
        var rows = _scope.Value<bool>() ? pending : all;
        _grid.Bind(rows.Select(x => new AdvisorRow(x)).ToArray(), nameof(AdvisorRow.Title), view =>
        {
            foreach (var (field, width) in new[] { (nameof(AdvisorRow.Severity), 120), (nameof(AdvisorRow.Rule), 55), (nameof(AdvisorRow.Title), 300), (nameof(AdvisorRow.Suggestion), 330), (nameof(AdvisorRow.State), 90) }) view.Columns[field].Width = width;
        });
        Metrics.Set(new("KARAR BEKLEYEN", pending.Length.ToString(), "Değerlendirilmemiş öneri", UiColors.Teal),
            new("KRİTİK", pending.Count(x => x.Recommendation.Severity == RecommendationSeverity.Critical).ToString(), "Öncelikli değerlendirme gerektirir", UiColors.Red),
            new("UYGULANAN", all.Count(x => x.Decision == RecommendationDecision.Applied).ToString(), $"Son {RecommendationService.DecisionValidDays} gün", UiColors.Teal),
            new("KAPATILAN", all.Count(x => x.Decision == RecommendationDecision.Dismissed).ToString(), $"Son {RecommendationService.DecisionValidDays} gün", UiColors.Muted));
        ShowEmpty(rows.Count == 0, "Bekleyen öneri yok", "Kurallar mevcut kayıtlarda eyleme değer bir durum bulmadı.");
        Status.Text = $"{_presenter.Mode}{(_presenter.FallbackReason is { } reason ? " • " + reason : "")} • Karar {RecommendationService.DecisionValidDays} gün geçerlidir; koşul sürerse öneri yeniden açılır.";
        ShowDetail();
    }

    private void ShowDetail()
    {
        if (_grid.Current<AdvisorRow>()?.Item is not { } item) { _detailCard.SetMessage("Bir öneri seçin."); return; }
        _detailCard.SetMessage(null);
        var r = item.Recommendation;
        _detail.Text = string.Join(Environment.NewLine, new[] { r.Title, "", r.Description, "", "KANIT" }.Concat(r.Evidence.Select(x => "• " + x)).Concat(["", "ÖNERİLEN EYLEM", r.SuggestedAction])
            .Concat(item.Decision is null ? [] : ["", "KARAR", $"{(item.Decision == RecommendationDecision.Applied ? "Uygulandı" : "Kapatıldı")} • {item.DecidedBy} • {item.DecidedAt?.LocalDateTime:dd.MM.yyyy HH:mm}", item.Note ?? ""]))
            .Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
    }

    private Task OpenRelatedAsync()
    {
        var item = Selected();
        if (item.MaintenancePlanId is int plan) _navigator.Open<MaintenancePlanForm>(plan);
        else if (item.SparePartId is int part) _navigator.Open<InventoryForm>(part);
        else if (item.EquipmentId is int equipment) _navigator.Open<EquipmentForm>(equipment);
        else throw new DomainValidationException("Bu öneri tek bir kayda bağlı değil.");
        return Task.CompletedTask;
    }

    private async Task DecideAsync(RecommendationDecision decision, string caption)
    {
        var item = Selected();
        using var dialog = new TextDialog(item.Title, caption + " *", $"{caption} zorunludur.", 500);
        if (dialog.ShowDialog(this) == DialogResult.OK)
            await SaveAsync(() => _presenter.DecideAsync(item, decision, dialog.Value), "Karar kaydedildi", item.Title);
    }
}
