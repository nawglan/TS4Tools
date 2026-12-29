// Source: legacy_references/Sims4Tools/s4pi Wrappers/RigResource/RigResource.cs lines 156-161
// Source: legacy_references/TS4MorphMaker/src/RIG.cs lines 169-186 (every RIG is the Clear format)

namespace TS4Tools.Wrappers;

/// <summary>
/// Specifies the format of a RIG resource.
/// </summary>
public enum RigFormat
{
    /// <summary>
    /// Raw Granny2 data - passed through without parsing. The reader gives it only for data that the Clear reading
    /// does not read and that s4pi does not take as the Clear format. No game rig has it, so it is kept only
    /// (DECISIONS.md D-0026): <see cref="RigResource.SetRawGrannyData"/> takes only a rig that the reader gave as raw or
    /// wrapped Granny data, and sets it there for any data. The writer then refuses data that would not read back as
    /// raw Granny data.
    /// </summary>
    RawGranny,

    /// <summary>
    /// Wrapped Granny format (treated as RawGranny in legacy).
    /// The reader gives it when first 4 bytes == 0x8EAF13DE and next 4 == 0x00000000, and the Clear reading does not
    /// read the data.
    /// </summary>
    WrappedGranny,

    /// <summary>
    /// Clear format - native parsed format with bones and IK chains.
    /// Every rig that the Clear reading reads to the end, of any version, as TS4 MorphMaker reads every rig. Planned
    /// difference from legacy: s4pi takes only version 3 or 4 with subversion 1 or 2 as Clear.
    /// </summary>
    Clear
}
