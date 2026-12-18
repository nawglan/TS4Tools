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
/// The names are the names of the XML form of Sims 4 Studio. The names of the legacy table stay as obsolete names for
/// the same codes, so that code that uses them still compiles.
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

    /// <summary>The legacy name of <see cref="Int32"/>. The value has 4 bytes, not 2.</summary>
    [Obsolete("Type 6 is a 32-bit integer. Use Int32.")]
    Integer16 = Int32,

    /// <summary>The legacy name of <see cref="UInt32"/>.</summary>
    [Obsolete("Use UInt32.")]
    Unknown1 = UInt32,

    /// <summary>The legacy name of <see cref="Int64"/>.</summary>
    [Obsolete("Use Int64.")]
    Unknown2 = Int64,

    /// <summary>The legacy name of <see cref="Single"/>.</summary>
    [Obsolete("Use Single.")]
    FloatValue = Single,

    /// <summary>The legacy name of <see cref="String"/>. The value is the offset of a text, in 4 bytes.</summary>
    [Obsolete("Type 11 is a text. Use String.")]
    VFX = String,

    /// <summary>The legacy name of <see cref="Vector"/>.</summary>
    [Obsolete("Use Vector.")]
    Unknown3 = Vector,

    /// <summary>The legacy name of <see cref="Float3"/>. The value is three floating point numbers.</summary>
    [Obsolete("Type 16 is three floating point numbers. Use Float3.")]
    RGBColor = Float3,

    /// <summary>The legacy name of <see cref="Float4"/>. The value is four floating point numbers.</summary>
    [Obsolete("Type 17 is four floating point numbers. Use Float4.")]
    ARGBColor = Float4,

    /// <summary>The legacy name of <see cref="TableSetReference"/>.</summary>
    [Obsolete("Use TableSetReference.")]
    DataInstance = TableSetReference,

    /// <summary>The legacy name of <see cref="ResourceKey"/>. The key can name a resource of any type.</summary>
    [Obsolete("Use ResourceKey.")]
    ImageInstance = ResourceKey,

    /// <summary>The legacy name of <see cref="LocalizationKey"/>.</summary>
    [Obsolete("Use LocalizationKey.")]
    StringInstance = LocalizationKey,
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
    /// <remarks>
    /// <c>ToString</c> of the enum can give an obsolete name, because an obsolete name has the code of its new name.
    /// </remarks>
    public static string GetName(this SimDataFieldType type) =>
        IsKnownType((uint)type) ? ((SimDataType)type).ToString() : $"Unknown (0x{(uint)type:X2})";

    /// <summary>
    /// Says if <paramref name="typeValue"/> is the code of a type that the game has.
    /// </summary>
    public static bool IsKnownType(uint typeValue) => typeValue <= (uint)SimDataType.Variant;
}
