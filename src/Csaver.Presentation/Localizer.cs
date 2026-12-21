using Csaver.Application;
using Csaver.Core;

namespace Csaver.Presentation;

// Bindable wrapper around LocalizationService. XAML binds to the indexer; a language change raises
// "Item[]", so every bound text updates without restarting the window.
public sealed class Localizer : ObservableObject
{
    public Localizer(LocalizationService service)
    {
        Service = service;
        service.CultureChanged += (_, _) =>
        {
            OnPropertyChanged("Item[]");
            OnPropertyChanged(nameof(CultureName));
            OnPropertyChanged(nameof(IsChinese));
            CultureChanged?.Invoke(this, EventArgs.Empty);
        };
    }

    public LocalizationService Service { get; }
    public string this[string key] => Service[key];
    public string CultureName => Service.Culture.Name;
    public bool IsChinese => Service.IsChinese;
    public event EventHandler? CultureChanged;

    public string Format(string key, params object?[] args) => Service.Format(key, args);
    public void SetCulture(string culture) => Service.SetCulture(culture);
    public bool TryGet(string key, out string text) => Service.TryGet(key, out text);
    public string Text(LocalizedText text) => Service.Text(text);

    // Shows a stored code (a status, state, or operation kind) in the current language. Each prefix is
    // tried in order, so "Status" looks up "Status.<code>". A code without an entry is shown unchanged.
    public string DisplayCode(string? code, params string[] prefixes)
    {
        if (string.IsNullOrWhiteSpace(code)) return string.Empty;
        var trimmed = code.Trim();
        foreach (var prefix in prefixes)
            if (Service.TryGet($"{prefix}.{trimmed}", out var text)) return text;
        return trimmed;
    }
}
