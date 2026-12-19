// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResource.cs lines 129-154
// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt (embedded verbatim)
// Source: TS4ToolsTextResources.txt (no legacy equivalent): game tuning types from the Types enum of sims4/resources.py
// in the game's Data/Simulation/Gameplay/core.zip that the legacy list lacks

using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Factory for creating TextResource instances.
/// </summary>
/// <remarks>
/// Like legacy TextResourceHandler, the handled types are read once from embedded lists (first token of each line):
/// the legacy TextResources.txt and the TS4Tools additions in TS4ToolsTextResources.txt. 0x02D5DF13 ("JAZZ tuning")
/// is in the legacy list; legacy has no other WrapperDealer handler for it, so it carries an explicit
/// higher-priority claim to make sure Text wins over any other discovered claim (e.g. a chunk-level RCOL
/// registration).
/// <para>0x0333406C (UI.package EULA/legal text, "&lt;xml&gt;" wrapper) and 0xA576C2E7 (UTF-8 XML, optionally with BOM) are
/// tagged _XML in legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt but are not in the legacy
/// TextResources.txt, so they are claimed here instead of editing the verbatim embedded list.</para>
/// <para>0x053A3E7B, 0x27C01D95, 0x669499DC, 0x73CB32C2 and 0x9AFE47F5 are absent from legacy (no wrapper, not in
/// TextResources.txt, not in Extensions.txt). Every resource of these types in the full game install is XML text
/// (UTF-8, optional BOM; some 0x9AFE47F5 start with an XML comment) or empty, none non-text, so they are claimed
/// here instead of editing the legacy-verbatim embedded TextResources.txt. Their tag _XML and extension .xml come
/// from TS4ToolsExtensions.txt (TS4Tools.Core), for the same reason. Resource counts:
/// docs/unsupported-resources.md.</para>
/// <para>0x6BF15BBE holds JSON text, not XML. It is absent from legacy (no wrapper, not in TextResources.txt, not in
/// Extensions.txt), from the Types enum of the game and from the game install: it occurs in mods only. Each of
/// the 36 resources of the maintainer's mod set is UTF-8 without a BOM, with CRLF or LF line ends, and holds one
/// object with a "Records" list and a "Version" (GitHub issue 185). The record names match the batch fixes of Sims
/// 4 Studio, so that tool probably writes the resource as a record of the fixes that it applied to the package.
/// That is an inference from the content. Issue 185 offered two choices: leave the type with no wrapper, as a
/// format that only a tool writes (the rule of issue 149), or claim it as text. The maintainer chose the claim:
/// the data is plain text that a wrapper of this project already reads and writes with no change, so the claim
/// needs no new format code. The claim gives the application the text in place of raw bytes, and
/// TextResource returns the stored bytes until a caller sets the text, so a save writes the same bytes. Its tag
/// JSON and extension .json come from TS4ToolsExtensions.txt. The type is not a tuning type: it has no place in
/// the tuning lists, and <see cref="ResourceNameReader"/> reads no name from it.</para>
/// <para>The legacy TextResources.txt stopped growing years ago, but the game added instance tuning types with each
/// pack. The game defines them in the Types enum of sims4/resources.py (Data/Simulation/Gameplay/core.zip). The tuning
/// types that neither the legacy list nor an attribute here claims are read from a second embedded list,
/// TS4ToolsTextResources.txt, in the same line format. <see cref="SupportedTypes"/> and <see cref="ResourceTypes"/>
/// are the union of both lists.
/// The game keeps its own tuning in combined tuning (0x62E94D38), so these types occur as separate XML resources only
/// in mods. Enum types that are deliberately not claimed are on the exception list of GameTuningTypeTests, which
/// compares the claims with a checked-in copy of the enum.</para>
/// <para>Legacy quirk, kept as it is: the legacy list has 0x074DFB83 "relbit" and 0x11E72A63 "notebook_entry". These
/// are hash32 of "relbit" and "notebook_entry", the ID the game derives for a tuning type that has no explicit
/// resource_type. The current enum gives these two types explicit IDs, 0x0904DF10 and 0x9902FA76, which the
/// TS4Tools list claims; the legacy claims stay.</para>
/// </remarks>
[ResourceHandler(JazzTuningType, Priority = 1)]
[ResourceHandler(UiLegalTextType)]
[ResourceHandler(Utf8XmlType)]
[ResourceHandler(LocomotionBuilderXmlType)]
[ResourceHandler(WalkstyleXmlType)]
[ResourceHandler(CreditsXmlType)]
[ResourceHandler(EffectXmlType)]
[ResourceHandler(LocomotionConfigXmlType)]
[ResourceHandler(BatchFixRecordsJsonType)]
public sealed class TextResourceFactory : IResourceFactory, IResourceTypeProvider
{
    /// <summary>Manifest name of the embedded legacy type list (TextResources.txt, a verbatim copy of legacy).</summary>
    public const string TypeListResourceName = "TS4Tools.Wrappers.TextResource.TextResources.txt";

