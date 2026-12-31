using DevExpress.Utils;
using DevExpress.XtraEditors;
using MaintainIQ.Domain.Entities;

namespace MaintainIQ.UI;

/// <summary>Gerekçe, yorum veya not alan tek alanlı pencere.</summary>
internal sealed class TextDialog : EditDialog
{
    private readonly MemoEdit _text = new();
    public string Value => _text.Text.Trim();

    public TextDialog(string title, string caption, string requiredMessage, int maxLength) : base(title)
    {
        Field(caption, _text);
        Rule(_text, FieldRule.Text(requiredMessage, maxLength));
    }
}

internal sealed class NumberDialog : EditDialog
{
    private readonly SpinEdit _value;
    public decimal Value => _value.Value;

    public NumberDialog(string title, string caption, decimal value, decimal minimum, decimal maximum, int decimals = 0) : base(title)
    {
        _value = UiEditors.Number(value, minimum, maximum, decimals);
        Field(caption, _value);
    }
}

internal sealed class AssignDialog : EditDialog
{
    private readonly LookUpEdit _technician;
    private readonly DateEdit _start = FilterBar.Date(DateTime.Today);
    private readonly SpinEdit _hours;
    public int TechnicianId => _technician.Id();
    public Domain.ValueObjects.DateRange Window =>
        new(new DateTimeOffset(_start.DateTime), new DateTimeOffset(_start.DateTime.AddHours((double)_hours.Value)));

    public AssignDialog(string order, IEnumerable<Technician> technicians, int? selected, DateTime start, decimal hours)
        : base($"{order} • Teknisyene ata")
    {
        _technician = UiEditors.Lookup(technicians.Where(x => x.IsActive)
            .Select(x => new Option<int>(x.Id, x.Specialty is null ? x.FullName : $"{x.FullName} • {x.Specialty}")), selected ?? 0, "Teknisyen seçin");
        _start.Properties.CalendarTimeEditing = DefaultBoolean.True;
        _start.Properties.DisplayFormat.FormatString = _start.Properties.EditFormat.FormatString = "dd.MM.yyyy HH:mm";
        _start.Properties.Mask.EditMask = "dd.MM.yyyy HH:mm";
        _start.DateTime = start;
        _hours = UiEditors.Number(hours, 0.25m, 240m, 2);
        Field("Teknisyen *", _technician);
        Field("Başlangıç *", _start);
        Field("Süre (saat) *", _hours);
        Rule(_technician, FieldRule.Selected("Teknisyen seçin."));
    }
}

internal sealed class AddPartDialog : EditDialog
{
    private readonly LookUpEdit _part;
    private readonly SpinEdit _quantity = UiEditors.Number(1, 0.01m, 1_000_000m, 2);
    public int PartId => _part.Id();
    public decimal Quantity => _quantity.Value;

    public AddPartDialog(IEnumerable<Services.Inventory.PartOption> parts) : base("İş emrine parça ekle")
    {
        _part = UiEditors.Lookup(parts.Select(x => new Option<int>(x.Id, $"{x.Code} • {x.Name} (stok {x.StockQuantity:0.##})")), 0, "Parça seçin");
        Field("Parça *", _part);
        Field("Miktar *", _quantity);
        Field("", new LabelControl { Text = "Stok, iş emri tamamlandığında düşer.", ForeColor = UiColors.Muted });
        Rule(_part, FieldRule.Selected("Parça seçin."));
    }
}

internal sealed class ChangePasswordDialog : EditDialog
{
    private readonly TextEdit _current = Password();
    private readonly TextEdit _new = Password();
    private readonly TextEdit _again = Password();
    public string Current => _current.Text;
    public string New => _new.Text;

    /// <param name="askCurrent">Kullanıcı kendi parolasını değiştirirken mevcut parola istenir.</param>
    public ChangePasswordDialog(string title, bool askCurrent) : base(title)
    {
        if (askCurrent)
        {
            Field("Mevcut parola *", _current);
            Rule(_current, FieldRule.Text("Mevcut parola zorunludur.", 200));
        }
        Field("Yeni parola *", _new);
        Field("Yeni parola tekrar *", _again);
        Rule(_new, new FieldRule(value => LoginForm.PasswordError(value?.ToString() ?? "", true)));
        Rule(_again, new FieldRule(value => (value?.ToString() ?? "") != _new.Text ? "Parolalar eşleşmiyor." : null));
    }

    internal static TextEdit Password()
    {
        var edit = new TextEdit();
        edit.Properties.UseSystemPasswordChar = true;
        return edit;
    }
}
