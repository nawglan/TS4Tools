using AwesomeAssertions;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.Blender.Tests;

public class BlenderExchangeTests
{
    private const string Bones2 = """
        [{"name":"b__ROOT__","parent":-1,"t":[0,0,0],"r":[0,0,0,1],"s":[1,1,1]},
         {"name":"b__Spine__","parent":0,"t":[0,1,0],"r":[0,0,0,1],"s":[1,1,1]}]
        """;

    private static string Doc(string? bones = null, string tickCount = "4", string tickLength = "0.5", string tracks = "[]",
        string format = "\"ts4tools-blender-exchange\"", string version = "1") =>
        $$"""{"format":{{format}},"version":{{version}},"clipName":"c","tickCount":{{tickCount}},"tickLength":{{tickLength}},"bones":{{bones ?? Bones2}},"tracks":{{tracks}}}""";

    private static ClipAnimation Read(string json) => BlenderExchange.Read(new MemoryStream(Encoding.UTF8.GetBytes(json)));

    [Fact]
    public void WriteThenRead_GivesTheSameAnimation()
    {
        var animation = new ClipAnimation
        {
            ClipName = "a_clip_x",
            TickCount = 166,
            TickLength = 0.033333335f,
            Bones =
            [
                new ClipRestBone("b__ROOT__", -1, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1),
                new ClipRestBone("b__Spine__", 0, 0.1f, 1.0074f, -0.3f, 0.5f, 0.5f, 0.5f, 0.5f, 1, 1.25f, 1),
            ],
            Tracks =
            [
                new ClipBoneTrack(1,
                    [new ClipKey(0, 0.1f, 1.0074f, 0.0f, 0), new ClipKey(165, 1f / 3f, 2, 3, 0)],
                    [new ClipKey(0, 0.5f, 0.5f, 0.5f, 0.5f), new ClipKey(10, 0, 0, 0, 1)],
                    [new ClipKey(3, 1, 2, 1, 0)]),
            ],
        };

        using var stream = new MemoryStream();
        BlenderExchange.Write(stream, animation);
        stream.Position = 0;
        var back = BlenderExchange.Read(stream);

        back.ClipName.Should().Be(animation.ClipName);
        back.TickCount.Should().Be(animation.TickCount);
        back.TickLength.Should().Be(animation.TickLength);
        back.Bones.Should().Equal(animation.Bones);
        back.Tracks.Should().HaveCount(1);
        var t = back.Tracks[0];
        t.Bone.Should().Be(1);
        t.Translation.Should().Equal(animation.Tracks[0].Translation!);
        t.Rotation.Should().Equal(animation.Tracks[0].Rotation!);
        t.Scale.Should().Equal(animation.Tracks[0].Scale!);
    }

    private static ClipAnimation TwoBones(int tickCount, params ClipBoneTrack[] tracks) => new()
    {
        ClipName = "a_clip_x",
        TickCount = tickCount,
        Bones =
        [
            new ClipRestBone("b__ROOT__", -1, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1),
            new ClipRestBone("b__Spine__", 0, 0, 1, 0, 0, 0, 0, 1, 1, 1, 1),
        ],
        Tracks = tracks,
    };

    // Write refuses what Read refuses, so that a file from Write can always be read back. Each message names the bone.
    [Fact]
    public void Write_KeyAtOrAfterTheTickCount_Throws()
    {
        var animation = TwoBones(4, new ClipBoneTrack(1, [new ClipKey(0, 0, 1, 0, 0), new ClipKey(4, 0, 2, 0, 0)], null, null));
        using var stream = new MemoryStream();

        var act = () => BlenderExchange.Write(stream, animation);

        act.Should().Throw<InvalidDataException>().WithMessage("*b__Spine__*tick 4*4 ticks*");
        stream.Length.Should().Be(0, "nothing is written for an animation that is refused");
    }

