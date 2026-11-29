using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Themes.Fluent;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using AwesomeAssertions;
using SkiaSharp;
using TS4Tools.UI.ViewModels.Editors;
using TS4Tools.UI.Views.Controls;
using TS4Tools.UI.Views.Editors;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Layout of the editors in the preview panel (issue #125).
/// </summary>
/// <remarks>
/// The editors are hosted the way <c>MainWindow.axaml</c> hosts them: the preview zoom host, holding a
/// <c>ContentControl</c>, in the star row of a <c>*,Auto,Auto</c> grid inside the <c>2*</c> column of the main layout
/// grid. The window width is chosen so the preview column is a fractional number of pixels wide, as it usually is in
/// the app. No legacy counterpart: s4pe docks its WinForms preview controls with DockStyle.Fill (MainForm.cs lines
/// 2947-2983).
/// </remarks>
public sealed class PreviewLayoutTests
{
    // (1210 - 4) * 2/5 = 482.4: the preview column, 450.4 inside its 16 px padding.
    private const double WindowWidth = 1210;
    private const double WindowHeight = 643;

    /// <summary>Entry point of the headless session, with the app's theme and font so controls measure as in the app.</summary>
    public sealed class ThemedHeadlessApp : Application
    {
        public override void Initialize() => Styles.Add(new FluentTheme());

        public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<ThemedHeadlessApp>()
            .UseSkia()
            .WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    }

    internal static async Task InSessionAsync(Action test)
    {
        var session = HeadlessUnitTestSession.StartNew(typeof(ThemedHeadlessApp));
        try
        {
            await session.Dispatch(() =>
            {
                test();
                return Task.CompletedTask;
            }, CancellationToken.None);
        }
        finally
        {
            // See BitmapLifetimeTests.InSessionAsync: dispose from a thread-pool thread.
            await Task.Run(session.Dispose);
        }
    }

    /// <summary>Shows <paramref name="view"/> in a copy of the main window's preview area and lays it out.</summary>
    private static (Window Window, Control Host) ShowInPreviewHost(Control view, double zoom)
    {
        var host = new PreviewZoomHost { Zoom = zoom, Child = new ContentControl() };
        var rows = new Grid { RowDefinitions = new RowDefinitions("*,Auto,Auto") };
        rows.Children.Add(host);
        rows.Children.Add(new Border { Height = 30, [Grid.RowProperty] = 1 });

        var columns = new Grid { ColumnDefinitions = new ColumnDefinitions("3*,Auto,2*") };
        columns.Children.Add(new Border { [Grid.ColumnProperty] = 0 });
        columns.Children.Add(new Border { Width = 4, [Grid.ColumnProperty] = 1 });
        columns.Children.Add(new Border { Padding = new Thickness(16), Child = rows, [Grid.ColumnProperty] = 2 });

        var window = new Window { Width = WindowWidth, Height = WindowHeight, Content = columns };
        window.Show();
        window.UpdateLayout();
        // The main window swaps the editor in after the panel has been laid out.
        ((ContentControl)host.Child!).Content = view;
        window.UpdateLayout();
        return (window, host);
    }

    private static string OneLongLine()
    {
        var sb = new StringBuilder("<I c=\"Test\" i=\"snippet\" n=\"x\" s=\"1\">");
        while (sb.Length < 80_000) sb.Append("<T n=\"value\">12345</T>");
        return sb.Append("</I>").ToString();
    }

    private static string ManyLines() => string.Join('\n', Enumerable.Range(0, 400).Select(i => $"<T n=\"v{i}\">{i}</T>"));

    private static TextEditorView TextView(string text, bool prettyPrint = false)
    {
        var vm = new TextEditorViewModel();
        vm.LoadResource(new TextResource(new ResourceKey(0x28B64675, 0, 1), Encoding.UTF8.GetBytes(text)), prettyPrint);
        return new TextEditorView { DataContext = vm };
    }

    internal static Control CreateView(string kind)
    {
        switch (kind)
        {
            case "text-one-long-line": return TextView(OneLongLine());
            case "text-many-lines": return TextView(ManyLines());
            case "text-short": return TextView("<a/>");
            case "text-pretty":
            {
                var view = TextView(OneLongLine(), prettyPrint: true);
                ((TextEditorViewModel)view.DataContext!).IsPrettyPrinted.Should().BeTrue();
                return view;
            }
            case "hex":
            {
                var vm = new HexViewerViewModel();
                vm.LoadData(Enumerable.Range(0, 4096).Select(i => (byte)i).ToArray());
                return new HexViewerView { DataContext = vm };
            }
            case "image":
            {
                using var bitmap = new SKBitmap(64, 64);
                bitmap.Erase(SKColors.Red);
                using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
                var vm = new ImageViewerViewModel();
                vm.LoadResource(new ImageResource(new ResourceKey(0x2F7D0004, 0, 1), png.ToArray()));
                return new ImageViewerView { DataContext = vm };
            }
            case "stbl":
            {
                var stbl = new StblResource(new ResourceKey(0x220557DA, 0, 1), ReadOnlyMemory<byte>.Empty);
                stbl.Add(1, "Hello");
                var vm = new StblEditorViewModel();
                vm.LoadResource(stbl);
                return new StblEditorView { DataContext = vm };
            }
            case "namemap":
            {
                var map = new NameMapResource(new ResourceKey(0x0166038C, 0, 1), ReadOnlyMemory<byte>.Empty);
                map.Add(0x42, "name");
                var vm = new NameMapEditorViewModel();
                vm.LoadResource(map);
                return new NameMapEditorView { DataContext = vm };
            }
            case "value":
            {
                var vm = new ValueViewerViewModel();
                vm.LoadFallbackText("one short line"u8);
                return new ValueViewerView { DataContext = vm };
            }
            default: throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
        }
    }

    public static TheoryData<string, double> HostCases => new()
    {
        { "text-one-long-line", 1.0 },
        { "text-one-long-line", 1.5 },
        { "text-one-long-line", 0.75 },
        { "text-many-lines", 1.0 },
        { "text-many-lines", 2.0 },
        { "text-short", 1.0 },
        { "text-short", 1.25 },
        { "text-pretty", 1.0 },
        { "text-pretty", 1.5 },
        { "hex", 1.0 },
        { "hex", 1.5 },
        { "image", 1.0 },
        { "stbl", 1.0 },
        { "namemap", 1.0 },
        { "value", 1.0 },
        { "value", 1.5 },
    };

    [Theory]
    [MemberData(nameof(HostCases))]
    public Task Editor_FillsThePreviewRow(string kind, double zoom) => InSessionAsync(() =>
    {
        var view = CreateView(kind);
        var (window, host) = ShowInPreviewHost(view, zoom);
        try
        {
            // The view fills the host (the host's size divided by the zoom, in the view's own coordinates).
            var context = $"host {host.Bounds}, view {view.Bounds} (desired {view.DesiredSize})";
            view.Bounds.Width.Should().BeApproximately(host.Bounds.Width / zoom, 1, context);
            view.Bounds.Height.Should().BeApproximately(host.Bounds.Height / zoom, 1, context);
            view.TranslatePoint(default, host)!.Value.Y.Should().BeApproximately(0, 0.5,
                "the view is not centred in the host: " + context);
            // ... and is drawn at the zoom.
            view.TranslatePoint(new Point(100, 100), host)!.Value.Should().Be(new Point(100 * zoom, 100 * zoom));

            if (view is TextEditorView)
            {
                // ... and the edit box fills the view below its header.
                var editor = view.GetVisualDescendants().OfType<TextBox>().Single();
                var header = editor.GetVisualParent()!.GetVisualChildren().OfType<Control>().First(c => c != editor);
                editor.Bounds.Height.Should().BeApproximately(view.Bounds.Height - header.Bounds.Height, 1,
                    "the edit box fills the space below the header");
            }
        }
        finally
        {
            window.Close();
            (view.DataContext as IDisposable)?.Dispose();
        }
    });

    [Fact]
    public Task ZoomHost_ClearsItsScale_FromAReplacedChild() => InSessionAsync(() =>
    {
        var first = new Border();
        var host = new PreviewZoomHost { Zoom = 2, Child = first };
        first.RenderTransform.Should().NotBeNull();

        var second = new Border();
        host.Child = second;

        first.RenderTransform.Should().BeNull();
        second.RenderTransform.Should().NotBeNull();
    });

    [Fact]
    public Task ZoomHost_HonoursPadding() => InSessionAsync(() =>
    {
        var child = new Border();
        var host = new PreviewZoomHost { Zoom = 2, Padding = new Thickness(10, 20, 30, 40), Child = child };
        var window = new Window { Width = 400, Height = 300, Content = host };
        window.Show();
        window.UpdateLayout();
        try
        {
            child.Bounds.Should().Be(new Rect(10, 20, (400 - 40) / 2.0, (300 - 60) / 2.0));
            child.TranslatePoint(new Point(10, 10), host)!.Value.Should().Be(new Point(30, 40));
        }
        finally
        {
            window.Close();
        }
    });

    // ---- Headers (issue #125, part 2) ----

    private const double HeaderTestWidth = 450;

    /// <summary>Views with a header row, loaded with data that makes the header as wide as it gets in practice.</summary>
    internal static Control CreateHeaderView(string kind)
    {
        switch (kind)
        {
            case "image-dds":
            {
                var vm = new ImageViewerViewModel();
                vm.LoadResource(new ImageResource(new ResourceKey(ImageResourceFactory.DstType, 0, 3), ViewerRoutingTests.CreateDds()));
                return new ImageViewerView { DataContext = vm };
            }
            case "deformer": return new DeformerMapViewerView { DataContext = new DeformerMapViewerViewModel() };
            case "rcol": return new RcolViewerView { DataContext = new RcolViewerViewModel() };
            case "simdata": return new SimDataViewerView { DataContext = new SimDataViewerViewModel() };
            case "catalog":
                // The longest header CatalogViewerViewModel.LoadResource(ObjectCatalogResource) produces.
                return new CatalogViewerView
                {
                    DataContext = new CatalogViewerViewModel
                    {
                        ResourceTypeName = "Object Catalog (ObjectCatalogResource)",
                        VersionDisplay = "0x00000019",
                        PriceDisplay = "$1,000,000",
                    },
                };
            case "propertygrid":
            {
                var vm = new PropertyGridViewModel();
                vm.LoadResource(new TextResource(new ResourceKey(0x28B64675, 0, 1), "<a/>"u8.ToArray()));
                return new PropertyGridEditorView { DataContext = vm };
            }
            case "value-wrapper":
            {
                var vm = new ValueViewerViewModel();
                vm.LoadWrapper(new TextResource(new ResourceKey(0x28B64675, 0, 1), "<a/>"u8.ToArray()));
                return new ValueViewerView { DataContext = vm };
            }
            default: return CreateView(kind);
        }
    }

    public static TheoryData<string> HeaderCases => new()
    {
        "text-one-long-line", "text-pretty", "image-dds", "image", "hex", "stbl", "namemap", "value", "value-wrapper",
        "deformer", "rcol", "simdata", "catalog", "propertygrid",
    };

    /// <summary>The controls the header XAML declares (not their template parts), that are on screen.</summary>
    private static List<Control> HeaderItems(Border header) =>
        [.. header.GetLogicalDescendants().OfType<Control>()
            .Where(c => c is TextBlock or CheckBox or RadioButton or Button or TextBox or Separator)
            .Where(c => c.IsEffectivelyVisible && c.Bounds.Width > 0 && c.Bounds.Height > 0)
            // A button's or check box's caption is its own part, not a separate item.
            .Where(c => !c.GetLogicalAncestors().TakeWhile(a => a != header).Any(a => a is ContentControl or TextBox))];

    [Theory]
    [MemberData(nameof(HeaderCases))]
    public Task EditorHeader_ItemsDoNotOverlap_At450Pixels(string kind) => InSessionAsync(() =>
    {
        var view = CreateHeaderView(kind);
        var window = new Window { Width = HeaderTestWidth, Height = 500, Content = view };
        window.Show();
        window.UpdateLayout();
        try
        {
            var header = view.GetVisualDescendants().OfType<Border>().First(b => DockPanel.GetDock(b) == Dock.Top);
            var items = HeaderItems(header);
            items.Should().NotBeEmpty();
            var rects = items.Select(c => (Control: c, Rect: new Rect(c.TranslatePoint(default, header)!.Value, c.Bounds.Size))).ToList();

            foreach (var (control, rect) in rects)
            {
                rect.Right.Should().BeLessThanOrEqualTo(header.Bounds.Width + 0.5,
                    $"{Describe(control)} at {rect} must not run past the header ({header.Bounds.Width} wide)");
            }
            for (var i = 0; i < rects.Count; i++)
            {
                for (var j = i + 1; j < rects.Count; j++)
                {
                    rects[i].Rect.Intersects(rects[j].Rect).Should().BeFalse(
                        $"{Describe(rects[i].Control)} at {rects[i].Rect} overlaps {Describe(rects[j].Control)} at {rects[j].Rect}");
                }
            }
        }
        finally
        {
            window.Close();
            (view.DataContext as IDisposable)?.Dispose();
        }
    });

    public static TheoryData<string> WideHeaderCases => new() { "text-pretty", "text-short", "image-dds", "deformer" };

    /// <summary>
    /// At a wide preview the controls stay right-aligned on the information row, as the <c>*,Auto</c> header grids
    /// had them before the headers learned to wrap.
    /// </summary>
    [Theory]
    [MemberData(nameof(WideHeaderCases))]
    public Task EditorHeader_ControlsAreRightAligned_At900Pixels(string kind) => InSessionAsync(() =>
    {
        var view = CreateHeaderView(kind);
        var window = new Window { Width = 900, Height = 500, Content = view };
        window.Show();
        window.UpdateLayout();
        try
        {
            var header = view.GetVisualDescendants().OfType<Border>().First(b => DockPanel.GetDock(b) == Dock.Top);
            var items = HeaderItems(header);
            Rect BoundsOf(Control c) => new(c.TranslatePoint(default, header)!.Value, c.Bounds.Size);
            var title = BoundsOf(items.OfType<TextBlock>().First());
            var controls = items.Where(c => c is CheckBox or RadioButton or Button).Select(BoundsOf).ToList();
            controls.Should().NotBeEmpty();

            var right = controls.Max(r => r.Right);
            right.Should().BeApproximately(header.Bounds.Width - header.Padding.Right, 1,
                "the controls end at the header's right edge");
            foreach (var r in controls)
            {
                (r.Top < title.Bottom && title.Top < r.Bottom).Should().BeTrue($"control at {r} is on the title's row ({title})");
            }
        }
        finally
        {
            window.Close();
            (view.DataContext as IDisposable)?.Dispose();
        }
    });

    /// <summary>
    /// The preview column is measured at a fractional width and arranged at the rounded width (and the zoom host
    /// divides both by the zoom), so a header can be arranged a fraction of a pixel narrower than it was measured.
    /// The information row must not wrap an item below the one-row height the header reported.
    /// </summary>
    [Fact]
    public Task HeaderBar_ArrangedSlightlyNarrowerThanMeasured_KeepsTheInformationOnOneRow() => InSessionAsync(() =>
    {
        Border Item(double width) => new() { Width = width, Height = 20, UseLayoutRounding = false };
        var first = Item(100.15);
        var second = Item(100.15);
        var leading = new WrapPanel { UseLayoutRounding = false, Children = { first, second } };
        var trailing = Item(50);
        var bar = new HeaderBar { Spacing = 16, UseLayoutRounding = false, Children = { leading, trailing } };

        // Natural width 200.3 + 16 + 50 = 266.3: fits the measured 266.4, not the arranged 266.
        bar.Measure(new Size(266.4, 100));
        bar.DesiredSize.Height.Should().Be(20, "both regions fit on one row");
        bar.Arrange(new Rect(0, 0, 266, bar.DesiredSize.Height));

        second.Bounds.Y.Should().Be(first.Bounds.Y, "the second item stays on the first item's row");
        trailing.Bounds.Right.Should().BeApproximately(266, 0.01, "the controls stay right-aligned");
    });

    /// <summary>
    /// The malformed-edit warning takes a row of its own under the header only while there is one, and the toggle's
    /// tooltip (the reason a text is shown as stored) also opens while the toggle is disabled.
    /// </summary>
    [Fact]
    public Task TextEditor_ShowsTheMalformedWarningUnderTheHeader_OnlyWhileThereIsOne() => InSessionAsync(() =>
    {
        var view = TextView("<I><T>1</T><U>2</U></I>", prettyPrint: true);
        var vm = (TextEditorViewModel)view.DataContext!;
        var window = new Window { Width = HeaderTestWidth, Height = 500, Content = view };
        window.Show();
        window.UpdateLayout();
        try
        {
            var header = view.GetVisualDescendants().OfType<Border>().First(b => DockPanel.GetDock(b) == Dock.Top);
            var warning = view.FindControl<TextBlock>("MalformedWarningText")!;
            var editor = view.GetVisualDescendants().OfType<TextBox>().Single();
            var toggle = header.GetLogicalDescendants().OfType<CheckBox>().First();
            warning.IsEffectivelyVisible.Should().BeFalse();
            var editorTop = editor.TranslatePoint(default, view)!.Value.Y;
            ToolTip.GetShowOnDisabled(toggle).Should().BeTrue();
            ToolTip.GetTip(toggle).Should().Be(vm.PrettyPrintToolTip);

            vm.Text = vm.Text.Replace("</U>", "</X>", StringComparison.Ordinal);
            window.UpdateLayout();

            warning.IsEffectivelyVisible.Should().BeTrue();
            warning.Text.Should().Be(vm.MalformedWarning);
            var warningRect = new Rect(warning.TranslatePoint(default, view)!.Value, warning.Bounds.Size);
            warningRect.Top.Should().BeGreaterThanOrEqualTo(header.Bounds.Bottom, "the warning is below the header");
            warningRect.Right.Should().BeLessThanOrEqualTo(view.Bounds.Width, "the warning wraps inside the panel");
            editor.TranslatePoint(default, view)!.Value.Y.Should().BeGreaterThanOrEqualTo(warningRect.Bottom,
                "the editor starts below the warning");
            ToolTip.GetTip(toggle).Should().Be(vm.PrettyPrintToolTip);

            vm.RevertChangesCommand.Execute(null);
            window.UpdateLayout();

            warning.IsEffectivelyVisible.Should().BeFalse();
            editor.TranslatePoint(default, view)!.Value.Y.Should().Be(editorTop);
        }
        finally
        {
            window.Close();
            vm.Dispose();
        }
    });

    private static string Describe(Control c) => c switch
    {
        TextBlock t => $"TextBlock '{t.Text}'",
        ContentControl cc => $"{c.GetType().Name} '{cc.Content}'",
        _ => c.GetType().Name,
    };
}
