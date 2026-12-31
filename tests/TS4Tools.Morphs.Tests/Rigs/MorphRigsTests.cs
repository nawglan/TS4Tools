// Source: legacy_references/TS4MorphMaker/src/Form1.cs lines 290-357 (GetTS4Rig and SelectRig). The game names of the
// rigs come from the comparison in the comment of src/TS4Tools.Morphs/Rigs/MorphRigs.cs; the instances of auRig and
// cuRig are the ones that the game stores (Data/Client/ClientFullBuild0.package of December 2026).

using AwesomeAssertions;
using TS4Tools.Morphs.Rigs;
using TS4Tools.Morphs.Tests.Meshes;
using TS4Tools.Package;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.Morphs.Tests.Rigs;

public sealed class MorphRigsTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "ts4tools-rigs-" + Guid.NewGuid().ToString("N"));

    public MorphRigsTests() => Directory.CreateDirectory(_temp);

    public void Dispose()
    {
        try { Directory.Delete(_temp, true); } catch (IOException) { }
    }

    [Theory]
    // SelectRig, Form1.cs lines 350-356: infant, toddler, child, else the adult rig (a baby too).
    [InlineData(Species.Human, AgeGenderFlags.Infant, "iuRig")]
    [InlineData(Species.Human, AgeGenderFlags.Toddler, "puRig")]
    [InlineData(Species.Human, AgeGenderFlags.Child, "cuRig")]
    [InlineData(Species.Human, AgeGenderFlags.Teen, "auRig")]
    [InlineData(Species.Human, AgeGenderFlags.YoungAdult, "auRig")]
    [InlineData(Species.Human, AgeGenderFlags.Adult, "auRig")]
    [InlineData(Species.Human, AgeGenderFlags.Elder, "auRig")]
    [InlineData(Species.Human, AgeGenderFlags.Baby, "auRig")]
    // Lines 330-349: the child rig, else the adult rig; a small dog child takes the dog child rig.
    [InlineData(Species.Cat, AgeGenderFlags.Child, "ccRig")]
    [InlineData(Species.Cat, AgeGenderFlags.Adult, "acRig")]
    [InlineData(Species.Cat, AgeGenderFlags.Elder, "acRig")]
    [InlineData(Species.Dog, AgeGenderFlags.Child, "cdRig")]
    [InlineData(Species.Dog, AgeGenderFlags.Adult, "adRig")]
    [InlineData(Species.SmallDog, AgeGenderFlags.Child, "cdRig")]
    [InlineData(Species.SmallDog, AgeGenderFlags.Adult, "alRig")]
    [InlineData(Species.Horse, AgeGenderFlags.Child, "chRig")]
    [InlineData(Species.Horse, AgeGenderFlags.Adult, "ahRig")]
    // MorphMaker ships S4_AdultFox_RIG.grannyrig with no species for it.
    [InlineData(Species.Fox, AgeGenderFlags.Adult, "axRig")]
    [InlineData(Species.Fox, AgeGenderFlags.Child, "axRig")]
    public void GetRigName_GivesTheRigOfMorphMaker(Species species, AgeGenderFlags age, string rig)
    {
        MorphRigs.GetRigName(species, age).Should().Be(rig);
        MorphRigs.GetRigName(species, age | AgeGenderFlags.Female).Should().Be(rig);
        MorphRigs.GetRigName(species, age | AgeGenderFlags.Male | AgeGenderFlags.Female).Should().Be(rig);
    }

    [Theory]
    [InlineData(AgeGenderFlags.Teen)]
    [InlineData(AgeGenderFlags.YoungAdult)]
    [InlineData(AgeGenderFlags.Adult)]
    [InlineData(AgeGenderFlags.Elder)]
    public void GetRigName_Werewolf_GivesTheWerewolfRig(AgeGenderFlags age)
    {
        // GetTS4Rig, Form1.cs lines 299-302.
        MorphRigs.GetRigName(Species.Human, age | AgeGenderFlags.Male, werewolf: true).Should().Be("suRig");
    }

    [Fact]
    public void GetRigName_RefusesWhatHasNoRig()
    {
        ((Action)(() => MorphRigs.GetRigName(Species.Invalid, AgeGenderFlags.Adult)))
            .Should().Throw<ArgumentOutOfRangeException>().Which.ParamName.Should().Be("species");
        ((Action)(() => MorphRigs.GetRigName((Species)7, AgeGenderFlags.Adult)))
            .Should().Throw<ArgumentOutOfRangeException>().Which.ParamName.Should().Be("species");
        ((Action)(() => MorphRigs.GetRigName(Species.Human, (AgeGenderFlags)0x100)))
            .Should().Throw<ArgumentOutOfRangeException>().Which.ParamName.Should().Be("ageGender");
        ((Action)(() => MorphRigs.GetRigName(Species.Human, AgeGenderFlags.Female)))
            .Should().Throw<ArgumentException>().WithMessage("0x00002000 must have exactly one age flag*");
        ((Action)(() => MorphRigs.GetRigName(Species.Human, AgeGenderFlags.Adult | AgeGenderFlags.Elder)))
            .Should().Throw<ArgumentException>().WithMessage("0x00000060 must have exactly one age flag*");
        ((Action)(() => MorphRigs.GetRigName(Species.Dog, AgeGenderFlags.Adult, werewolf: true)))
            .Should().Throw<ArgumentException>().WithMessage("Only a human can be a werewolf.*");
        ((Action)(() => MorphRigs.GetRigName(Species.Human, AgeGenderFlags.Child, werewolf: true)))
            .Should().Throw<ArgumentException>().WithMessage("A werewolf is a teen*");
    }

    [Fact]
    public void GetRigKey_IsTheKeyThatTheGameStores()
    {
        MorphRigs.GetRigKey("auRig").Should().Be(new ResourceKey(0x8EAF13DE, 0, 0xD057FCC534C1BCBBUL));
        MorphRigs.GetRigKey("cuRig").Should().Be(new ResourceKey(0x8EAF13DE, 0, 0x2183C4B327C38FC9UL));
        MorphRigs.GetRigKey("AURIG").Should().Be(MorphRigs.GetRigKey("auRig"));
        ((Action)(() => MorphRigs.GetRigKey(" "))).Should().Throw<ArgumentException>();
    }

    private static byte[] RigData(string boneName)
    {
        var rig = new RigResource(MorphRigs.GetRigKey("auRig"), ReadOnlyMemory<byte>.Empty);
        rig.AddBone(TestRig.Bone(boneName, -1));
        return rig.Data.ToArray();
    }

    private async Task WritePackageAsync(string relative, params (ResourceKey Key, byte[] Data)[] resources)
    {
        var path = Path.Combine(_temp, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var package = DbpfPackage.CreateNew();
        foreach (var (key, data) in resources)
            package.AddResource(key, data);
        await package.SaveAsAsync(path);
    }

    [Fact]
    public async Task FindAsync_TakesTheCopyOfTheDeltaBuild_AndSkipsAFileThatIsNoPackage()
    {
        var key = MorphRigs.GetRigKey("auRig");
        await WritePackageAsync(Path.Combine("Data", "Client", "ClientFullBuild0.package"), (key, RigData("b__Full__")));
        await WritePackageAsync(Path.Combine("Data", "Client", "ClientDeltaBuild0.package"), (key, RigData("b__Delta__")));
        // '-' sorts before '0', so this file is opened first among the delta builds.
        var bad = Path.Combine(_temp, "Data", "Client", "ClientDeltaBuild-bad.package");
        await File.WriteAllBytesAsync(bad, [1, 2, 3]);
        var skipped = new List<string>();

        var rig = await MorphRigs.FindAsync(Species.Human, AgeGenderFlags.Adult, gameFolder: _temp,
            onUnreadable: (file, _) => skipped.Add(file));

        rig.Should().NotBeNull();
        rig!.Key.Should().Be(key);
        rig.Bones.Should().ContainSingle().Which.Name.Should().Be("b__Delta__");
        skipped.Should().Equal(bad);
    }

    [Fact]
    public async Task FindAsync_GivesNull_WhenNoPackageHoldsTheRig()
    {
        await WritePackageAsync(Path.Combine("Data", "Client", "ClientFullBuild0.package"),
            (MorphRigs.GetRigKey("cuRig"), RigData("b__Child__")));

        (await MorphRigs.FindAsync("auRig", _temp)).Should().BeNull();
        (await MorphRigs.FindAsync("cuRig", _temp))!.Bones[0].Name.Should().Be("b__Child__");
    }

    [Fact]
    public async Task FindAsync_RefusesAFolderThatDoesNotExist()
    {
        var act = () => MorphRigs.FindAsync("auRig", Path.Combine(_temp, "missing"));

        await act.Should().ThrowAsync<DirectoryNotFoundException>();
    }

    [Fact]
    public async Task FindAsync_DoesNotChangeTheGameFolder()
    {
        await WritePackageAsync(Path.Combine("Data", "Client", "ClientFullBuild0.package"),
            (MorphRigs.GetRigKey("auRig"), RigData("b__Full__")));
        var file = Path.Combine(_temp, "Data", "Client", "ClientFullBuild0.package");
        var before = await File.ReadAllBytesAsync(file);
        var time = File.GetLastWriteTimeUtc(file);

        _ = await MorphRigs.FindAsync("auRig", _temp);

        (await File.ReadAllBytesAsync(file)).Should().Equal(before);
        File.GetLastWriteTimeUtc(file).Should().Be(time);
        Directory.GetFiles(_temp, "*", SearchOption.AllDirectories).Should().ContainSingle();
    }
}
