// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 2644-2670 (SelectedResourceChanged: WrapperDealer.GetResource
//         with AlwaysDefault = HexOnly; a wrapper exception is shown instead of the resource)
// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 2947-2983 (GetPreviewControl: Value text, built-in value
//         control, fallback hex, fallback text)
// Source: legacy_references/Sims4Tools/s4pe/BuiltInValueControl.cs lines 90-472 (DDS/RLE controls gated by EnableDDSPreview,
//         image, thumbnail, deformer map and text controls)

using TS4Tools.Resources;
using TS4Tools.UI.ViewModels.Editors;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.CasPartResource;
using TS4Tools.Wrappers.CatalogResource;

namespace TS4Tools.UI.Services;

/// <summary>Which kind of view was chosen for a resource.</summary>
public enum ResourceViewKind
{
    Hex,
    StringTable,
    NameMap,
    Text,
    Image,
    SimData,
    Rcol,
    Catalog,
    DeformerMap,
    Value,
    FallbackText,
    Error,
}

/// <summary>Display options read from the settings.</summary>
/// <param name="ForceHex">Hex only / force hex view: wrap with the default wrapper and show hex.</param>
/// <param name="EnableDdsPreview">Legacy EnableDDSPreview: DDS/DST/RLE (and LRLE) textures get the image viewer.</param>
/// <param name="EnableFallbackTextPreview">Legacy EnableFallbackTextPreview: unknown types shown as text.</param>
/// <param name="EnableFallbackHexPreview">Legacy EnableFallbackHexPreview: unknown types shown as hex (checked first).</param>
/// <param name="PrettyPrintXml">TS4Tools PrettyPrintXml: the text editor opens single-line XML pretty-printed.</param>
public sealed record ResourceViewerOptions(
    bool ForceHex,
    bool EnableDdsPreview,
    bool EnableFallbackTextPreview,
    bool EnableFallbackHexPreview,
    bool PrettyPrintXml)
{
    /// <summary>Builds options from settings.</summary>
    public static ResourceViewerOptions From(AppSettings settings, bool forceHex)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new(forceHex, settings.EnableDDSPreview, settings.EnableFallbackTextPreview, settings.EnableFallbackHexPreview,
            settings.PrettyPrintXml);
    }
}

/// <summary>The editor/viewer chosen for a resource and the wrapper it edits (for the property grid and commit).</summary>
public sealed record ResourceViewerSelection(object EditorViewModel, IResource? Wrapper, ResourceViewKind Kind);

/// <summary>
/// Resolves a resource's wrapper through the registry and picks the editor or viewer for the wrapper's type.
/// </summary>
/// <remarks>
/// <para>Legacy picks a built-in value control by resource type and falls back to the wrapper's Value text. Here the
/// choice follows the wrapper type the registry produced, so a disabled wrapper (or one replaced by a plugin) changes
/// the view, as in legacy where the default wrapper only offers hex.</para>
/// <para>Routing: STBL, NameMap, Text, SimData, RCOL (incl. GEOM), DeformerMap and every catalog family use their
/// dedicated editors; images (PNG/JPEG, DDS/DST when DDS preview is on), RLE/RLES and LRLE (DDS preview on) and
/// JFIF thumbnails use the image viewer (an LRLE whose mip 0 does not decode gets its Value text); combined tuning
/// shows its properties (a short summary for the text form) with its XML below them (decoded for the DATA form); any other wrapper shows its Value text; the default wrapper falls back to a DDS preview for DDS data (legacy DDSControl also lists 0x8FFB80F6), then fallback hex, then fallback text when the
/// data looks textual, and otherwise hex (legacy shows nothing, TS4Tools always offers hex).</para>
/// </remarks>
public static class ResourceViewerFactory
{
    /// <summary>Legacy DDSControl's second resource type (DDS image), not wrapped by any built-in wrapper.</summary>
    public const uint LegacyDdsType = 0x8FFB80F6;

    /// <summary>
    /// Wraps <paramref name="data"/> with <paramref name="registry"/> and chooses its view.
    /// </summary>
    public static ResourceViewerSelection Create(
        ResourceKey key,
        ReadOnlyMemory<byte> data,
        IResourceHandlerRegistry registry,
        ResourceViewerOptions options)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(options);

