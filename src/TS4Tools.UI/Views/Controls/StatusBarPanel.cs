using Avalonia;
using Avalonia.Controls;

namespace TS4Tools.UI.Views.Controls;

/// <summary>
/// The layout of the status bar (issue #251): a leading element (the status, the progress and the counts) at the
/// left and a trailing element (the path of the package) at the right edge. When both do not fit, the trailing
/// element gives way first, down to <see cref="MinTrailingWidth"/>; only then does the leading element get less than
/// the width it needs.
/// </summary>
/// <remarks>
/// <para>No legacy counterpart: s4pe has no status bar for these texts (its only status text is the progress label
/// lbProgress, legacy_references/Sims4Tools/s4pe/MainForm.cs lines 107, 1985, 2056, 2064).</para>
/// <para>Why a panel: in a <c>Grid</c> an <c>Auto</c> column always gets the width its content needs, so a long path
/// cannot give way to the status in the <c>*</c> column. A <c>DockPanel</c> gives the width to the child that is
/// declared first, and the path has to be the last in the visual order and the first to lose width. The panel has
/// at most two children: the leading one first, the trailing one second. A third child is an error, because the
/// panel would not show it.</para>
/// </remarks>
public sealed class StatusBarPanel : Panel
{
    /// <summary>
    /// The width below which the trailing element does not shrink while the leading element can still give way: room
    /// for the ellipsis and a file name. Not negative, and a number.
    /// </summary>
    public static readonly StyledProperty<double> MinTrailingWidthProperty =
        AvaloniaProperty.Register<StatusBarPanel, double>(nameof(MinTrailingWidth), 160,
            validate: width => double.IsFinite(width) && width >= 0);

    public double MinTrailingWidth
    {
        get => GetValue(MinTrailingWidthProperty);
        set => SetValue(MinTrailingWidthProperty, value);
    }

    static StatusBarPanel()
    {
        AffectsMeasure<StatusBarPanel>(MinTrailingWidthProperty);
    }

    private double _leadingNeed;
    private double _trailingNeed;

    private Control? Leading => Children.Count > 0 ? Children[0] : null;
    private Control? Trailing => Children.Count > 1 ? Children[1] : null;

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Children.Count > 2)
            throw new InvalidOperationException("StatusBarPanel takes two children: the leading one and the trailing one.");

        // The widths that both ask for when nothing limits them. Arrange reuses them: it must not measure.
        Leading?.Measure(Size.Infinity);
        Trailing?.Measure(Size.Infinity);
        _leadingNeed = Leading?.DesiredSize.Width ?? 0;
        _trailingNeed = Trailing?.DesiredSize.Width ?? 0;

        var (leadingWidth, trailingWidth) = Split(availableSize.Width);
        Leading?.Measure(new Size(leadingWidth, availableSize.Height));
        Trailing?.Measure(new Size(trailingWidth, availableSize.Height));
        var leading = Leading?.DesiredSize ?? default;
        var trailing = Trailing?.DesiredSize ?? default;
        return new Size(leading.Width + trailing.Width, Math.Max(leading.Height, trailing.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var (leadingWidth, trailingWidth) = Split(finalSize.Width);
        Leading?.Arrange(new Rect(0, 0, leadingWidth, finalSize.Height));
        // The trailing element is at the right edge; when it is narrower than its slot it keeps its own width.
        var trailing = Trailing;
        if (trailing != null)
        {
            var width = Math.Min(trailing.DesiredSize.Width, trailingWidth);
            trailing.Arrange(new Rect(finalSize.Width - width, 0, width, finalSize.Height));
        }
        return finalSize;
    }

    /// <summary>The widths for the leading and the trailing element in <paramref name="available"/>.</summary>
    private (double Leading, double Trailing) Split(double available)
    {
        if (Leading is null || Trailing is null || double.IsInfinity(available))
            return (available, available);

        var leadingNeed = _leadingNeed;
        var trailingNeed = _trailingNeed;
        // Both fit: the leading element gets all the width that the trailing one does not need, so that what it docks
        // at its right (the count) stays next to the trailing element, as in the Grid that this panel replaced.
        if (leadingNeed + trailingNeed <= available) return (available - trailingNeed, trailingNeed);

        // The trailing element gives way first, but not below its minimum (or its own need, or the whole width, when
        // one of those is less: the element never gets more than the panel has, so it stays inside the panel).
        var floor = Math.Min(Math.Min(trailingNeed, MinTrailingWidth), available);
        var trailingWidth = Math.Clamp(available - leadingNeed, floor, trailingNeed);
        return (Math.Max(0, available - trailingWidth), trailingWidth);
    }
}
