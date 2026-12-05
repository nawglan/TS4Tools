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
        // Only the arrange reads the minimum: the measure asks each child for its need and nothing more.
        AffectsArrange<StatusBarPanel>(MinTrailingWidthProperty);
    }

    private Control? Leading => Children.Count > 0 ? Children[0] : null;
    private Control? Trailing => Children.Count > 1 ? Children[1] : null;

    /// <summary>
    /// Measures each child with no limit of the width, and only that way: the desired size of a child is then the
    /// width that it needs. The widths that the children get are decided in <see cref="ArrangeOverride"/>.
    /// </summary>
    /// <remarks>
    /// A second measure with the width that a child gets would make the split go out of date. The layout system
    /// measures a parent again only when the desired size of a child changes, and a child that is measured in a
    /// width that it fills asks for that same width before and after its content grows. A status that became longer
    /// while the path was cut then stayed cut, and the path did not give way again.
    /// </remarks>
    protected override Size MeasureOverride(Size availableSize)
    {
        if (Children.Count > 2)
            throw new InvalidOperationException("StatusBarPanel takes two children: the leading one and the trailing one.");

        var unlimited = availableSize.WithWidth(double.PositiveInfinity);
        Leading?.Measure(unlimited);
        Trailing?.Measure(unlimited);
        var leading = Leading?.DesiredSize ?? default;
        var trailing = Trailing?.DesiredSize ?? default;
        return new Size(Math.Min(leading.Width + trailing.Width, availableSize.Width), Math.Max(leading.Height, trailing.Height));
    }

    /// <summary>
    /// Gives each child its part of the width. A child that gets less than it needs must handle that in its own
    /// arrange: a <c>TextBlock</c> with <c>TextTrimming</c> cuts its text to the width that it is arranged in.
    /// </summary>
    protected override Size ArrangeOverride(Size finalSize)
    {
        var (leadingWidth, trailingWidth) = Split(finalSize.Width);
        Leading?.Arrange(new Rect(0, 0, leadingWidth, finalSize.Height));
        // The trailing element is at the right edge.
        Trailing?.Arrange(new Rect(finalSize.Width - trailingWidth, 0, trailingWidth, finalSize.Height));
        return finalSize;
    }

    /// <summary>The widths for the leading and the trailing element in <paramref name="available"/>.</summary>
    private (double Leading, double Trailing) Split(double available)
    {
        var leadingNeed = Leading?.DesiredSize.Width ?? 0;
        var trailingNeed = Trailing?.DesiredSize.Width ?? 0;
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
