namespace TS4Tools.Wrappers;

/// <summary>
/// Constants for RCOL resource types.
/// Source: RCOLResources.txt from legacy s4pi Wrappers/GenericRCOLResource/, plus game RCOL types with no
/// RCOLResources.txt row (tags from legacy s4pi Extras/Extensions/Extensions.txt, or from the TS4Tools lists of
/// TS4Tools.Core for 0x033B2B66 and 0x9D1AB874; layout verified on the game install).
/// </summary>
public static class RcolConstants
{
    /// <summary>
    /// GEOM - Body Geometry (note: standalone GEOM is not a GenericRCOL per legacy comments)
    /// </summary>
    public const uint Geom = 0x015A1849;

    /// <summary>
    /// MODL - Object Geometry
    /// </summary>
    public const uint Modl = 0x01661233;

    /// <summary>
    /// VBUF - Vertex Buffer
    /// </summary>
    public const uint Vbuf = 0x01D0E6FB;

    /// <summary>
    /// IBUF - Index Buffer
    /// </summary>
    public const uint Ibuf = 0x01D0E70F;

    /// <summary>
    /// VRTF - Vertex Format
    /// </summary>
    public const uint Vrtf = 0x01D0E723;

    /// <summary>
    /// MATD - Material Definition
    /// </summary>
    public const uint Matd = 0x01D0E75D;

    /// <summary>
    /// SKIN - Mesh Skin
    /// </summary>
    public const uint Skin = 0x01D0E76B;

    /// <summary>
    /// MLOD - Object Geometry LODs
    /// </summary>
    public const uint Mlod = 0x01D10F34;

    /// <summary>
    /// MTST - Material Set
    /// </summary>
    public const uint Mtst = 0x02019972;

    /// <summary>
    /// TREE
    /// </summary>
    public const uint Tree = 0x021D7E8C;

    /// <summary>
    /// VBUF (shadow) - Vertex Buffer for shadow meshes
    /// </summary>
    public const uint VbufShadow = 0x0229684B;

    /// <summary>
    /// IBUF (shadow) - Index Buffer for shadow meshes
    /// </summary>
    public const uint IbufShadow = 0x0229684F;

    /// <summary>
    /// TkMk
    /// </summary>
    public const uint TkMk = 0x033260E3;

    /// <summary>
    /// Slot Adjusts (no specific tag, uses "*")
    /// </summary>
    public const uint SlotAdjusts = 0x0355E0A6;

    /// <summary>
    /// LITE - Light
    /// </summary>
    public const uint Lite = 0x03B4C61D;

    /// <summary>
    /// ANIM - Animation
    /// </summary>
    public const uint Anim = 0x63A33EA7;

    /// <summary>
    /// VPXY - Model Links
    /// </summary>
    public const uint Vpxy = 0x736884F1;

    /// <summary>
    /// RSLT - Slot Definition
    /// </summary>
    public const uint Rslt = 0xD3044521;

    /// <summary>
    /// FTPT - Model Footprint
    /// </summary>
    public const uint Ftpt = 0xD382BF57;

    // Jazz State Machine chunk types (from JazzResource.cs)
    // These are RCOL blocks used in animation state machines

    /// <summary>
    /// S_SM - Jazz State Machine
    /// </summary>
    public const uint JazzStateMachine = 0x02D5DF13;

    /// <summary>
    /// S_St - Jazz State
    /// </summary>
    public const uint JazzState = 0x02EEDAFE;

    /// <summary>
    /// S_DG - Jazz Decision Graph
    /// </summary>
    public const uint JazzDecisionGraph = 0x02EEDB18;

    /// <summary>
    /// S_AD - Jazz Actor Definition
    /// </summary>
    public const uint JazzActorDefinition = 0x02EEDB2F;

    /// <summary>
    /// S_PD - Jazz Parameter Definition
    /// </summary>
    public const uint JazzParameterDefinition = 0x02EEDB46;

    /// <summary>
    /// Play - Jazz Play Animation Node
    /// </summary>
    public const uint JazzPlayAnimationNode = 0x02EEDB5F;

    /// <summary>
    /// Rand - Jazz Random Node
    /// </summary>
    public const uint JazzRandomNode = 0x02EEDB70;

    /// <summary>
    /// SoPn - Jazz Select On Parameter Node
    /// </summary>
    public const uint JazzSelectOnParameterNode = 0x02EEDB92;