    /// <summary>Manifest name of the embedded list of game tuning types that the legacy list lacks.</summary>
    internal const string GameTuningTypeListResourceName = "TS4Tools.Wrappers.TextResource.TS4ToolsTextResources.txt";

    /// <summary>"JAZZ tuning" resource type from TextResources.txt.</summary>
    public const uint JazzTuningType = 0x02D5DF13;

    /// <summary>UI.package EULA/legal text (_XML in legacy Extensions.txt, not in TextResources.txt).</summary>
    public const uint UiLegalTextType = 0x0333406C;

    /// <summary>UTF-8 XML, optionally with a BOM (_XML in legacy Extensions.txt, not in TextResources.txt).</summary>
    public const uint Utf8XmlType = 0xA576C2E7;

    /// <summary>XML with a &lt;LocomotionBuilder&gt; root (every non-empty game resource; no legacy wrapper).</summary>
    public const uint LocomotionBuilderXmlType = 0x053A3E7B;

    /// <summary>XML with a &lt;Walkstyle&gt; root (every non-empty game resource; no legacy wrapper).</summary>
    public const uint WalkstyleXmlType = 0x27C01D95;

    /// <summary>XML with a &lt;credits&gt; root (UI.package, every game resource; no legacy wrapper).</summary>
    public const uint CreditsXmlType = 0x669499DC;

    /// <summary>XML with an &lt;effect&gt;/&lt;effects&gt; root (every game resource; no legacy wrapper).</summary>
    public const uint EffectXmlType = 0x73CB32C2;

    /// <summary>XML with a &lt;LocomotionConfig&gt; root, possibly comment-led (every non-empty game resource; no legacy wrapper).</summary>
    public const uint LocomotionConfigXmlType = 0x9AFE47F5;

    /// <summary>
    /// JSON text with the batch-fix records of a package (mods only; no legacy wrapper, not a game type). See the
    /// remarks of the class.
    /// </summary>
    public const uint BatchFixRecordsJsonType = 0x6BF15BBE;

    private static readonly Lazy<IReadOnlyList<uint>> Types =
        new(() => ResourceTypeList.LoadEmbedded(typeof(TextResourceFactory).Assembly, TypeListResourceName));

    private static readonly Lazy<IReadOnlyList<uint>> TuningTypes =
        new(() => ResourceTypeList.LoadEmbedded(typeof(TextResourceFactory).Assembly, GameTuningTypeListResourceName));

    private static readonly Lazy<IReadOnlyList<uint>> AllListedTypes =
        new(() => Types.Value.Union(TuningTypes.Value).ToList().AsReadOnly());

    /// <summary>
    /// Gets the resource types that the factory claims through its two embedded lists: the legacy TextResources.txt
    /// and the TS4Tools additions. Equal to <see cref="ResourceTypes"/>.
    /// </summary>
    public static IReadOnlyList<uint> SupportedTypes => AllListedTypes.Value;

    /// <summary>Gets the resource types listed in the legacy TextResources.txt (not the TS4Tools additions).</summary>
    internal static IReadOnlyList<uint> LegacyTypes => Types.Value;

    /// <summary>
    /// Gets the game tuning types that the legacy TextResources.txt lacks (TS4ToolsTextResources.txt).
    /// </summary>
    internal static IReadOnlyList<uint> GameTuningTypes => TuningTypes.Value;

    /// <inheritdoc/>
    /// <remarks>The union of the legacy list and the TS4Tools additions.</remarks>
    public IReadOnlyCollection<uint> ResourceTypes => AllListedTypes.Value;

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
