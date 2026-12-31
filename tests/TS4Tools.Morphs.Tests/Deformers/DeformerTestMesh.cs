// Source: legacy has no counterpart. Test meshes for the deformer map builder (src/TS4Tools.Morphs/Deformers), in the
// form that TS4 MorphMaker reads (legacy_references/TS4MorphMaker/src/OBJ.cs lines 185-340: positions, texture
// coordinates, normals and triangles with 1-based indices).

using TS4Tools.Morphs.Meshes;

namespace TS4Tools.Morphs.Tests.Deformers;

/// <summary>Builds base and morph meshes for the tests of <c>DeformerMapBuilder</c>.</summary>
internal static class DeformerTestMesh
{
    /// <summary>The key of the shape map of a test build.</summary>
    internal static ResourceKey ShapeKey { get; } = new(0xDB43E069, 0, 0x1001);

    /// <summary>The key of the normals map of a test build.</summary>
    internal static ResourceKey NormalsKey { get; } = new(0xDB43E069, 0, 0x1002);

    /// <summary>
    /// A grid of <paramref name="columns"/> x <paramref name="rows"/> vertices with jittered texture coordinates from
    /// U <paramref name="uFrom"/> to 1 and V 0 to 1, in two groups, with some faces left out (holes, so that pixels lie
    /// near faces and not in them) and some slivers. Every corner uses the same index for its position, texture
    /// coordinate and normal.
    /// </summary>
    internal static ObjMesh Grid(int columns, int rows, int seed, float uFrom = 0.45f, bool holes = true)
    {
        var random = new Random(seed);
        var mesh = new ObjMesh();
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < columns; c++)
            {
                float u = uFrom + ((1f - uFrom) * c / (columns - 1));
                float v = (float)r / (rows - 1);
                if (c > 0 && c < columns - 1)
                    u += (float)((random.NextDouble() - 0.5) * 0.4 * (1f - uFrom) / columns);
                if (r > 0 && r < rows - 1)
                    v += (float)((random.NextDouble() - 0.5) * 0.4 / rows);
                mesh.TextureCoordinates.Add(new Vector2(u, v));
                mesh.Positions.Add(new Vector3(u * 2f, v * 3f, 0.1f * MathF.Sin(u * 7f)));
                mesh.Normals.Add(Vector3.Normalize(new Vector3(0.1f * u, 0.05f, 1f)));
            }
        }

        var first = new ObjGroup("body");
        var second = new ObjGroup("other");
        mesh.Groups.Add(first);
        mesh.Groups.Add(second);
        for (int r = 0; r < rows - 1; r++)
        {
            for (int c = 0; c < columns - 1; c++)
            {
                // a few holes, away from the edges
                if (holes && (r * 31 + c * 17) % 23 == 0 && r > 0 && c > 0)
                    continue;
                int i = (r * columns) + c + 1;
                var group = r < rows / 2 ? first : second;
                group.Faces.Add(Face(i, i + 1, i + columns));
                group.Faces.Add(Face(i + 1, i + columns + 1, i + columns));
            }
        }

        return mesh;
    }

    /// <summary>A copy of <paramref name="mesh"/> with each vertex moved by a bump around (<paramref name="u0"/>, <paramref name="v0"/>) and its normal tilted.</summary>
    internal static ObjMesh Morph(ObjMesh mesh, float u0 = 0.75f, float v0 = 0.5f, float radius = 0.2f, float height = 0.3f)
    {
        var morph = Copy(mesh);
        for (int i = 0; i < morph.Positions.Count; i++)
        {
            var uv = mesh.TextureCoordinates[i];
            float du = uv.X - u0, dv = uv.Y - v0;
            float f = MathF.Max(0f, 1f - (MathF.Sqrt((du * du) + (dv * dv)) / radius));
            var p = mesh.Positions[i];
            morph.Positions[i] = new Vector3(p.X + (0.2f * f * du), p.Y - (0.1f * f), p.Z + (height * f));
            var n = mesh.Normals[i];
            morph.Normals[i] = Vector3.Normalize(new Vector3(n.X + (0.5f * f * du), n.Y + (0.5f * f * dv), n.Z));
        }

        return morph;
    }

    /// <summary>A copy of the mesh: the same lists and faces in new lists.</summary>
    internal static ObjMesh Copy(ObjMesh mesh)
    {
        var copy = new ObjMesh();
        copy.Positions.AddRange(mesh.Positions);
        copy.TextureCoordinates.AddRange(mesh.TextureCoordinates);
        copy.Normals.AddRange(mesh.Normals);
        copy.VertexIds.AddRange(mesh.VertexIds);
        foreach (var g in mesh.Groups)
        {
            var group = new ObjGroup(g.Name);
            group.Faces.AddRange(g.Faces);
            copy.Groups.Add(group);
        }

        return copy;
    }

    internal static ObjFace Face(int a, int b, int c) => new(new(a, a, a), new(b, b, b), new(c, c, c));
}
