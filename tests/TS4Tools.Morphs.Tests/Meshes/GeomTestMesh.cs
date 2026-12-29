using TS4Tools.Wrappers;
using TS4Tools.Wrappers.Hashing;
using TS4Tools.Wrappers.MeshChunks;

namespace TS4Tools.Morphs.Tests.Meshes;

/// <summary>One vertex of a <see cref="GeomTestMesh"/>: the value of each element that the formats name.</summary>
internal sealed class GeomTestVertex
{
    public Vector3 Position { get; set; }

    public Vector3 Normal { get; set; } = Vector3.UnitZ;

    /// <summary>The texture coordinate of each UV entry, in format order.</summary>
    public Vector2[] Uvs { get; set; } = [Vector2.Zero, Vector2.Zero];

    /// <summary>The four bone assignment bytes in file order.</summary>
    public byte[] Bones { get; set; } = [0, 0, 0, 0];

    /// <summary>The four weights of version 0x0C and later.</summary>
    public byte[] Weights { get; set; } = [255, 0, 0, 0];

    /// <summary>The four weights of version 5.</summary>
    public float[] FloatWeights { get; set; } = [1f, 0f, 0f, 0f];

    public uint Tag { get; set; }

    public uint Id { get; set; }
}

/// <summary>
/// Builds the bytes of a GEOM chunk by hand from the layout of the format (legacy_references/TS4MorphMaker/src/
/// GEOM.cs lines 1236-1390 give the read order; the data type and size of each format are those of
/// legacy_references/Sims4Tools/s4pi Wrappers/MeshChunks/GEOM.cs lines 256-310) and reads them with
/// <see cref="GeomBlock"/>, so that no test GEOM is made by the class under test.
/// </summary>
internal sealed class GeomTestMesh
{
    /// <summary>The order of most game GEOMs with vertex IDs: position, normal, two UV sets, tag value, bone
    /// assignment, weights, vertex ID, tangent.</summary>
    public static readonly uint[] HeadFormats = [1, 2, 3, 3, 7, 4, 5, 10, 6];

    public uint Version { get; set; } = GeomBlock.Version14;

    public uint[] Usages { get; set; } = HeadFormats;

    public List<GeomTestVertex> Vertices { get; } = [];

    public List<(ushort A, ushort B, ushort C)> Faces { get; } = [];

    public List<uint> BoneHashes { get; } = [];

    public List<(uint Type, uint Group, ulong Instance)> Tgis { get; } = [];

    public uint Shader { get; set; }

    public byte[]? Mtnf { get; set; }

    /// <summary>A triangle of three vertices with distinct values, bones 0 to 2 and the rig hashes of the test rig.</summary>
    public static GeomTestMesh Triangle(uint version = GeomBlock.Version14, uint[]? usages = null, uint idBase = 100)
    {
        var mesh = new GeomTestMesh { Version = version, Usages = usages ?? HeadFormats };
        for (int i = 0; i < 3; i++)
        {
            mesh.Vertices.Add(new GeomTestVertex
            {
                Position = new Vector3(i + 0.5f, i * 2f, -i - 0.25f),
                Normal = Vector3.Normalize(new Vector3(i, 1f, 0.5f)),
                Uvs = [new Vector2(0.125f * (i + 1), 0.25f * i), new Vector2(-0.5f + (0.25f * i), 0.75f)],
                Bones = [(byte)i, 1, 2, 0],
                Weights = [255, 0, 0, 0],
                Tag = 0xFF000000u + (uint)i,
                Id = idBase + (uint)i,
            });
        }

        mesh.Faces.Add((0, 1, 2));
        mesh.BoneHashes.AddRange([TestRig.Hash("b__ROOT__"), TestRig.Hash("b__Spine0__"), TestRig.Hash("b__Head__")]);
        mesh.Tgis.Add((0x00B2D882u, 0u, 0x44197BC66DBFC80DUL));
        return mesh;
    }

    public GeomBlock Block() => new(Build());

