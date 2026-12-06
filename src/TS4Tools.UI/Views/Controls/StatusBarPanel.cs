using Avalonia;
using Avalonia.Controls;

namespace TS4Tools.UI.Views.Controls;

/// <summary>The role of a child of a <see cref="StatusBarPanel"/>, which decides where it is and when it gives way.</summary>
public enum StatusBarRole
{
    /// <summary>The status text, at the left. It keeps <see cref="StatusBarPanel.MinStatusWidth"/> before the path
    /// keeps its minimum, and it gets the spare width when everything fits.</summary>
    Status,

    /// <summary>The items that keep their width (the progress with Stop, the filter hint and the count), after the
    /// status.</summary>
    Fixed,

    /// <summary>The path of the package, at the right edge. It gives way first, down to
    /// <see cref="StatusBarPanel.MinTrailingWidth"/>.</summary>
    Trailing,
}

/// <summary>
/// The layout of the status bar (issues #251 and #253): the status at the left, then the items that keep their width
/// (the progress, the filter hint and the count), and the path of the package at the right edge. Each child says
/// what it is with the attached property <see cref="RoleProperty"/>.
/// </summary>
/// <remarks>
/// <para>No legacy counterpart: s4pe has no status bar for these texts (its only status text is the progress label
/// lbProgress, legacy_references/Sims4Tools/s4pe/MainForm.cs lines 107, 1985, 2056, 2064).</para>
/// <para>The width is given in this order, and each step gets at most what is left:</para>
/// <list type="number">
/// <item>the items of fixed width, all that they need;</item>
/// <item>the status, up to <see cref="MinStatusWidth"/> (a status that needs less gets only its need, and an empty
/// status gets nothing);</item>
/// <item>the path, up to <see cref="MinTrailingWidth"/> (or its need, when that is less);</item>
/// <item>the status, the rest of its need;</item>
/// <item>the path, the rest of its need.</item>
/// </list>
/// <para>So the path gives way first, down to its minimum. Then the status gives way, down to its minimum. Then the
/// path gives way below its minimum, then the status below its minimum. The items of fixed width give way last: when
/// even they do not fit, they get the whole width and the status and the path get none. Such a child is arranged
/// narrower than it needs and must clip what does not fit (the main window sets <c>ClipToBounds</c> on it, so the
/// end of it is cut: the count, then the hint). Every child stays inside the panel.</para>
/// <para>When everything fits, the status gets the spare width, so that the items of fixed width (the count) stay
/// next to the path, as in the <c>Grid</c> that this panel replaced (issue #251).</para>
/// <para>Why a panel: in a <c>Grid</c> an <c>Auto</c> column always gets the width its content needs, so a long path
/// cannot give way to the status in the <c>*</c> column. A <c>DockPanel</c> gives the width to the child that is
/// declared first, and the path has to be the last in the visual order and the first to lose width.</para>
/// <para>Why an attached property and not the order of the children: the panel can then tell a child with a wrong
/// role from a missing one. The order of the children in the markup does not matter, and a role can be missing (it
/// gets no width). Two children with the same role are an error: the measure throws
/// <see cref="InvalidOperationException"/>, because the panel would show only one of them. A child with no role set
/// has the role <see cref="StatusBarRole.Status"/>.</para>
/// </remarks>
public sealed class StatusBarPanel : Panel
{
    /// <summary>The role of a child. The default is <see cref="StatusBarRole.Status"/>.</summary>
    public static readonly AttachedProperty<StatusBarRole> RoleProperty =
        AvaloniaProperty.RegisterAttached<StatusBarPanel, Control, StatusBarRole>("Role", StatusBarRole.Status,
            validate: Enum.IsDefined);

    public static StatusBarRole GetRole(Control element) => element.GetValue(RoleProperty);

    public static void SetRole(Control element, StatusBarRole value) => element.SetValue(RoleProperty, value);

    /// <summary>
    /// The width below which the trailing element does not shrink while the status can still give way: room for the
    /// ellipsis and a file name. Not negative, and a number.
    /// </summary>
    public static readonly StyledProperty<double> MinTrailingWidthProperty =
        AvaloniaProperty.Register<StatusBarPanel, double>(nameof(MinTrailingWidth), 160,
            validate: IsWidth);

    public double MinTrailingWidth
    {
        get => GetValue(MinTrailingWidthProperty);
        set => SetValue(MinTrailingWidthProperty, value);
    }

