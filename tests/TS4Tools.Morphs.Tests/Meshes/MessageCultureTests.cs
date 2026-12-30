// Source: legacy has no counterpart (see src/TS4Tools.Morphs/Meshes/MessageText.cs): TS4 MorphMaker formats the
// numbers of its dialogs in the culture of the system. Every message of the library formats its numbers in the
// invariant culture.

using AwesomeAssertions;
using TS4Tools.Morphs.Meshes;
using TS4Tools.Wrappers.MeshChunks;
using Xunit;

namespace TS4Tools.Morphs.Tests.Meshes;

/// <summary>
/// One message of each family of the library in sv-SE, whose minus sign is U+2212 with ICU: each text must be the
/// literal ASCII text of the invariant culture. The vertex-ID messages (GeomVertexIds and
/// GeomBlock.DescribeVertexIdState) have no negative number, so their test pins a text with a number.
/// </summary>
public class MessageCultureTests
{
    private static string InSwedish(Action act)
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("sv-SE");
            // The test is worth something only when the culture writes another minus sign.
            (-2).ToString(CultureInfo.CurrentCulture).Should().NotBe("-2");
            var thrown = act.Should().Throw<Exception>().Which;
            return thrown.Message;
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    private static Ms3dModel OneGroup()
    {
        var model = new Ms3dModel { Version = 4, AnimationFps = 24f };
        model.Groups.Add(new Ms3dGroup("g"));
        return model;
    }

    [Fact]
    public void Ms3dReader_NegativeMaterialIndex_IsAscii()
    {
        byte[] file = Ms3dWriter.Write(OneGroup());
        // Header (14), three empty counts (2 each), the group flags (1), name (32) and triangle count (2).
        const int materialIndexAt = 14 + 2 + 2 + 2 + 1 + 32 + 2;
        file[materialIndexAt].Should().Be(0xFF);
        file[materialIndexAt] = 0xFE;

        InSwedish(() => Ms3dReader.Read(file)).Should().Be(
            "MS3D file cannot be read: group 1 has the material index -2, but it must be -1 (none), because the file " +
            "has no materials (offset 55).");
    }

    [Fact]
    public void Ms3dWriter_NegativeMaterialIndex_IsAscii()
    {
        var model = OneGroup();
        model.Groups[0].MaterialIndex = -2;

        InSwedish(() => Ms3dWriter.Write(model)).Should().Be(
            "MS3D model cannot be written: Groups[0].MaterialIndex is -2, but it must be -1 (none), because the model " +
            "has no materials.");
    }

    [Fact]
    public void MorphMeshImporter_NegativeCornerIndex_IsAscii()
    {
        var obj = new ObjMesh();
        obj.Positions.Add(Vector3.Zero);
        obj.Normals.Add(Vector3.UnitZ);
        var group = new ObjGroup("a");
        group.Faces.Add(new ObjFace(new ObjCorner(-1, 0, 1), new ObjCorner(1, 0, 1), new ObjCorner(1, 0, 1)));
        obj.Groups.Add(group);

        InSwedish(() => MorphMeshImporter.FromObj(obj)).Should().Be(
            "OBJ mesh cannot be imported: triangle 1 of group 1 ('a') (a face with four corners counts as two " +
            "triangles) has the position index -1, but it must be from 1 to 1 (the mesh has 1 position).");
    }

    [Fact]
    public void GeomMeshExporter_NegativeMtnfParameterCount_IsAscii()
    {
        var geom = GeomTestMesh.Triangle();
        geom.Shader = 1;
        geom.Mtnf = GeomTestMesh.TwoParameterMtnf();
        BinaryPrimitives.WriteInt32LittleEndian(geom.Mtnf.AsSpan(12), -1);
        var group = new GeomMeshGroup("g", geom.Block());

        InSwedish(() => GeomMeshExporter.ToMs3d([group], TestRig.Create(), 0)).Should().Be(
            "The MTNF of GEOM 1 of group 1 ('g') has the parameter count -1, which is negative, so its comment cannot " +
            "be written.");
    }

