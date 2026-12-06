using Avalonia.Data.Converters;

namespace TS4Tools.UI.Views.Controls;

/// <summary>
/// Turns an empty text into null, for <c>ToolTip.Tip</c>: Avalonia shows a tooltip box for an empty string but none
/// for null (the status bar of issue #251 must not show an empty box for an empty status).
/// </summary>
/// <remarks>No legacy counterpart: s4pe has no such status bar tooltips (see <see cref="StatusBarPanel"/>).</remarks>
public static class NullWhenEmptyConverter
{
    public static readonly IValueConverter Instance = new FuncValueConverter<string?, string?>(text => string.IsNullOrEmpty(text) ? null : text);
}