        IResource wrapper;
        try
        {
            wrapper = registry.CreateResource(key, data, alwaysDefault: options.ForceHex);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Source: MainForm.cs lines 2651-2659 (resException) and 2816-2818 (GetExceptionControl)
            return Error(key, ex, null);
        }

        if (options.ForceHex)
            return new ResourceViewerSelection(Hex(data), wrapper, ResourceViewKind.Hex);

        return CreateForWrapper(key, data, wrapper, options);
    }

    /// <summary>
    /// Chooses the view for an already created wrapper.
    /// </summary>
    public static ResourceViewerSelection CreateForWrapper(
        ResourceKey key,
        ReadOnlyMemory<byte> data,
        IResource wrapper,
        ResourceViewerOptions options)
    {
        ArgumentNullException.ThrowIfNull(wrapper);
        ArgumentNullException.ThrowIfNull(options);

        try
        {
            switch (wrapper)
            {
                case StblResource stbl:
                {
                    var vm = new StblEditorViewModel();
                    vm.LoadResource(stbl);
                    return new(vm, wrapper, ResourceViewKind.StringTable);
                }
                case NameMapResource nameMap:
                {
                    var vm = new NameMapEditorViewModel();
                    vm.LoadResource(nameMap);
                    return new(vm, wrapper, ResourceViewKind.NameMap);
                }
                case TextResource text:
                {
                    // Bytes that are not text (the binary form of a state machine, type 0x02D5DF13, which the delta
                    // builds and the later packs of the game use): show them as hex, like the image case does for
                    // bytes that it does not recognise, with a sentence that says why. Source: MainForm.cs lines
                    // 2956-2975 (no usable control -> hex). Planned difference from legacy (issue #264): legacy shows
                    // the Value text of the wrapper in TextControl (MainForm.cs lines 2950-2953), which is read-only
                    // (BuiltInValueControl.cs lines 474-534), so it can show the lossy text of such bytes with no
                    // risk. The text editor of this application can edit, and the wrapper refuses each edit of such
                    // bytes (TextResource.CanSetText), so the editor would show text that cannot be committed.
                    if (!text.CanSetText)
                    {
                        var hex = Hex(data);
                        hex.Note = NotTextNote;
                        return new(hex, wrapper, ResourceViewKind.Hex);
                    }

                    var vm = new TextEditorViewModel();
                    vm.LoadResource(text, options.PrettyPrintXml);
                    return new(vm, wrapper, ResourceViewKind.Text);
                }
                case SimDataResource simData:
                {
                    var vm = new SimDataViewerViewModel();
                    vm.LoadResource(simData);
                    return new(vm, wrapper, ResourceViewKind.SimData);
                }
                case ImageResource image:
                {
                    // Source: BuiltInValueControl.cs line 137 (DDSControl.IsAvailable = EnableDDSPreview);
                    // PNG/JPEG (ImageControl) is always available.
                    if (image.Format is ImageFormat.Dds or ImageFormat.Dst && !options.EnableDdsPreview)
                        return Fallback(key, data, wrapper, options);
                    // Bytes the image wrapper does not recognise (not PNG/DDS/DST): show them rather than a blank
                    // "Unknown image format" viewer. Source: MainForm.cs lines 2956-2975 (no usable control -> hex).
                    // An empty resource stays in the image viewer so an image can be imported into it.
                    if (image.Format is ImageFormat.Unknown && image.DataLength > 0)
                        return Fallback(key, data, wrapper, options);
                    var vm = new ImageViewerViewModel();
                    vm.LoadResource(image);
                    return new(vm, wrapper, ResourceViewKind.Image);
                }
                case RleResource rle:
                {
                    // Source: BuiltInValueControl.cs line 253 (RLEControl.IsAvailable = EnableDDSPreview)
                    if (!options.EnableDdsPreview)
                        return Fallback(key, data, wrapper, options);
                    var vm = new ImageViewerViewModel();
                    vm.LoadRleResource(rle);
                    return new(vm, wrapper, ResourceViewKind.Image);
                }
                case LrleResource lrle:
                {
                    // No legacy control (s4pi has no LRLE wrapper); gated like RLEControl, BuiltInValueControl.cs
                    // line 253. Mip 0 that cannot be decoded keeps the Value view LRLE had before it had a preview.
                    if (!options.EnableDdsPreview)
                        return Fallback(key, data, wrapper, options);
                    var vm = new ImageViewerViewModel();
                    vm.LoadLrleResource(lrle);
                    if (vm.DecodedPixels == null)
                    {
                        // Keep the reason (the view model's status) so the Value view says why there is no picture.
                        string reason = vm.StatusMessage;
                        vm.Dispose();
                        return ValueView(wrapper,
                            string.IsNullOrEmpty(reason) ? null : $"LRLE preview not available: {reason}");
                    }
                    return new(vm, wrapper, ResourceViewKind.Image);
                }
                case ThumbnailResource thumbnail:
                {
                    // Source: BuiltInValueControl.cs lines 428-472 (ThumbnailControl)
                    var vm = new ImageViewerViewModel();
                    vm.LoadThumbnailResource(thumbnail);
                    return new(vm, wrapper, ResourceViewKind.Image);
                }
                case BlueprintImageResource { IsEmpty: false } blueprintImage:
                {
                    // No legacy control: the de-obfuscated picture is JFIF+ALFA, shown like a thumbnail
                    // (BuiltInValueControl.cs lines 428-472). The wrapper stays the BPI one, so nothing is imported.
                    var vm = new ImageViewerViewModel();
                    vm.LoadThumbnailResource(new ThumbnailResource(key, blueprintImage.Picture));
                    return new(vm, wrapper, ResourceViewKind.Image);
                }
                case RcolResource rcol:
                {
                    var vm = new RcolViewerViewModel();
                    vm.LoadResource(rcol);
                    return new(vm, wrapper, ResourceViewKind.Rcol);
                }
                case DeformerMapResource dmap:
                {
                    // Source: BuiltInValueControl.cs lines 343-425 (DeformerMapControl)
                    var vm = new DeformerMapViewerViewModel();
                    vm.LoadResource(dmap);
                    return new(vm, wrapper, ResourceViewKind.DeformerMap);
                }
                case AbstractCatalogResource catalog:
                {
                    var vm = new CatalogViewerViewModel();
                    vm.LoadResource(catalog);
                    return new(vm, wrapper, ResourceViewKind.Catalog);
                }
                case SimpleCatalogResource simpleCatalog:
                {
                    var vm = new CatalogViewerViewModel();
                    vm.LoadResource(simpleCatalog);
                    return new(vm, wrapper, ResourceViewKind.Catalog);
                }
                case ObjectCatalogResource objectCatalog:
                {
                    var vm = new CatalogViewerViewModel();
                    vm.LoadResource(objectCatalog);
                    return new(vm, wrapper, ResourceViewKind.Catalog);
                }
                case CombinedTuningResource { IsEmpty: false } combined:
                    return CombinedTuningView(combined, options);
                case DefaultResource:
                    return Fallback(key, data, wrapper, options);
                default:
                    // Every other wrapper: its Value text (legacy HasStringValueContentField -> TextControl).
                    return ValueView(wrapper);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Source: MainForm.cs lines 2979-2982 (preview exception -> GetExceptionControl)
            return Error(key, ex, wrapper);
        }
    }

    /// <summary>
    /// The view for data no wrapper understands (or whose built-in control is switched off).
    /// </summary>
    /// <remarks>Source: MainForm.cs lines 2956-2975.</remarks>
    private static ResourceViewerSelection Fallback(ResourceKey key, ReadOnlyMemory<byte> data, IResource wrapper, ResourceViewerOptions options)
    {
        // Source: BuiltInValueControl.cs lines 92-95 (DDSControl handles 0x00B2D882 and 0x8FFB80F6)
        if (options.EnableDdsPreview && wrapper is DefaultResource
            && (key.ResourceType == LegacyDdsType || IsDds(data.Span)))
        {
            var image = new ImageResource(key, data);
            if (image.Format is ImageFormat.Dds or ImageFormat.Dst)
            {
                var vm = new ImageViewerViewModel();
                vm.LoadResource(image);
                return new(vm, image, ResourceViewKind.Image);
            }
        }

        if (options.EnableFallbackHexPreview)
            return new(Hex(data), wrapper, ResourceViewKind.Hex);

        if (options.EnableFallbackTextPreview && ValueViewerViewModel.LooksLikeText(data.Span))
        {
            var vm = new ValueViewerViewModel();
            vm.LoadFallbackText(data.Span);
            return new(vm, wrapper, ResourceViewKind.FallbackText);
        }

        return new(Hex(data), wrapper, ResourceViewKind.Hex);
    }

    private static ResourceViewerSelection ValueView(
        IResource wrapper, string? note = null, string? appendix = null, object? valueOf = null)
    {
        var vm = new ValueViewerViewModel();
        vm.LoadWrapper(wrapper, note, appendix, valueOf);
        return new(vm, wrapper, ResourceViewKind.Value);
    }

    /// <summary>
    /// Most characters of decoded combined tuning XML (the DATA form) shown below the Value text: the longest text
    /// <see cref="XmlLayout"/> formats. The largest game resource decodes to about 42 million characters, which a
    /// text box cannot show; a longer result is not decoded further and not shown. The text form needs no decoding,
    /// so its limit is the one of every Value text, <see cref="ValueBuilder.MaxLength"/>.
    /// </summary>
    internal const int MaxCombinedTuningPreviewChars = XmlLayout.MaxInputLength;

    /// <summary>
    /// Longest line of combined tuning XML that is shown. Decoded XML is one line until it is laid out, and a text
    /// box is slow with a very long line; the longest single-line XML in game and mod data, which the text editor
    /// shows, has about 260,000 characters (see <see cref="XmlLayout.MaxInputLength"/>).
    /// </summary>
    internal const int MaxCombinedTuningLineChars = 300_000;

    /// <summary>
    /// The read-only Value view model for <paramref name="wrapper"/>: what the Value view shows for a wrapper
    /// without a dedicated editor, and what the floating Value window shows for any wrapper. Both go through this
    /// method, so a wrapper with its own presentation (combined tuning) looks the same in both.
    /// </summary>
    /// <remarks>Source: MainForm.cs lines 2867-2890 (ValueClick) and 2947-2955 (GetPreviewControl: Value text).</remarks>
    public static ValueViewerViewModel CreateValueViewer(object wrapper, ResourceViewerOptions options)
    {
        ArgumentNullException.ThrowIfNull(wrapper);
        ArgumentNullException.ThrowIfNull(options);
        if (wrapper is CombinedTuningResource { IsEmpty: false } combined)
            return (ValueViewerViewModel)CombinedTuningView(combined, options).EditorViewModel;

        var vm = new ValueViewerViewModel();
        vm.LoadWrapper(wrapper);
        return vm;
    }

    private static ResourceViewerSelection CombinedTuningView(CombinedTuningResource combined, ResourceViewerOptions options) =>
        CombinedTuningView(combined, options.PrettyPrintXml,
            combined.IsXml ? ValueBuilder.MaxLength : MaxCombinedTuningPreviewChars, MaxCombinedTuningLineChars);

    /// <summary>
    /// The Value view of a combined tuning resource with its XML below the properties. For the binary DATA form the
    /// XML comes from a method (<see cref="CombinedTuningResource.WriteXml"/>), so the Value text, which lists
    /// properties, does not hold it. For the text form the Value text would hold the whole XML as one property
    /// value, so a short summary takes its place.
    /// </summary>
    /// <remarks>
    /// <para>No legacy equivalent: legacy s4pi has no wrapper for type 0x62E94D38.</para>
    /// <para>When <paramref name="layOut"/> is set (the PrettyPrintXml setting), the XML is shown in the form of
    /// <see cref="XmlLayout.TryPrettyPrint(string, out string)"/>, one element per line, as the text editor shows
    /// single-line tuning XML. XML longer than <paramref name="maxChars"/>, or with a line longer than
    /// <paramref name="maxLineChars"/> after that step, is not shown; a note gives the reason.</para>
    /// </remarks>
    internal static ResourceViewerSelection CombinedTuningView(
        CombinedTuningResource combined, bool layOut, int maxChars, int maxLineChars)
    {
        object valueOf = combined.IsXml ? new CombinedTuningTextSummary(combined.IsXml, combined.Length) : combined;

        string xml;
        try
        {
            xml = ReadCombinedTuningXml(combined, maxChars);
        }
        catch (PreviewLimitException)
        {
            return ValueView(combined, $"XML preview not shown: the XML is longer than {maxChars:N0} characters",
                valueOf: valueOf);
        }
        catch (ResourceFormatException ex)
        {
            return ValueView(combined, $"XML preview not available: {ErrorText.Of(ex)}", valueOf: valueOf);
        }

        // On a refusal TryPrettyPrint returns the text unchanged and says why.
        string shown = xml;
        string? notLaidOut = "the PrettyPrintXml setting is off";
        if (layOut)
            notLaidOut = XmlLayout.TryPrettyPrint(xml, out shown, out var problem) ? null : problem.Message;

        int longestLine = LongestLine(shown);
        if (longestLine > maxLineChars)
        {
            string why = notLaidOut is null ? string.Empty : $", and it is not laid out because {notLaidOut}";
            return ValueView(combined,
                $"XML preview not shown: it has a line of {longestLine:N0} characters{why}", valueOf: valueOf);
        }

        return ValueView(combined, appendix: shown, valueOf: valueOf);
    }

    /// <summary>The XML of both forms, or <see cref="PreviewLimitException"/> when it is longer than the limit.</summary>
    private static string ReadCombinedTuningXml(CombinedTuningResource combined, int maxChars)
    {
        if (combined.IsXml)
        {
            // UTF-8 uses at most 3 bytes per UTF-16 character, so more bytes than this (plus a 3-byte BOM, which
            // Text leaves out) cannot fit: do not decode.
            if (combined.Length > 3L * maxChars + 3)
                throw new PreviewLimitException();
            string text = combined.Text;
            return text.Length <= maxChars ? text : throw new PreviewLimitException();
        }

        using var writer = new LimitedStringWriter(maxChars);
        combined.WriteXml(writer);
        return writer.ToString();
    }

    private static int LongestLine(string text)
    {
        int longest = 0;
        var rest = text.AsSpan();
        while (true)
        {
            int end = rest.IndexOf('\n');
            if (end < 0)
                return Math.Max(longest, rest.Length);
            longest = Math.Max(longest, end);
            rest = rest[(end + 1)..];
        }
    }

    /// <summary>What the Value text shows for the text form, whose <c>Text</c> property is the XML below it.</summary>
    private sealed record CombinedTuningTextSummary(bool IsXml, int Length);

    /// <summary>Thrown to stop reading XML that is longer than the preview shows.</summary>
    private sealed class PreviewLimitException : Exception;

    /// <summary>A <see cref="StringWriter"/> that refuses text beyond a number of characters.</summary>
    private sealed class LimitedStringWriter(int limit) : StringWriter
    {
        public override void Write(char value)
        {
            Reserve(1);
            base.Write(value);
        }

        public override void Write(char[] buffer, int index, int count)
        {
            Reserve(count);
            base.Write(buffer, index, count);
        }

        public override void Write(ReadOnlySpan<char> buffer)
        {
            Reserve(buffer.Length);
            base.Write(buffer);
        }

        public override void Write(string? value)
        {
            if (value is null)
                return;
            Reserve(value.Length);
            base.Write(value);
        }

        private void Reserve(int characters)
        {
            if (GetStringBuilder().Length + (long)characters > limit)
                throw new PreviewLimitException();
        }
    }

    private static ResourceViewerSelection Error(ResourceKey key, Exception ex, IResource? wrapper)
    {
        var vm = new ValueViewerViewModel();
        vm.LoadError($"0x{key.ResourceType:X8}-0x{key.ResourceGroup:X8}-0x{key.Instance:X16}", ex);
        return new(vm, wrapper, ResourceViewKind.Error);
    }

    /// <summary>The note of the hex view of a resource of a text type whose data is not text.</summary>
    internal const string NotTextNote =
        "The data of this resource is not text, so the text editor is not used: an edit of the text would damage "
        + "the resource.";

    private static HexViewerViewModel Hex(ReadOnlyMemory<byte> data)
    {
        var vm = new HexViewerViewModel();
        vm.LoadData(data);
        return vm;
    }

    /// <summary>Whether data starts with the DDS magic.</summary>
    public static bool IsDds(ReadOnlySpan<byte> data) =>
        data.Length >= 128 && data[0] == (byte)'D' && data[1] == (byte)'D' && data[2] == (byte)'S' && data[3] == (byte)' ';
}
