// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResource.cs lines 129-154
// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt (embedded verbatim)

using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Factory for creating TextResource instances.
/// </summary>
/// <remarks>
/// Like legacy TextResourceHandler, the handled types are read once from the embedded TextResources.txt
/// (first token of each line). 0x02D5DF13 ("JAZZ tuning") is listed there; legacy has no other WrapperDealer
/// handler for it, so it carries an explicit higher-priority claim to make sure Text wins over any other
/// discovered claim (e.g. a chunk-level RCOL registration).
/// <para>0x0333406C (UI.package EULA/legal text, "&lt;xml&gt;" wrapper) and 0xA576C2E7 (UTF-8 XML, optionally with BOM) are
/// tagged _XML in legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt but are not in the legacy
/// TextResources.txt, so they are claimed here instead of editing the verbatim embedded list.</para>
/// </remarks>
[ResourceHandler(JazzTuningType, Priority = 1)]
[ResourceHandler(UiLegalTextType)]
[ResourceHandler(Utf8XmlType)]
public sealed class TextResourceFactory : IResourceFactory, IResourceTypeProvider
{
    /// <summary>Manifest name of the embedded type list.</summary>
    public const string TypeListResourceName = "TS4Tools.Wrappers.TextResource.TextResources.txt";

    /// <summary>"JAZZ tuning" resource type from TextResources.txt.</summary>
    public const uint JazzTuningType = 0x02D5DF13;

    /// <summary>UI.package EULA/legal text (_XML in legacy Extensions.txt, not in TextResources.txt).</summary>
    public const uint UiLegalTextType = 0x0333406C;

    /// <summary>UTF-8 XML, optionally with a BOM (_XML in legacy Extensions.txt, not in TextResources.txt).</summary>
    public const uint Utf8XmlType = 0xA576C2E7;

    private static readonly Lazy<IReadOnlyList<uint>> Types =
        new(() => ResourceTypeList.LoadEmbedded(typeof(TextResourceFactory).Assembly, TypeListResourceName));

    /// <summary>Gets the resource types listed in TextResources.txt.</summary>
    public static IReadOnlyList<uint> SupportedTypes => Types.Value;

    /// <inheritdoc/>
    public IReadOnlyCollection<uint> ResourceTypes => Types.Value;

    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        return new TextResource(key, data);
    }

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key)
    {
        return new TextResource(key, ReadOnlyMemory<byte>.Empty);
    }
}
