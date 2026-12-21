using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;
using Csaver.Presentation;

namespace Csaver.App.Localization;

// {loc:Value Path, Prefix=Status} shows a stored code (a status, state, or operation kind) in the
// current language through the catalog entry "<Prefix>.<code>". Several prefixes may be given,
// separated by semicolons; a code without an entry is shown unchanged.
[MarkupExtensionReturnType(typeof(object))]
public sealed class ValueExtension : MarkupExtension
{
    public ValueExtension() { }

    public ValueExtension(string path) => Path = path;

    [ConstructorArgument("path")]
    public string Path { get; set; } = string.Empty;

    public string Prefix { get; set; } = string.Empty;

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        LanguageAwareBinding.Provide(serviceProvider, Path,
            new CodeTextConverter(Prefix.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)));
}

// {loc:Size Path} shows a byte count such as "1.5 GB", or "Unknown" in the current language.
[MarkupExtensionReturnType(typeof(object))]
public sealed class SizeExtension : MarkupExtension
{
    public SizeExtension() { }

    public SizeExtension(string path) => Path = path;

    [ConstructorArgument("path")]
    public string Path { get; set; } = string.Empty;

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        LanguageAwareBinding.Provide(serviceProvider, Path, new SizeTextConverter());
}

internal static class LanguageAwareBinding
{
    // The second binding listens to the language, so the text follows a language change without a refresh.
    public static object Provide(IServiceProvider serviceProvider, string path, IMultiValueConverter converter)
    {
        var binding = new MultiBinding { Converter = converter, Mode = BindingMode.OneWay };
        binding.Bindings.Add(new Binding(path) { Mode = BindingMode.OneWay });
        binding.Bindings.Add(new Binding(nameof(Localizer.CultureName)) { Source = LocalizationHost.Localizer, Mode = BindingMode.OneWay });
        // DataGrid columns take the binding object itself; dependency properties take a binding expression.
        return serviceProvider.GetService(typeof(IProvideValueTarget)) is IProvideValueTarget { TargetProperty: DependencyProperty }
            ? binding.ProvideValue(serviceProvider)
            : binding;
    }
}

internal sealed class CodeTextConverter(string[] prefixes) : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture) =>
        values.Length > 0 && values[0] is { } value && value != DependencyProperty.UnsetValue
            ? LocalizationHost.Localizer.DisplayCode(value.ToString(), prefixes)
            : string.Empty;

    public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException("Displayed codes are read-only.");
}

internal sealed class SizeTextConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture) =>
        values.Length > 0 && values[0] is long bytes ? ByteSize.Format(bytes) : LocalizationHost.Localizer["Common.Unknown"];

    public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException("Displayed sizes are read-only.");
}