    [Fact]
    public void Write_KeyTicksThatDoNotAscend_Throws()
    {
        var animation = TwoBones(4, new ClipBoneTrack(1, null, [new ClipKey(2, 0, 0, 0, 1), new ClipKey(2, 0, 0, 0, 1)], null));

        var act = () => BlenderExchange.Write(new MemoryStream(), animation);

        act.Should().Throw<InvalidDataException>().WithMessage("*rotation*b__Spine__*tick 2*");
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void Write_ValueThatIsNotFinite_ThrowsWithTheBone(float value)
    {
        var key = TwoBones(4, new ClipBoneTrack(1, null, null, [new ClipKey(1, 1, value, 1, 0)]));
        var rest = new ClipAnimation
        {
            Bones = [new ClipRestBone("b__ROOT__", -1, 0, value, 0, 0, 0, 0, 1, 1, 1, 1)],
        };

        var writeKey = () => BlenderExchange.Write(new MemoryStream(), key);
        var writeRest = () => BlenderExchange.Write(new MemoryStream(), rest);

        writeKey.Should().Throw<InvalidDataException>().WithMessage("*scale*b__Spine__*not a finite number*tick 1*");
        writeRest.Should().Throw<InvalidDataException>().WithMessage("*rest pose*b__ROOT__*not a finite number*");
    }

    // The bone names that Read or Blender refuse. Blender gives an empty name the name 'Bone' and cuts a name of more
    // than 63 bytes, and then the script does not find the bone that it made.
    [Theory]
    [InlineData("", "b", "*bone 0 has an empty name*")]
    [InlineData("a", "a", "*the bone name a is used twice*")]
    [InlineData("a", "0123456789012345678901234567890123456789012345678901234567890123", "*longer than 63 bytes*")]
    public void Write_BoneNameThatReadOrBlenderRefuses_Throws(string first, string second, string message)
    {
        var animation = new ClipAnimation
        {
            Bones =
            [
                new ClipRestBone(first, -1, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1),
                new ClipRestBone(second, 0, 0, 1, 0, 0, 0, 0, 1, 1, 1, 1),
            ],
        };
        using var stream = new MemoryStream();

        var act = () => BlenderExchange.Write(stream, animation);

        act.Should().Throw<InvalidDataException>().WithMessage(message);
        stream.Length.Should().Be(0);
    }

    [Fact]
    public void Write_BoneNameOf63Bytes_IsWrittenAndReadBack()
    {
        string name = new('n', BlenderExchange.MaxBoneNameBytes);
        var animation = new ClipAnimation { Bones = [new ClipRestBone(name, -1, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1)] };
        using var stream = new MemoryStream();

        BlenderExchange.Write(stream, animation);
        stream.Position = 0;

        BlenderExchange.Read(stream).Bones.Should().ContainSingle().Which.Name.Should().Be(name);
    }

    [Fact]
    public void Write_ParentCycle_Throws()
    {
        var animation = new ClipAnimation
        {
            Bones =
            [
                new ClipRestBone("a", 1, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1),
                new ClipRestBone("b", 0, 0, 1, 0, 0, 0, 0, 1, 1, 1, 1),
            ],
        };

        var act = () => BlenderExchange.Write(new MemoryStream(), animation);

        act.Should().Throw<InvalidDataException>().WithMessage("*cycle*");
    }

    [Fact]
    public void Write_TrackOfABoneThatIsNotThere_Throws()
    {
        var animation = TwoBones(4, new ClipBoneTrack(2, [new ClipKey(0, 0, 0, 0, 0)], null, null));

        var act = () => BlenderExchange.Write(new MemoryStream(), animation);

        act.Should().Throw<InvalidDataException>().WithMessage("*the bone 2*");
    }

    [Fact]
    public void WriteThenRead_RigAlone()
    {
        var animation = new ClipAnimation
        {
            Bones = [new ClipRestBone("b__ROOT__", -1, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1)],
        };
        using var stream = new MemoryStream();
        BlenderExchange.Write(stream, animation);
        stream.Position = 0;
        var back = BlenderExchange.Read(stream);

        back.ClipName.Should().BeNull();
        back.TickCount.Should().Be(0);
        back.Tracks.Should().BeEmpty();
        back.Bones.Should().Equal(animation.Bones);
    }

    [Fact]
    public void WriteThenRead_LeavesOutMissingChannels()
    {
        var animation = new ClipAnimation
        {
            TickCount = 2,
            Bones = [new ClipRestBone("b__ROOT__", -1, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1)],
            Tracks = [new ClipBoneTrack(0, null, [new ClipKey(0, 0, 0, 0, 1)], null)],
        };
        using var stream = new MemoryStream();
        BlenderExchange.Write(stream, animation);
        var text = Encoding.UTF8.GetString(stream.ToArray());
        text.Should().NotContain("\"s\":[[").And.NotContain("\"t\":[[");
        stream.Position = 0;
        var t = BlenderExchange.Read(stream).Tracks[0];
        t.Translation.Should().BeNull();
        t.Scale.Should().BeNull();
        t.Rotation.Should().HaveCount(1);
    }

    [Fact]
    public void Read_IgnoresUnknownProperties()
    {
        const string json = """
            {"format":"ts4tools-blender-exchange","version":1,"clipName":null,"tickCount":2,"tickLength":0.5,
             "curveKeyCounts":{"x":1},"armature":"Rig","action":"Act","extra":[1,2],
             "bones":[{"name":"b__ROOT__","parent":-1,"t":[0,0,0],"r":[0,0,0,1],"s":[1,1,1],"note":"n"}],
             "tracks":[{"bone":0,"r":[[1,0,0,0,1]],"other":true}]}
            """;
        var a = Read(json);
        a.Bones.Should().HaveCount(1);
        a.Tracks.Should().HaveCount(1);
        a.Tracks[0].Rotation![0].Tick.Should().Be(1);
    }

    [Fact]
    public void Read_AcceptsValidDocument() => Read(Doc()).Bones.Should().HaveCount(2);

    public static TheoryData<string, string> BadInputs()
    {
        static string Bone(string name, int parent) =>
            $$"""{"name":"{{name}}","parent":{{parent}},"t":[0,0,0],"r":[0,0,0,1],"s":[1,1,1]}""";
        static string Track(string body) => $"[{{{body}}}]";

        var data = new TheoryData<string, string>
        {
            { "not json", "{" },
            { "other format", Doc(format: "\"other\"") },
            { "no format", """{"version":1,"tickCount":0,"tickLength":0.5,"bones":[]}""" },
            { "other version", Doc(version: "2") },
            { "too many bones", Doc(bones: "[" + string.Join(",", Enumerable.Range(0, BlenderExchange.MaxBones + 1).Select(i => Bone("b" + i, -1))) + "]") },
            { "empty name", Doc(bones: $"[{Bone("", -1)}]") },
            { "repeated name", Doc(bones: $"[{Bone("a", -1)},{Bone("a", 0)}]") },
            { "parent too big", Doc(bones: $"[{Bone("a", -1)},{Bone("b", 2)}]") },
            { "parent below -1", Doc(bones: $"[{Bone("a", -2)}]") },
            { "own parent", Doc(bones: $"[{Bone("a", 0)}]") },
            { "cycle", Doc(bones: $"[{Bone("a", 1)},{Bone("b", 2)},{Bone("c", 1)}]") },
            { "negative tickCount", Doc(tickCount: "-1") },
            { "huge tickCount", Doc(tickCount: "65536") },
            { "fractional tickCount", Doc(tickCount: "1.5") },
            { "zero tickLength", Doc(tickLength: "0") },
            { "negative tickLength", Doc(tickLength: "-0.5") },
            { "huge tickLength", Doc(tickLength: "1e300") },
            { "track bone out of range", Doc(tracks: Track("\"bone\":2,\"r\":[[0,0,0,0,1]]")) },
            { "track bone negative", Doc(tracks: Track("\"bone\":-1,\"r\":[[0,0,0,0,1]]")) },
            { "track bone twice", Doc(tracks: "[{\"bone\":1,\"r\":[[0,0,0,0,1]]},{\"bone\":1,\"t\":[[0,0,0,0]]}]") },
            { "translation key too short", Doc(tracks: Track("\"bone\":1,\"t\":[[0,0,0]]")) },
            { "rotation key too short", Doc(tracks: Track("\"bone\":1,\"r\":[[0,0,0,0]]")) },
            { "scale key too long", Doc(tracks: Track("\"bone\":1,\"s\":[[0,1,1,1,1]]")) },
            { "empty key list", Doc(tracks: Track("\"bone\":1,\"r\":[]")) },
            { "fractional tick", Doc(tracks: Track("\"bone\":1,\"t\":[[0.5,0,0,0]]")) },
            { "negative tick", Doc(tracks: Track("\"bone\":1,\"t\":[[-1,0,0,0]]")) },
            { "tick at tickCount", Doc(tracks: Track("\"bone\":1,\"t\":[[4,0,0,0]]")) },
            { "tick repeated", Doc(tracks: Track("\"bone\":1,\"t\":[[1,0,0,0],[1,0,0,0]]")) },
            { "tick going back", Doc(tracks: Track("\"bone\":1,\"t\":[[2,0,0,0],[1,0,0,0]]")) },
            { "number too big for a float", Doc(tracks: Track("\"bone\":1,\"t\":[[0,1e300,0,0]]")) },
            { "bone value too big for a float", Doc(bones: """[{"name":"a","parent":-1,"t":[1e300,0,0],"r":[0,0,0,1],"s":[1,1,1]}]""") },
            { "key value is a string", Doc(tracks: Track("\"bone\":1,\"t\":[[0,\"x\",0,0]]")) },
            { "bone t too short", Doc(bones: """[{"name":"a","parent":-1,"t":[0,0],"r":[0,0,0,1],"s":[1,1,1]}]""") },
            { "bone r too short", Doc(bones: """[{"name":"a","parent":-1,"t":[0,0,0],"r":[0,0,1],"s":[1,1,1]}]""") },
            { "bone without s", Doc(bones: """[{"name":"a","parent":-1,"t":[0,0,0],"r":[0,0,0,1]}]""") },
            { "no bones", """{"format":"ts4tools-blender-exchange","version":1,"tickCount":0,"tickLength":0.5}""" },
        };
        return data;
    }

    [Theory]
    [MemberData(nameof(BadInputs))]
    public void Read_RefusesBadInput(string reason, string json)
    {
        _ = reason;
        var act = () => Read(json);
        act.Should().Throw<InvalidDataException>();
    }
}