    /// <summary>
    /// The width that the status keeps before the path keeps its <see cref="MinTrailingWidth"/> (issue #253). It is
    /// room for the ellipsis and a few words (about 17 characters of the default font), so that the user sees that
    /// there is a status and what it is about, and can reach its tooltip with the mouse. Not negative, and a number.
    /// </summary>
    public static readonly StyledProperty<double> MinStatusWidthProperty =
        AvaloniaProperty.Register<StatusBarPanel, double>(nameof(MinStatusWidth), 120,
            validate: IsWidth);

    public double MinStatusWidth
    {
        get => GetValue(MinStatusWidthProperty);
        set => SetValue(MinStatusWidthProperty, value);
    }

    static StatusBarPanel()
    {
        // Only the arrange reads the minimums: the measure asks each child for its need and nothing more.
        AffectsArrange<StatusBarPanel>(MinTrailingWidthProperty, MinStatusWidthProperty);
        // A new role moves the child and changes the duplicate check, so the panel measures again.
        AffectsParentMeasure<StatusBarPanel>(RoleProperty);
    }

    private static bool IsWidth(double width) => double.IsFinite(width) && width >= 0;

    /// <summary>The child of each role, or null. Throws when two children have the same role.</summary>
    private (Control? Status, Control? Fixed, Control? Trailing) Roles()
    {
        Control? status = null, fixedItems = null, trailing = null;
        foreach (var child in Children)
        {
            ref var slot = ref status;
            switch (GetRole(child))
            {
                case StatusBarRole.Fixed:
                    slot = ref fixedItems;
                    break;
                case StatusBarRole.Trailing:
                    slot = ref trailing;
                    break;
            }
            if (slot != null)
                throw new InvalidOperationException(
                    $"StatusBarPanel takes one child of each role, and two children have the role {GetRole(child)}.");
            slot = child;
        }
        return (status, fixedItems, trailing);
    }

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
        _ = Roles();
        var unlimited = availableSize.WithWidth(double.PositiveInfinity);
        double width = 0, height = 0;
        foreach (var child in Children)
        {
            child.Measure(unlimited);
            width += child.DesiredSize.Width;
            height = Math.Max(height, child.DesiredSize.Height);
        }
        return new Size(Math.Min(width, availableSize.Width), height);
    }

    /// <summary>
    /// Gives each child its part of the width. A child that gets less than it needs must handle that in its own
    /// arrange: a <c>TextBlock</c> with <c>TextTrimming</c> cuts its text to the width that it is arranged in.
    /// </summary>
    protected override Size ArrangeOverride(Size finalSize)
    {
        var (status, fixedItems, trailing) = Roles();
        var (statusWidth, fixedWidth, trailingWidth) = Split(finalSize.Width,
            status?.DesiredSize.Width ?? 0, fixedItems?.DesiredSize.Width ?? 0, trailing?.DesiredSize.Width ?? 0);
        status?.Arrange(new Rect(0, 0, statusWidth, finalSize.Height));
        fixedItems?.Arrange(new Rect(statusWidth, 0, fixedWidth, finalSize.Height));
        // The trailing element is at the right edge.
        trailing?.Arrange(new Rect(finalSize.Width - trailingWidth, 0, trailingWidth, finalSize.Height));
        return finalSize;
    }

    /// <summary>
    /// The widths for the status, the items of fixed width and the trailing element in <paramref name="available"/>,
    /// in the order of the rules in the remarks of the class. The three widths add up to <paramref name="available"/>,
    /// so the count stays next to the path.
    /// </summary>
    private (double Status, double Fixed, double Trailing) Split(double available, double statusNeed, double fixedNeed,
        double trailingNeed)
    {
        var left = Math.Max(0, available);

        double Take(double want)
        {
            var given = Math.Clamp(want, 0, left);
            left -= given;
            return given;
        }

        var fixedWidth = Take(fixedNeed);
        var statusWidth = Take(Math.Min(statusNeed, MinStatusWidth));
        var trailingWidth = Take(Math.Min(trailingNeed, MinTrailingWidth));
        statusWidth += Take(statusNeed - statusWidth);
        trailingWidth += Take(trailingNeed - trailingWidth);
        // What is left goes to the status, so that the items of fixed width stay next to the trailing element.
        statusWidth += left;
        return (statusWidth, fixedWidth, trailingWidth);
    }
}
