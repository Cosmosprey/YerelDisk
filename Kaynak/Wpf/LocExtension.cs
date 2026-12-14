using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;

namespace YerelDisk.Wpf;

// Claude 1.31.0 (language pilot): {local:Loc 'Türkçe metin'} resolves the text when the XAML is loaded.
// The Turkish text is the catalog key; with Turkish selected the value is returned unchanged.
// A template or a style setter runs the extension only once and every later instance would keep that first language, so
// there the extension returns a one-way binding to a small source object that is read again for each instance.
[MarkupExtensionReturnType(typeof(string))]
public sealed class LocExtension(string text) : MarkupExtension
{
    public string Text { get; set; } = text;
    public string? Context { get; set; }
    string Resolve() => Context is null ? L.T(Text) : L.C(Context, Text);

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        if (serviceProvider.GetService(typeof(IProvideValueTarget)) is IProvideValueTarget { TargetObject: { } target }
            && (target is SetterBase || target.GetType().Name == "SharedDp"))
            return new Binding(nameof(Current.Value)) { Source = new Current(this), Mode = BindingMode.OneWay };
        return Resolve();
    }

    // The text in the language that is selected when a template instance asks for it.
    public sealed class Current(LocExtension owner)
    {
        public string Value => owner.Resolve();
    }
}
