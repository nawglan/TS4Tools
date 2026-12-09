// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: it shows a Sims 4 animation state machine as text and draws no graph.
// The converters of the state machine viewer window are a TS4Tools addition.

using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;
using TS4Tools.UI.Services;
using TS4Tools.UI.ViewModels.Editors.AsmViewer;
using TS4Tools.Wrappers;

namespace TS4Tools.UI.Views.Viewers;

/// <summary>The value converters of <see cref="AsmViewerWindow"/>.</summary>
public static class AsmViewerConverters
{
    // The arrow head: its length along the line, and its half width.
    private const double ArrowLength = 9;
    private const double ArrowHalfWidth = 4.5;

    /// <summary>A connection to the geometry of its line: see <see cref="LineGeometry"/>.</summary>
    public static readonly IValueConverter ConnectionGeometry =
        new FuncValueConverter<AsmConnectionViewModel?, Geometry?>(c => c is null ? null : LineGeometry(c.Shape, c.Points));

    /// <summary>The zoom of the diagram to a scale transform.</summary>
    public static readonly IValueConverter Scale = new FuncValueConverter<double, ITransform>(zoom => new ScaleTransform(zoom, zoom));

    /// <summary>A severity to the word of the checker output: <c>error</c>, <c>warning</c> or <c>note</c>.</summary>
    public static readonly IValueConverter SeverityWord =
        new FuncValueConverter<AsmSeverity, string>(severity => severity.ToString().ToLowerInvariant());

    /// <summary>
    /// The geometry of a line: a straight line for <see cref="AsmEdgeShape.Forward"/>, a cubic Bézier curve through the
    /// four points for <see cref="AsmEdgeShape.Backward"/> and <see cref="AsmEdgeShape.Loop"/>, and an arrow head at
    /// the last point. Null when the points do not fit the shape.
    /// </summary>
    public static Geometry? LineGeometry(AsmEdgeShape shape, IReadOnlyList<(double X, double Y)> points)
    {
        bool curve = shape is AsmEdgeShape.Backward or AsmEdgeShape.Loop;
        if (points.Count != (curve ? 4 : 2))
            return null;
        var p = points.Select(point => new Point(point.X, point.Y)).ToArray();

        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(p[0], isFilled: false);
            if (curve)
                context.CubicBezierTo(p[1], p[2], p[3]);
            else
                context.LineTo(p[1]);
            context.EndFigure(isClosed: false);

            var (left, tip, right) = ArrowHead(p);
            context.BeginFigure(left, isFilled: false);
            context.LineTo(tip);
            context.LineTo(right);
            context.EndFigure(isClosed: false);
        }
        return geometry;
    }

    /// <summary>
    /// The two ends and the tip of the arrow head at the last point. It points along the end of the line, from the
    /// point before the last one: for a curve, that is the last control point.
    /// </summary>
    internal static (Point Left, Point Tip, Point Right) ArrowHead(IReadOnlyList<Point> points)
    {
        var tip = points[^1];
        var direction = new Vector(tip.X - points[^2].X, tip.Y - points[^2].Y);
        var unit = direction.Length > 0 ? direction / direction.Length : new Vector(1, 0);
        var normal = new Vector(-unit.Y, unit.X);
        var back = tip - (unit * ArrowLength);
        return (back + (normal * ArrowHalfWidth), tip, back - (normal * ArrowHalfWidth));
    }
}