    [Fact]
    public void GeomMeshExporter_NegativeUvSet_IsAscii()
    {
        var group = new GeomMeshGroup("g", GeomTestMesh.Triangle().Block());

        InSwedish(() => GeomMeshExporter.ToObj([group], -1, false)).Should().Be(
            "The UV set index is -1, but it must be 0 or more (0 is the first set). (Parameter 'uvSet')");
    }

    [Fact]
    public void ObjReader_NegativeIndexBeforeTheFirstElement_IsAscii()
    {
        string text = "v 0 0 0\nf -5 1 1\n";

        InSwedish(() => ObjReader.Read(new StringReader(text))).Should().Be(
            "OBJ line 2: the position index -5 of the face corner '-5' names no position: 1 position was read before " +
            "this line.");
    }

    [Fact]
    public void ObjWriter_NegativeCornerIndex_IsAscii()
    {
        var mesh = new ObjMesh();
        mesh.Positions.Add(Vector3.Zero);
        mesh.TextureCoordinates.Add(Vector2.Zero);
        var group = new ObjGroup("a");
        group.Faces.Add(new ObjFace(new ObjCorner(1, -1, 0), new ObjCorner(1, 0, 0), new ObjCorner(1, 0, 0)));
        mesh.Groups.Add(group);

        InSwedish(() => ObjWriter.Write(mesh, new MemoryStream())).Should().Be(
            "OBJ mesh cannot be written: triangle 1 of group 1 ('a') (a face with four corners counts as two " +
            "triangles) has the texture coordinate index -1, but it must be 0 (none) or from 1 to 1 (the mesh has 1 " +
            "texture coordinate).");
    }

    [Fact]
    public void Ms3dModel_NegativeVertexIndex_IsAscii()
    {
        var model = OneGroup();
        model.Vertices.Add(new Ms3dVertex());

        InSwedish(() => model.GetBones(-1)).Should().Be(
            "The vertex index is -1, but it must be from 0 to 0 (the model has 1 vertex). (Parameter 'vertexIndex')");
    }

    [Fact]
    public void GeomVertexIds_StartNearIntMaxValue_IsAscii()
    {
        var mesh = new GeomTestMesh { Usages = [1, 2, 3, 4, 5] };
        mesh.Vertices.Add(new GeomTestVertex { Position = Vector3.Zero });
        mesh.Vertices.Add(new GeomTestVertex { Position = Vector3.One });
        var block = mesh.Block();

        InSwedish(() => GeomVertexIds.AddIdNumbers(block, int.MaxValue - 1)).Should().Be(
            "The vertex IDs from 2147483646 on would pass 2147483647. Give a smaller start. (Parameter 'start')");
    }

    // A value like the Label of Ms3dReader: an IFormattable whose text has a number formatted with the provider.
    private readonly struct Labelled(int number) : IFormattable
    {
        public string ToString(string? format, IFormatProvider? formatProvider) =>
            "joint " + number.ToString(formatProvider);
    }

    [Fact]
    public void InvariantText_TakesOnlyIFormattableValuesInItsGenericHoles()
    {
        var generic = typeof(InvariantText).GetMethods()
            .Where(m => m.Name == nameof(InvariantText.AppendFormatted) && m.IsGenericMethodDefinition)
            .ToList();

        generic.Should().HaveCount(2);
        foreach (var method in generic)
            method.GetGenericArguments().Single().GetGenericParameterConstraints().Should().Equal([typeof(IFormattable)], method.ToString());
    }

    [Fact]
    public void InvariantText_FormatsANegativeIntAFloatAndAFormattableValue_InTheInvariantCulture()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("sv-SE");
            (-2).ToString(CultureInfo.CurrentCulture).Should().NotBe("-2");

            MessageText.Format($"{-2} {-1.5f} {new Labelled(-3)} {-4:D2}").Should().Be("-2 -1.5 joint -3 -04");
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [Fact]
    public void GeomBlock_DescribeVertexIdState_IsAscii()
    {
        var block = GeomTestMesh.Triangle().Block();

        InSwedish(block.AddVertexIds).Should().Be(
            "AddVertexIds adds no VertexID entry. The GEOM is a base mesh with a VertexID entry (at index 7 of its " +
            "vertex formats). The vertex-ID tool gives every vertex a new ID in that entry, and AddVertexIds adds no " +
            "second entry. Set the IDs with VertexIDElement.Id.");
    }
}
