using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace TS4Tools.UI.Views.Controls;

/// <summary>
/// Hosts the preview editor, scaled by the preview zoom factor, and always gives it the whole area.
/// </summary>
/// <remarks>
/// <para>Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 2837-2846 (a text preview's RichTextBox gets
/// ZoomFactor = PreviewZoomFactor); s4pe docks the preview control with DockStyle.Fill (lines 2947-2983), so the
/// control fills the panel at every zoom.</para>
/// <para>This replaces a <c>LayoutTransformControl</c> (issue #125). That control arranges its child at the child's
/// desired size whenever the arranged size is smaller than the desired size in either direction. With layout rounding
/// the preview column is measured at a fractional width (for example 450.4) but arranged at the rounded width (450),
/// so any editor that asked for the full width (one with a <c>*,Auto</c> header grid, a text box on a long line) was
/// arranged at its desired height instead: one text line under the header, centred in the panel.</para>
/// <para>Here the child is measured with the available size divided by <see cref="Zoom"/> and arranged at the final
/// size divided by <see cref="Zoom"/>, then drawn scaled from the top-left corner, so it fills the host exactly at any
/// zoom. A child larger than that is clipped (it scrolls itself), as any other control would be. <c>Padding</c> is
/// honoured (unscaled, around the scaled child).</para>
/// </remarks>
public sealed class PreviewZoomHost : Decorator
{
    /// <summary>The scale applied to the child (1 is unscaled).</summary>
    public static readonly StyledProperty<double> ZoomProperty =
        AvaloniaProperty.Register<PreviewZoomHost, double>(nameof(Zoom), 1.0, validate: z => z > 0 && double.IsFinite(z));

    static PreviewZoomHost()
    {
        AffectsMeasure<PreviewZoomHost>(ZoomProperty);
        ClipToBoundsProperty.OverrideDefaultValue<PreviewZoomHost>(true);
    }

    /// <summary>Gets or sets the scale applied to the child.</summary>
    public double Zoom
    {
        get => GetValue(ZoomProperty);
        set => SetValue(ZoomProperty, value);
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ChildProperty && change.OldValue is Control old)
        {
            // The host put the scale on the old child; take it off again.
            old.RenderTransform = null;
        }
        if (change.Property == ZoomProperty || change.Property == ChildProperty)
        {
            ApplyScale();
        }
    }

    private void ApplyScale()
    {
        if (Child is not { } child) return;
        child.RenderTransformOrigin = RelativePoint.TopLeft;
        child.RenderTransform = Zoom == 1.0 ? null : new ScaleTransform(Zoom, Zoom);
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        var padding = Padding;
        if (Child is not { } child) return new Size(padding.Left + padding.Right, padding.Top + padding.Bottom);
        var zoom = Zoom;
        var inner = availableSize.Deflate(padding);
        child.Measure(new Size(inner.Width / zoom, inner.Height / zoom));
        return new Size(child.DesiredSize.Width * zoom, child.DesiredSize.Height * zoom).Inflate(padding);
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Child is { } child)
        {
            var zoom = Zoom;
            var inner = finalSize.Deflate(Padding);
            child.Arrange(new Rect(Padding.Left, Padding.Top, inner.Width / zoom, inner.Height / zoom));
        }
        return finalSize;
    }
}
