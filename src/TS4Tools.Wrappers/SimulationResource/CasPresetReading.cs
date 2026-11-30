// Source: legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/Handlers/Flag.cs lines 36-42 and 49-54 (one tag:
// uint16 category, then a uint32 or uint16 value) and Lists/FlagList.cs lines 54-60 (uint32 count, then the tags).
// Legacy reads these lists only inside CAS parts; the pelt layer, pet coat pattern and sim preset types store the same
// counted list.

using TS4Tools.Wrappers.CasPartResource;

namespace TS4Tools.Wrappers;

/// <summary>Reading helpers shared by the pelt layer, pet coat pattern and sim preset wrappers.</summary>
internal static class CasPresetReading
{
    /// <summary>
    /// Reads a uint32 tag count and that many tags. The count is checked against the bytes that remain before
    /// anything is allocated.
    /// </summary>
    public static CaspFlag[] ReadTags(ref BoundedSpanReader reader, bool use32BitValue)
    {
        int size = CaspFlag.GetSerializedSize(use32BitValue);
        int count = reader.CheckCount(reader.ReadUInt32(), size, "tags");
        var tags = new CaspFlag[count];
        for (int i = 0; i < count; i++)
            tags[i] = CaspFlag.Parse(reader.ReadSpan(size), use32BitValue);
        return tags;
    }
}