    /// <summary>
    /// DG00 - Jazz Select On Destination Node
    /// </summary>
    public const uint JazzSelectOnDestinationNode = 0x02EEDBA5;

    /// <summary>
    /// SNSN - Jazz Next State Node
    /// </summary>
    public const uint JazzNextStateNode = 0x02EEEBDC;

    /// <summary>
    /// Prop - Jazz Create Prop Node
    /// </summary>
    public const uint JazzCreatePropNode = 0x02EEEBDD;

    /// <summary>
    /// AcOp - Jazz Actor Operation Node
    /// </summary>
    public const uint JazzActorOperationNode = 0x02EEEBDE;

    /// <summary>
    /// Stop - Jazz Stop Animation Node
    /// </summary>
    public const uint JazzStopAnimationNode = 0x0344D438;

    /// <summary>
    /// VBSI - Vertex Buffer Swizzle Info. Never stored as a standalone resource; legacy VBSI.ResourceType
    /// is 0xFFFFFFFF (VBSI.cs line 333).
    /// </summary>
    public const uint Vbsi = 0xFFFFFFFF;

    // ------------------------------------------------------------------------------------------------
    // Game types with no legacy RCOLResources.txt row.
    // Legacy has no wrapper for these ids, so s4pe shows them as raw data. Tags are from
    // legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt for FTPT, WMAP and RNDP. 0x033B2B66 is
    // UNKN there and KDTR in TS4ToolsExtensionCorrections.txt of TS4Tools.Core. 0x9D1AB874 is not listed there and
    // is SCLP in TS4ToolsExtensions.txt of TS4Tools.Core. The RCOL layout
    // was checked against the full game install with `ts4tools scan --roundtrip`. Every non-empty resource of
    // each type is a version 3 GenericRCOL with exactly one chunk. The chunk TGI type is the resource's own
    // type, the stored index is (0x2C + 16 * externals, rest of the data), and all resources re-serialise
    // byte-identically. Per-type resource counts are in docs/unsupported-resources.md.
    // ------------------------------------------------------------------------------------------------

    /// <summary>
    /// Footprint (Extensions.txt line 118: "0x4F726BBE FTPT .ftpt"). Every non-empty game resource holds one FTPT
    /// chunk, version 0x0C, area layout, parsed by <see cref="MeshChunks.FtptBlock"/> (legacy s4piRCOLChunks/FTPT.cs).
    /// </summary>
    public const uint Ftpt4F726BBE = 0x4F726BBE;

    /// <summary>
    /// Footprint (Extensions.txt line 199: "0xB734E44F FTPT .ftpt"). Every game resource holds one FTPT chunk,
    /// version 0x0C, area layout, parsed by <see cref="MeshChunks.FtptBlock"/> (legacy s4piRCOLChunks/FTPT.cs).
    /// </summary>
    public const uint FtptB734E44F = 0xB734E44F;

    /// <summary>
    /// World map (Extensions.txt line 65: "0x1CC04273 WMAP .worldmap"). Every game resource holds one chunk tagged
    /// WMAP, version 2. Legacy has no WMAP block, so the chunk is an <see cref="UnknownRcolBlock"/> (raw bytes).
    /// </summary>
    public const uint Wmap = 0x1CC04273;

    /// <summary>
    /// RNDP (Extensions.txt line 170: "0x9917EACD RNDP .bnry"). Every game resource holds one chunk tagged RNDP,
    /// version 2. Legacy has no RNDP block, so the chunk is an <see cref="UnknownRcolBlock"/> (raw bytes).
    /// </summary>
    public const uint Rndp = 0x9917EACD;

    /// <summary>
    /// Untagged binary (Extensions.txt line 17: "0x033B2B66 UNKN .bnry"). Every non-empty game resource holds one
    /// untagged chunk with no external references; many resources are empty. The chunk is an
    /// <see cref="UnknownRcolBlock"/>. TS4ToolsExtensionCorrections.txt (TS4Tools.Core) gives the type the tag KDTR,
    /// because Sims 4 Studio labels it a terrain KD-tree.
    /// </summary>
    public const uint Untagged033B2B66 = 0x033B2B66;

