// Source: legacy_references/Sims4Tools/s4pi Wrappers/DataResource/DataFlags.cs lines 10-47 (the legacy type table
// and its sizes).
// Planned difference from legacy: the legacy table is a guess. It has 12 of the 22 types of the game, it names three
// of them Unknown, and its sizes are wrong for a Boolean (4 bytes, the game has 1) and for type 11 (8 bytes, the game
// has 4). A type that it does not have got 4 bytes. An edit with those sizes wrote over the values of other columns
// (issue #289). The names and the sizes here are those of SimDataType, which the XML conversion proved on the game
// files of December 2026: the SimData of the game come back byte for byte.

namespace TS4Tools.Wrappers;

/// <summary>
/// The type of a column in a SimData resource, with the code that the game stores.
/// </summary>
/// <remarks>
/// <para>The names are the names of the XML form of Sims 4 Studio.</para>
/// <para>The legacy names are gone: <c>Integer16</c> is <see cref="Int32"/>, <c>Unknown1</c> is <see cref="UInt32"/>,
/// <c>Unknown2</c> is <see cref="Int64"/>, <c>FloatValue</c> is <see cref="Single"/>, <c>VFX</c> is
/// <see cref="String"/>, <c>Unknown3</c> is <see cref="Vector"/>, <c>RGBColor</c> is <see cref="Float3"/>,
/// <c>ARGBColor</c> is <see cref="Float4"/>, <c>DataInstance</c> is <see cref="TableSetReference"/>,
/// <c>ImageInstance</c> is <see cref="ResourceKey"/> and <c>StringInstance</c> is <see cref="LocalizationKey"/>. They
/// did not stay as second names for the same codes: code such as <c>case Integer16: SetInt16(...)</c> would compile and
/// then fail when it runs, and <c>ToString</c> of an enum with two names for a code gives either name.</para>
/// </remarks>
[SuppressMessage("Naming", "CA1720:Identifier contains type name",
    Justification = "The names are the type names of the SimData XML form of Sims 4 Studio, which a user sees in an exported file.")]
public enum SimDataFieldType : uint
{
    /// <summary>A Boolean: 1 byte, 0 or 1.</summary>
    Boolean = 0,

    /// <summary>A character: 1 byte.</summary>
    Char8 = 1,

    /// <summary>A signed integer of 1 byte.</summary>
    Int8 = 2,

    /// <summary>An unsigned integer of 1 byte.</summary>
    UInt8 = 3,

    /// <summary>A signed integer of 2 bytes.</summary>
    Int16 = 4,

    /// <summary>An unsigned integer of 2 bytes.</summary>
    UInt16 = 5,

    /// <summary>A signed integer of 4 bytes.</summary>
    Int32 = 6,

    /// <summary>An unsigned integer of 4 bytes.</summary>
    UInt32 = 7,

    /// <summary>A signed integer of 8 bytes.</summary>
    Int64 = 8,

    /// <summary>An unsigned integer of 8 bytes.</summary>
    UInt64 = 9,

    /// <summary>A floating point number of 4 bytes.</summary>
    Single = 10,

    /// <summary>A text: 4 bytes, the offset of the characters.</summary>
    String = 11,

    /// <summary>A text with its hash: 8 bytes, the offset of the characters and the hash.</summary>
    HashedString = 12,

    /// <summary>A row of another table: 4 bytes, the offset of the row.</summary>
    Object = 13,

    /// <summary>A list: 8 bytes, the offset of the first element and the count.</summary>
    Vector = 14,

    /// <summary>Two floating point numbers: 8 bytes.</summary>
    Float2 = 15,

    /// <summary>Three floating point numbers: 12 bytes.</summary>
    Float3 = 16,

    /// <summary>Four floating point numbers: 16 bytes.</summary>
    Float4 = 17,

    /// <summary>The instance of another SimData: 8 bytes.</summary>
    TableSetReference = 18,

    /// <summary>A resource key: 16 bytes, stored as instance, type, group.</summary>
    ResourceKey = 19,

    /// <summary>The key of a text in a string table: 4 bytes.</summary>
    LocalizationKey = 20,

    /// <summary>A value of a type that the row names: 8 bytes, the offset of the value and the hash of the type.</summary>
    Variant = 21,
}

/// <summary>
/// The sizes of the SimData column types.
/// </summary>
public static class SimDataFieldTypeExtensions
{
    /// <summary>
    /// Gets the number of bytes that a value of the type takes in a row, or 0 for a type that the game does not
    /// have. A column with the size 0 has no cell that the wrapper reads or writes.
    /// </summary>
    public static int GetSize(this SimDataFieldType type) =>
        IsKnownType((uint)type) ? SimDataTypes.Size((SimDataType)type) : 0;

    /// <summary>
    /// Gets the name of the type, as the XML form of Sims 4 Studio writes it (for example <c>Int32</c>), or
    /// <c>Unknown (0x16)</c> for a type that the game does not have.
    /// </summary>
    public static string GetName(this SimDataFieldType type) =>
        IsKnownType((uint)type) ? ((SimDataType)type).ToString() : $"Unknown (0x{(uint)type:X2})";

    /// <summary>
    /// Says if <paramref name="typeValue"/> is the code of a type that the game has.
    /// </summary>
    public static bool IsKnownType(uint typeValue) => typeValue <= (uint)SimDataType.Variant;
}
