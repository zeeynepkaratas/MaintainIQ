using DevExpress.XtraEditors;
using DevExpress.XtraEditors.DXErrorProvider;

namespace MaintainIQ.UI;

// Form kuralları kullanıcıya erken geri bildirim verir; asıl kurallar domain/servis katmanındadır.
internal sealed class FieldRule(Func<object?, string?> check) : ValidationRule
{
    public override bool Validate(Control control, object value)
    {
        var error = check(value);
        ErrorText = error ?? "";
        ErrorType = ErrorType.Critical;
        return error is null;
    }

    public static FieldRule Text(string requiredMessage, int maxLength) => new(value =>
    {
        var text = value?.ToString()?.Trim() ?? "";
        return text.Length == 0 ? requiredMessage
            : text.Length > maxLength ? $"En fazla {maxLength} karakter girilebilir." : null;
    });

    public static FieldRule Selected(string requiredMessage) => new(value =>
        value is null or DBNull || Convert.ToInt32(value) <= 0 ? requiredMessage : null);
}

internal static class UiValidation
{
    /// <summary>Tüm kuralları çalıştırır; hata varsa ilk hatalı alana odaklanır.</summary>
    public static bool ValidateAndFocus(this DXValidationProvider provider)
    {
        if (provider.Validate()) return true;
        provider.GetInvalidControls().OrderBy(x => x.TabIndex).FirstOrDefault()?.Focus();
        return false;
    }
}
