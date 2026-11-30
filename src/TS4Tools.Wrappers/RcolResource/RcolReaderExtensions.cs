// Source: legacy_references/Sims4Tools/s4pi Wrappers/GenericRCOLResource/ARCOLBlock.cs (Parse(Stream) pattern)
// Legacy blocks read the mesh math types from a Stream with BinaryReader, where a truncated stream throws
// EndOfStreamException. These helpers have no direct legacy equivalent: they read the same types from the
// bounds-checked span reader (Utilities/BoundedSpanReader.cs), which gives the same fail-fast behaviour.

using TS4Tools.Wrappers.MeshChunks;

namespace TS4Tools.Wrappers;

/// <summary>
/// <see cref="BoundedSpanReader"/> helpers for the mesh math types used by RCOL blocks.
/// </summary>
internal static class RcolReaderExtensions
{
    public static MeshVector3 ReadVector3(ref this BoundedSpanReader r)
    {
        int position = 0;
        return MeshVector3.Read(r.ReadSpan(MeshVector3.Size), ref position);
    }

    public static MeshVector4 ReadVector4(ref this BoundedSpanReader r)
    {
        int position = 0;
        return MeshVector4.Read(r.ReadSpan(MeshVector4.Size), ref position);
    }

    public static BoundingBox ReadBoundingBox(ref this BoundedSpanReader r)
    {
        int position = 0;
        return BoundingBox.Read(r.ReadSpan(BoundingBox.Size), ref position);
    }
}

/// <summary>
/// BinaryWriter helpers for the mesh math types used by RCOL blocks.
/// </summary>
internal static class RcolWriterExtensions
{
    public static void Write(this BinaryWriter w, MeshVector3 v)
    {
        w.Write(v.X);
        w.Write(v.Y);
        w.Write(v.Z);
    }

    public static void Write(this BinaryWriter w, MeshVector4 v)
    {
        w.Write(v.X);
        w.Write(v.Y);
        w.Write(v.Z);
        w.Write(v.W);
    }

    public static void Write(this BinaryWriter w, BoundingBox b)
    {
        w.Write(b.Min);
        w.Write(b.Max);
    }
}