    /// <summary>
    /// Untagged RCOL that legacy does not know at all (not in Extensions.txt). Every game resource holds one untagged
    /// chunk; most carry one external reference to a 0x067CAA11 (BGEO) key, the rest none. The chunk is an
    /// <see cref="UnknownRcolBlock"/>. TS4ToolsExtensions.txt (TS4Tools.Core) gives the type the tag SCLP, because
    /// TS4 MorphMaker names the type Sculpt (legacy_references/TS4MorphMaker/src/Enums.cs line 247).
    /// </summary>
    public const uint Untagged9D1AB874 = 0x9D1AB874;

    /// <summary>
    /// All standalone RCOL resource type IDs (Y=yes in RCOLResources.txt, then the game types with no legacy
    /// row).
    /// </summary>
    /// <remarks>
    /// 0x02D5DF13 (Jazz) is commented out in RCOLResources.txt (legacy treats it as the text based
    /// "JAZZ tuning" resource) and 0x0344D438 is not listed at all, so neither is standalone. They remain
    /// valid chunk types inside an RCOL (see <see cref="RcolBlockRegistry"/>). TkMk (0x033260E3) is listed in
    /// RCOLResources.txt but the game stores it in a non-RCOL layout, so it is handled by <see cref="TrackMaskResource"/>.
    /// </remarks>
    public static readonly uint[] StandaloneTypes =
    [
        Modl,    // 0x01661233
        Matd,    // 0x01D0E75D
        Mlod,    // 0x01D10F34
        Mtst,    // 0x02019972
        Tree,    // 0x021D7E8C
        SlotAdjusts, // 0x0355E0A6
        Lite,    // 0x03B4C61D
        Anim,    // 0x63A33EA7
        Vpxy,    // 0x736884F1
        Rslt,    // 0xD3044521
        Ftpt,    // 0xD382BF57

        // Game types with no legacy RCOLResources.txt row (verified on the game install, see above)
        Ftpt4F726BBE,     // 0x4F726BBE
        FtptB734E44F,     // 0xB734E44F
        Wmap,             // 0x1CC04273
        Rndp,             // 0x9917EACD
        Untagged033B2B66, // 0x033B2B66
        Untagged9D1AB874, // 0x9D1AB874
    ];

    /// <summary>
    /// Gets a human-readable name for an RCOL resource type.
    /// </summary>
    public static string GetTypeName(uint resourceType) => resourceType switch
    {
        Geom => "GEOM",
        Modl => "MODL",
        Vbuf => "VBUF",
        Ibuf => "IBUF",
        Vrtf => "VRTF",
        Matd => "MATD",
        Skin => "SKIN",
        Mlod => "MLOD",
        Mtst => "MTST",
        Tree => "TREE",
        VbufShadow => "VBUF (shadow)",
        IbufShadow => "IBUF (shadow)",
        TkMk => "TkMk",
        SlotAdjusts => "Slot Adjusts",
        Lite => "LITE",
        Anim => "ANIM",
        Vpxy => "VPXY",
        Rslt => "RSLT",
        Ftpt => "FTPT",
        Ftpt4F726BBE => "FTPT",
        FtptB734E44F => "FTPT",
        Wmap => "WMAP",
        Rndp => "RNDP",
        // The chunks of Untagged033B2B66 / Untagged9D1AB874 have no tag: the hex fallback below identifies them.
        // (ExtList gives the two types the TS4Tools tags KDTR and SCLP, which no chunk carries.)
        Vbsi => "VBSI",
        // Jazz State Machine types
        JazzStateMachine => "S_SM (Jazz State Machine)",
        JazzState => "S_St (Jazz State)",
        JazzDecisionGraph => "S_DG (Jazz Decision Graph)",
        JazzActorDefinition => "S_AD (Jazz Actor Definition)",
        JazzParameterDefinition => "S_PD (Jazz Parameter Definition)",
        JazzPlayAnimationNode => "Play (Jazz Play Animation)",
        JazzRandomNode => "Rand (Jazz Random)",
        JazzSelectOnParameterNode => "SoPn (Jazz Select On Parameter)",
        JazzSelectOnDestinationNode => "DG00 (Jazz Select On Destination)",
        JazzNextStateNode => "SNSN (Jazz Next State)",
        JazzCreatePropNode => "Prop (Jazz Create Prop)",
        JazzActorOperationNode => "AcOp (Jazz Actor Operation)",
        JazzStopAnimationNode => "Stop (Jazz Stop Animation)",
        _ => $"0x{resourceType:X8}"
    };
}
