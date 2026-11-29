using Avalonia;
using Avalonia.Controls;

namespace TS4Tools.UI.Views.Controls;

/// <summary>
/// The row layout of an editor header: an information region and a trailing control region.
/// </summary>
/// <remarks>
/// <para>The first child is the leading region (left-aligned; it may wrap itself, for example a WrapPanel) and the
/// second child the trailing region. When both fit on one row, the trailing region is right-aligned on that row, as
/// the editors' <c>*,Auto</c> header grids did; otherwise it moves to a row of its own below, left-aligned, so nothing
/// is drawn over anything else at narrow preview widths (issue #125). Further children are not laid out.</para>
/// <para>No legacy counterpart: s4pe's preview controls have no header row (BuiltInValueControl.cs).</para>
/// </remarks>
public sealed class HeaderBar : Panel
{
    /// <summary>Horizontal gap between the two regions on one row.</summary>
    public static readonly StyledProperty<double> SpacingProperty =
        AvaloniaProperty.Register<HeaderBar, double>(nameof(Spacing), 16);

    /// <summary>Vertical gap between the rows when the trailing region moves down.</summary>
    public static readonly StyledProperty<double> LineSpacingProperty =
        AvaloniaProperty.Register<HeaderBar, double>(nameof(LineSpacing), 4);

    static HeaderBar()
    {
        AffectsMeasure<HeaderBar>(SpacingProperty, LineSpacingProperty);
    }

    /// <summary>Gets or sets the horizontal gap between the regions.</summary>
    public double Spacing
    {
        get => GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    /// <summary>Gets or sets the vertical gap between the rows.</summary>
    public double LineSpacing
    {
        get => GetValue(LineSpacingProperty);
        set => SetValue(LineSpacingProperty, value);
    }

    private Control? Leading => Children.Count > 0 && Children[0].IsVisible ? Children[0] : null;

    private Control? Trailing => Children.Count > 1 && Children[1].IsVisible ? Children[1] : null;

    // Whether the last measure put both regions on one row.
    private bool _oneRow = true;

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        var leading = Leading;
        var trailing = Trailing;
        var infinite = new Size(double.PositiveInfinity, availableSize.Height);

        trailing?.Measure(infinite);
        leading?.Measure(infinite);
        var trailingSize = trailing?.DesiredSize ?? default;
        var leadingNatural = leading?.DesiredSize ?? default;
        var gap = leading != null && trailing != null ? Spacing : 0;

        _oneRow = leadingNatural.Width + gap + trailingSize.Width <= availableSize.Width;
        if (_oneRow)
        {
            var width = double.IsInfinity(availableSize.Width)
                ? leadingNatural.Width
                : availableSize.Width - gap - trailingSize.Width;
            leading?.Measure(new Size(width, availableSize.Height));
            var leadingSize = leading?.DesiredSize ?? default;
            return new Size(leadingSize.Width + gap + trailingSize.Width, Math.Max(leadingSize.Height, trailingSize.Height));
        }

        leading?.Measure(availableSize);
        trailing?.Measure(availableSize);
        var top = leading?.DesiredSize ?? default;
        var bottom = trailing?.DesiredSize ?? default;
        return new Size(Math.Max(top.Width, bottom.Width), top.Height + LineSpacing + bottom.Height);
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        var leading = Leading;
        var trailing = Trailing;
        var trailingSize = trailing?.DesiredSize ?? default;
        var leadingSize = leading?.DesiredSize ?? default;

        if (_oneRow)
        {
            var gap = leading != null && trailing != null ? Spacing : 0;
            // Full-height slots: each region's own VerticalAlignment places it in the row. The leading region never
            // gets less than it was measured at: the final width can be a fraction of a pixel under the measured
            // width (layout rounding), and a WrapPanel given less would wrap an item below the row.
            var leadingWidth = Math.Max(leadingSize.Width, finalSize.Width - gap - trailingSize.Width);
            leading?.Arrange(new Rect(0, 0, leadingWidth, finalSize.Height));
            trailing?.Arrange(new Rect(finalSize.Width - trailingSize.Width, 0, trailingSize.Width, finalSize.Height));
        }
        else
        {
            leading?.Arrange(new Rect(0, 0, finalSize.Width, leadingSize.Height));
            var y = leading != null ? leadingSize.Height + LineSpacing : 0;
            trailing?.Arrange(new Rect(0, y, Math.Min(trailingSize.Width, finalSize.Width), trailingSize.Height));
        }
        return finalSize;
    }
}
