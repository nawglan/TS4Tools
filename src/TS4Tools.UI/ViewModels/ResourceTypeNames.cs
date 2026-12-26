using TS4Tools.Extensions;

namespace TS4Tools.UI.ViewModels;

/// <summary>
/// The name that the application shows for a resource type: a friendly name for a few common types, otherwise the
/// tag of <see cref="ExtList"/>, otherwise "Unknown".
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pi Extras/Extensions/ExtList.cs lines 32-82 gives the tag. Legacy s4pe has no
/// friendly names: its resource list shows the tag only
/// (legacy_references/Sims4Tools/s4pe/BrowserWidget/BrowserWidget.cs lines 710-730). The friendly names are a
/// TS4Tools addition. The resource list and the Package Statistics window both take the name from this class, so
/// that they cannot disagree (issue #327).
/// </remarks>
internal static class ResourceTypeNames
{
    private static readonly Dictionary<uint, string> FriendlyNames = new()
    {
        { 0x220557DA, "String Table (STBL)" },
        { 0x0166038C, "Name Map" },
        { 0x545AC67A, "SimData (DATA)" },
        { 0x01D10F34, "Model LOD (MLOD)" },
        { 0x015A1849, "Geometry (GEOM)" },
        { 0x00B2D882, "Image (DDS/DST)" },
        { 0x034AEECB, "CAS Part" },
        { 0x319E4F1D, "Catalog Object (COBJ)" },
        { 0x0418FE2A, "Fence (CFEN)" },
        { 0x03B33DDF, "Tuning (XML)" },
        // The buff tuning: BUFF in the game Python (sims4/resources.py), and "TS4 XML -- buff" in the legacy
        // TextResources.txt (legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 46). It is
        // one of many instance tuning types, so the name says which one.
        { 0x6017E896, "Buff Tuning (XML)" },
        // Legacy Extensions.txt line 151 gives this type "_XML .manifest", and legacy s4pe calls it the Sims3Pack
        // manifest (legacy_references/Sims4Tools/s4pe/Import/Import.cs line 79).
        { 0x73E93EEB, "Manifest (XML)" }
    };

    /// <summary>
    /// The name with no type ID, for a view that shows the ID in a column of its own: the friendly name, otherwise
    /// the tag of <see cref="ExtList"/> (for example "WMRF"), otherwise "Unknown".
    /// </summary>
    public static string ShortName(uint resourceType) => FriendlyNames.TryGetValue(resourceType, out var name)
        ? name
        : ExtList.IsKnown(resourceType)
            ? ExtList.GetTag(resourceType)
            : "Unknown";

    /// <summary>
    /// The name for a view with no column for the type ID: the friendly name, otherwise the tag or "Unknown" with
    /// the type ID (for example "WMRF (0x78C8BCE4)").
    /// </summary>
    public static string NameWithId(uint resourceType) => FriendlyNames.TryGetValue(resourceType, out var name)
        ? name
        : $"{ShortName(resourceType)} (0x{resourceType:X8})";
}
