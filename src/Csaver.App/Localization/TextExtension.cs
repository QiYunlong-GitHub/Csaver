using System.Windows.Data;
using System.Windows.Markup;
using Csaver.Application;
using Csaver.Presentation;

namespace Csaver.App.Localization;

// The shared localizer for XAML. App startup sets it before any window is created.
public static class LocalizationHost
{
    private static Localizer? localizer;

    // True once startup has set the localizer with the saved or Windows language.
    public static bool IsConfigured { get; private set; }

    public static Localizer Localizer
    {
        get => localizer ??= new Localizer(new LocalizationService());
        set
        {
            localizer = value;
            IsConfigured = true;
        }
    }
}

// {loc:Text Key} binds to the catalog entry, so the text follows a language change without a restart.
[MarkupExtensionReturnType(typeof(object))]
public sealed class TextExtension : MarkupExtension
{
    public TextExtension() { }

    public TextExtension(string key) => Key = key;

    [ConstructorArgument("key")]
    public string Key { get; set; } = string.Empty;

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding($"[{Key}]") { Source = LocalizationHost.Localizer, Mode = BindingMode.OneWay }.ProvideValue(serviceProvider);
}
