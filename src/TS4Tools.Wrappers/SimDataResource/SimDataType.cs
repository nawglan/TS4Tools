// Source: legacy_references/Sims4Tools/s4pi Wrappers/DataResource/DataResource.cs lines 48-72, 211-236, 416-427
// and 572-593 for the structures, and game data of December 2026 for the rest.
// Legacy has no XML form, and its writer does not run: UnParse returns the bytes that it read.
// Legacy reads the type of a column as a number and knows no names, sizes or alignments. The names are the names of
// the XML form of Sims 4 Studio. The game files of December 2026 give the sizes and alignments.

namespace TS4Tools.Wrappers;

/// <summary>
/// The type of a column or a table in the binary form of SimData, with the code that the game stores.
/// </summary>
/// <remarks>
/// <see cref="SimDataFieldType"/> is the public enum with the same names and codes (issue #289). This enum is the
/// one that the conversion code uses. <c>SimDataFieldTypeExtensions</c> takes the sizes and the names from here, and
/// a test makes sure that the two enums agree.
/// </remarks>
internal enum SimDataType : ushort
{
    Boolean = 0,
    Char8 = 1,
    Int8 = 2,
    UInt8 = 3,
    Int16 = 4,
    UInt16 = 5,
    Int32 = 6,
    UInt32 = 7,
    Int64 = 8,
    UInt64 = 9,
    Single = 10,
    String = 11,
    HashedString = 12,
    Object = 13,
    Vector = 14,
    Float2 = 15,
    Float3 = 16,
    Float4 = 17,
    TableSetReference = 18,
    ResourceKey = 19,
    LocalizationKey = 20,
    Variant = 21,
}

/// <summary>
/// The size, the alignment and the XML name of each <see cref="SimDataType"/>.
/// </summary>
internal static class SimDataTypes
{
    /// <summary>The number of bytes that a value of the type takes in a row.</summary>
    public static int Size(SimDataType type) => type switch
    {
        SimDataType.Boolean or SimDataType.Char8 or SimDataType.Int8 or SimDataType.UInt8 => 1,
        SimDataType.Int16 or SimDataType.UInt16 => 2,
        SimDataType.Int32 or SimDataType.UInt32 or SimDataType.Single or SimDataType.String
            or SimDataType.Object or SimDataType.LocalizationKey => 4,
        SimDataType.Int64 or SimDataType.UInt64 or SimDataType.HashedString or SimDataType.Vector
            or SimDataType.Float2 or SimDataType.TableSetReference or SimDataType.Variant => 8,
        SimDataType.Float3 => 12,
        SimDataType.Float4 or SimDataType.ResourceKey => 16,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "The type is not a SimData type."),
    };

    /// <summary>The alignment of a value of the type in a row.</summary>
    public static int Alignment(SimDataType type) => type switch
    {
        SimDataType.Boolean or SimDataType.Char8 or SimDataType.Int8 or SimDataType.UInt8 => 1,
        SimDataType.Int16 or SimDataType.UInt16 => 2,
        SimDataType.Int64 or SimDataType.UInt64 or SimDataType.TableSetReference or SimDataType.ResourceKey => 8,
        _ when Enum.IsDefined(type) => 4,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "The type is not a SimData type."),
    };

    // Enum.TryParse also takes numbers and other letter cases. The XML form uses only the exact names.
    private static readonly FrozenDictionary<string, SimDataType> ByName =
        Enum.GetValues<SimDataType>().ToFrozenDictionary(type => type.ToString(), StringComparer.Ordinal);

    /// <summary>
    /// Finds the type with the XML name <paramref name="name"/>. The comparison is exact, as in the files of Sims 4
    /// Studio.
    /// </summary>
    public static bool TryParse(string name, out SimDataType type) => ByName.TryGetValue(name, out type);
}
