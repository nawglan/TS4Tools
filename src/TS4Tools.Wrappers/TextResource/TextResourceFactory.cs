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
/// <para>0x053A3E7B, 0x27C01D95, 0x669499DC, 0x73CB32C2 and 0x9AFE47F5 are absent from legacy (no wrapper, not in
/// TextResources.txt, not in Extensions.txt; tag UNKN). Every resource of these types in the full game install
/// (scan of 2026-11-28) is XML text (UTF-8, optional BOM) or empty: 0x053A3E7B 4375 resources (4353 text, 22 empty),
/// 0x27C01D95 1904 (1896 text, 8 empty), 0x669499DC 210 (all text), 0x73CB32C2 60 (all text), 0x9AFE47F5 6 (4 text,
/// 2 empty; some start with an XML comment). None was non-text, so they are claimed here instead of editing the
/// legacy-verbatim embedded TextResources.txt.</para>
/// </remarks>
[ResourceHandler(JazzTuningType, Priority = 1)]
[ResourceHandler(UiLegalTextType)]
[ResourceHandler(Utf8XmlType)]
[ResourceHandler(LocomotionBuilderXmlType)]
[ResourceHandler(WalkstyleXmlType)]
[ResourceHandler(CreditsXmlType)]
[ResourceHandler(EffectXmlType)]
[ResourceHandler(LocomotionConfigXmlType)]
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

    /// <summary>XML with a &lt;LocomotionBuilder&gt; root (all 4353 non-empty game resources; no legacy wrapper).</summary>
    public const uint LocomotionBuilderXmlType = 0x053A3E7B;

    /// <summary>XML with a &lt;Walkstyle&gt; root (all 1896 non-empty game resources; no legacy wrapper).</summary>
    public const uint WalkstyleXmlType = 0x27C01D95;

    /// <summary>XML with a &lt;credits&gt; root (UI.package, all 210 game resources; no legacy wrapper).</summary>
    public const uint CreditsXmlType = 0x669499DC;

    /// <summary>XML with an &lt;effect&gt;/&lt;effects&gt; root (all 60 game resources; no legacy wrapper).</summary>
    public const uint EffectXmlType = 0x73CB32C2;

    /// <summary>XML with a &lt;LocomotionConfig&gt; root, possibly comment-led (all 4 non-empty game resources; no legacy wrapper).</summary>
    public const uint LocomotionConfigXmlType = 0x9AFE47F5;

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