    public byte[] Build()
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);

        w.Write("GEOM"u8.ToArray());
        w.Write(Version);
        long tgiOffsetPos = ms.Position;
        w.Write(0u);
        w.Write(0u);
        w.Write(Shader);
        if (Shader != 0)
        {
            byte[] mtnf = Mtnf ?? [];
            w.Write(mtnf.Length);
            w.Write(mtnf);
        }

        w.Write(0u); // merge group
        w.Write(0u); // sort order
        w.Write(Vertices.Count);

        w.Write(Usages.Length);
        foreach (uint usage in Usages)
        {
            (uint type, byte size) = usage switch
            {
                1 or 2 or 6 => (1u, (byte)12),
                3 => (1u, (byte)8),
                4 => (2u, (byte)4),
                5 => Version == GeomBlock.Version5 ? (1u, (byte)16) : (2u, (byte)4),
                7 => (3u, (byte)4),
                10 => (4u, (byte)4),
                _ => throw new ArgumentOutOfRangeException(nameof(usage)),
            };
            w.Write(usage);
            w.Write(type);
            w.Write(size);
        }

        foreach (var v in Vertices)
        {
            int uv = 0;
            foreach (uint usage in Usages)
            {
                switch (usage)
                {
                    case 1: Write(w, v.Position); break;
                    case 2: Write(w, v.Normal); break;
                    case 3: w.Write(v.Uvs[uv].X); w.Write(v.Uvs[uv].Y); uv++; break;
                    case 4: w.Write(v.Bones); break;
                    case 5 when Version == GeomBlock.Version5:
                        foreach (float f in v.FloatWeights)
                            w.Write(f);
                        break;
                    case 5: w.Write(v.Weights); break;
                    case 6: Write(w, Vector3.UnitX); break;
                    case 7: w.Write(v.Tag); break;
                    case 10: w.Write(v.Id); break;
                }
            }
        }

        w.Write(1);
        w.Write((byte)2);
        w.Write(Faces.Count * 3);
        foreach (var (a, b, c) in Faces)
        {
            w.Write(a);
            w.Write(b);
            w.Write(c);
        }

        if (Version == GeomBlock.Version5)
        {
            w.Write(0); // skin index
        }
        else
        {
            w.Write(0); // UV stitches
            if (Version >= GeomBlock.Version13)
                w.Write(0); // seam stitches
            w.Write(0); // slot ray intersections
        }

        w.Write(BoneHashes.Count);
        foreach (uint hash in BoneHashes)
            w.Write(hash);
        if (Version >= GeomBlock.Version15)
            w.Write(0); // geometry states

        long tgiStart = ms.Position;
        w.Write(Tgis.Count);
        foreach (var (type, group, instance) in Tgis)
        {
            w.Write(type);
            w.Write(group);
            w.Write(instance);
        }

        long end = ms.Position;
        ms.Position = tgiOffsetPos;
        w.Write((uint)(tgiStart - (tgiOffsetPos + 4)));
        w.Write((uint)(end - tgiStart));
        return ms.ToArray();
    }

    /// <summary>
    /// An MTNF of two parameters: one of two floats (type 1) and one of one int (type 2), with their three values
    /// after the parameter list (legacy GEOM.cs lines 3163-3199 read it so).
    /// </summary>
    public static byte[] TwoParameterMtnf()
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("MTNF"u8.ToArray());
        w.Write(0);         // zero
        w.Write(12);        // data size: three 4-byte values
        w.Write(2);         // parameter count
        w.Write(0x11111111u); w.Write(1u); w.Write(2u); w.Write(48u);
        w.Write(0x22222222u); w.Write(2u); w.Write(1u); w.Write(56u);
        w.Write(0.5f); w.Write(-1f); w.Write(7);
        return ms.ToArray();
    }

    private static void Write(BinaryWriter w, Vector3 v)
    {
        w.Write(v.X);
        w.Write(v.Y);
        w.Write(v.Z);
    }
}

/// <summary>A rig built in code: the bones that the test GEOMs name, with FNV-32 hashes as the game stores them.</summary>
internal static class TestRig
{
    public static uint Hash(string name) => FnvHash.Fnv32(name);

    public static RigBone Bone(string name, int parent, Vector3 position = default, Vector4? orientation = null)
    {
        var q = orientation ?? new Vector4(0f, 0f, 0f, 1f);
        return new RigBone
        {
            Name = name,
            ParentBoneIndex = parent,
            Hash = Hash(name),
            Position = new MeshVector3(position.X, position.Y, position.Z),
            Orientation = new MeshVector4(q.X, q.Y, q.Z, q.W),
        };
    }

    /// <summary>
    /// ROOT, a slot bone (left out), Spine0 rotated 90 degrees about X, a CAS lip bone (left out), Head rotated 90
    /// degrees about Z.
    /// </summary>
    public static RigResource Create()
    {
        float s = MathF.Sqrt(0.5f);
        var rig = new RigResource(new ResourceKey(RigResource.TypeId, 0, 1), ReadOnlyMemory<byte>.Empty);
        rig.AddBone(Bone("b__ROOT__", -1));
        rig.AddBone(Bone("b__ROOT_slot", 0));
        rig.AddBone(Bone("b__Spine0__", 0, new Vector3(0f, 1f, 0.25f), new Vector4(s, 0f, 0f, s)));
        rig.AddBone(Bone("b__CAS_LowerLip__", 2));
        rig.AddBone(Bone("b__Head__", 2, new Vector3(0f, 0.5f, 0f), new Vector4(0f, 0f, s, s)));
        return rig;
    }
}
