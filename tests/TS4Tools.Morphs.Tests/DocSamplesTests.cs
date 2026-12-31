// Source: no legacy counterpart. These tests run the samples of "Morph builders (deformer map, blend geometry, bone
// delta)" in docs/agent-guide.md. The code between "// Sample N" and "// end sample" is the code of the guide. The
// guide uses args[0] and the other arguments of a script, and these tests use the variables with the same names.
// The meshes are made up and written in a temporary folder. The tests never read the game or a Mods folder.

using AwesomeAssertions;
using TS4Tools.Morphs.BlendGeometry;
using TS4Tools.Morphs.BoneDeltas;
using TS4Tools.Morphs.Building;
using TS4Tools.Morphs.Deformers;
using TS4Tools.Morphs.Meshes;
using TS4Tools.Morphs.Rigs;
using TS4Tools.Morphs.Tests.Deformers;
using TS4Tools.Package;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.CasPartResource;
using TS4Tools.Wrappers.Hashing;
using TS4Tools.Wrappers.MeshChunks;
using TS4Tools.Wrappers.Tests.RealData;
using Xunit;

namespace TS4Tools.Morphs.Tests;

/// <summary>The samples of the morph builders in docs/agent-guide.md (Samples 24 to 26).</summary>
public class DocSamplesTests
{
    private static string NewFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "ts4tools-morph-doc-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static void WriteObj(ObjMesh mesh, string path)
    {
        using var file = File.Create(path);
        ObjWriter.Write(mesh, file);
    }

    private static async Task<string> EmptyPackageAsync(string folder)
    {
        var path = Path.Combine(folder, "mymod.package");
        using var package = DbpfPackage.CreateNew();
        await using var file = File.Create(path);
        await package.SaveToStreamAsync(file);
        return path;
    }

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "TS4Tools.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("TS4Tools.sln was not found above the test folder.");
    }

    private static List<string> TrimBlankEnds(List<string> lines)
    {
        while (lines.Count > 0 && lines[0].Length == 0)
            lines.RemoveAt(0);
        while (lines.Count > 0 && lines[^1].Length == 0)
            lines.RemoveAt(lines.Count - 1);
        return lines;
    }

    /// <summary>
    /// The guide holds a copy of each sample, made by hand. This test compares the two texts, so that a change of
    /// one copy alone fails. The guide has the lines of a script that the test has no use for (the projects, the
    /// usings and the usage comment), and the test has the indentation of its method.
    /// </summary>
    [Theory]
    [InlineData(24)]
    [InlineData(25)]
    [InlineData(26)]
    public void TheSampleOfTheGuide_IsTheCodeThatTheTestRuns(int number)
    {
        string root = RepositoryRoot();
        string[] guide = File.ReadAllLines(Path.Combine(root, "docs", "agent-guide.md"));
        string[] test = File.ReadAllLines(Path.Combine(root, "tests", "TS4Tools.Morphs.Tests", "DocSamplesTests.cs"));
        string heading = string.Create(CultureInfo.InvariantCulture, $"**Sample {number}:");
        string marker = string.Create(CultureInfo.InvariantCulture, $"// Sample {number}:");

        int at = Array.FindIndex(guide, line => line.StartsWith(heading, StringComparison.Ordinal));
        at.Should().BeGreaterThanOrEqualTo(0, "the guide has the sample");
        int open = Array.FindIndex(guide, at, line => line == "```csharp");
        int close = Array.FindIndex(guide, open + 1, line => line == "```");
        var inGuide = TrimBlankEnds(guide[(open + 1)..close]
            .Where(line => !line.StartsWith("#:project ", StringComparison.Ordinal)
                && !(line.StartsWith("using TS4Tools", StringComparison.Ordinal) && line.EndsWith(';') && line.IndexOf(' ', 6) < 0)
                && !line.StartsWith("// usage:", StringComparison.Ordinal))
            .ToList());

        int first = Array.FindIndex(test, line => line.TrimStart().StartsWith(marker, StringComparison.Ordinal));
        first.Should().BeGreaterThanOrEqualTo(0, "the test has the sample");
        int last = Array.FindIndex(test, first, line => line.Trim() == "// end sample");
        int indent = test[first].Length - test[first].TrimStart().Length;
        var inTest = TrimBlankEnds(test[(first + 1)..last]
            .Select(line => line.Length >= indent ? line[indent..] : line.TrimStart())
            .ToList());

        inGuide.Should().NotBeEmpty();
        inGuide.Should().Equal(inTest);
    }

    [Fact]
    public async Task Sample_BlendGeometryFromTwoObjFiles()
    {
        var folder = NewFolder();
        try
        {
            var baseMesh = DeformerTestMesh.Grid(12, 12, seed: 5, uFrom: 0f);
            for (uint i = 0; i < baseMesh.Positions.Count; i++)
                baseMesh.VertexIds.Add(i);
            var morphMesh = DeformerTestMesh.Morph(baseMesh);
            WriteObj(baseMesh, Path.Combine(folder, "base.obj"));
            WriteObj(morphMesh, Path.Combine(folder, "morph.obj"));
            string[] args = [Path.Combine(folder, "base.obj"), Path.Combine(folder, "morph.obj"),
                await EmptyPackageAsync(folder), "mymod_longneck"];

            // Sample 24: build a blend geometry from two OBJ files and add it to a copy of a package
            await using var baseFile = File.OpenRead(args[0]);
            await using var morphFile = File.OpenRead(args[1]);
            MorphMesh baseMorphMesh = MorphMeshImporter.FromObj(ObjReader.Read(baseFile));
            MorphMesh morphedMesh = MorphMeshImporter.FromObj(ObjReader.Read(morphFile));

            var options = new BlendGeometryBuildOptions(args[3]) { MirrorRightToLeft = false };
            BlendGeometryResource bgeo = await BlendGeometryBuilder.BuildAsync(baseMorphMesh, morphedMesh, options);

            await using (var package = await DbpfPackage.OpenAsync(args[2], readWrite: true))
            {
                package.AddResource(bgeo.Key, bgeo);
                await package.SaveAsync();
            }
            Console.WriteLine($"Added {bgeo.Key}");
            // end sample

            bgeo.Key.ResourceType.Should().Be(BlendGeometryResource.TypeId);
            bgeo.Key.Instance.Should().Be(FnvHash.Fnv64Lower("mymod_longneck") | 0x8000000000000000UL);
            await using var again = await DbpfPackage.OpenAsync(args[2]);
            again.ResourceCount.Should().Be(1);
            var stored = await again.GetResourceDataAsync(again.Find(bgeo.Key)!);
            stored.ToArray().Should().Equal(bgeo.Data.ToArray());
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task Sample_DeformerMapsWithProgressAndCancellation()
    {
        var folder = NewFolder();
        try
        {
            var baseMesh = DeformerTestMesh.Grid(40, 40, seed: 9);
            WriteObj(baseMesh, Path.Combine(folder, "base.obj"));
            WriteObj(DeformerTestMesh.Morph(baseMesh), Path.Combine(folder, "morph.obj"));
            string[] args = [Path.Combine(folder, "base.obj"), Path.Combine(folder, "morph.obj"),
                await EmptyPackageAsync(folder)];

            // Sample 25: build the shape map and the normals map with progress and a cancellation token
            static ObjMesh ReadObj(string path)
            {
                using var file = File.OpenRead(path);
                return ObjReader.Read(file);
            }

            var options = new DeformerMapBuildOptions
            {
                SkinBase = ReadObj(args[0]),
                SkinMorph = ReadObj(args[1]),
                Species = Species.Human,
                AgeGender = AgeGenderFlags.Adult | AgeGenderFlags.Female,
                Physique = Physiques.Average,
                Size = DeformerMapSize.Draft,
                Compress = true,
                ShapeKey = new ResourceKey(DeformerMapResource.TypeId, 0, FnvHash.Fnv64Lower("mymod_longneck_shape")),
                NormalsKey = new ResourceKey(DeformerMapResource.TypeId, 0, FnvHash.Fnv64Lower("mymod_longneck_normals")),
            };

            // A Progress<T> runs the callback on the thread that made it when that thread has a synchronization context (a
            // user interface). In a console program it uses the thread pool, and two lines can then print out of order.
            var progress = new Progress<MorphBuildProgress>(p => Console.WriteLine($"{p.Stage}: step {p.Step} of {p.Total}"));
            using var cancel = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            DeformerMapBuildResult maps = await DeformerMapBuilder.BuildAsync(options, progress, cancel.Token);

            await using (var package = await DbpfPackage.OpenAsync(args[2], readWrite: true))
            {
                package.AddResource(options.ShapeKey, maps.Shape);
                package.AddResource(options.NormalsKey, maps.Normals);
                await package.SaveAsync();
            }
            // end sample

            maps.Shape.ScanLines.Should().Contain(l => l.IsCompressed, "the sample sets Compress");
            maps.Shape.Species.Should().Be(Species.Human);
            await using var again = await DbpfPackage.OpenAsync(args[2]);
            again.ResourceCount.Should().Be(2);

            // The same build with a progress that this test records: the last report is the total.
            var recorded = new Recorder();
            await DeformerMapBuilder.BuildAsync(options, recorded);
            recorded.Reports[^1].Step.Should().Be(recorded.Reports[^1].Total);
            recorded.Reports[^1].Stage.Should().Be(MorphBuildStage.Compressing);

            // A token that is cancelled stops the build.
            using var cancelled = new CancellationTokenSource();
            await cancelled.CancelAsync();
            var act = () => DeformerMapBuilder.BuildAsync(options, null, cancelled.Token);
            await act.Should().ThrowAsync<OperationCanceledException>();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private sealed class Recorder : IProgress<MorphBuildProgress>
    {
        public List<MorphBuildProgress> Reports { get; } = [];

        public void Report(MorphBuildProgress value) => Reports.Add(value);
    }

    [Fact]
    public async Task Sample_BoneEditToBond()
    {
        var folder = NewFolder();
        try
        {
            // The rig comes from the game: the test skips when the game is not installed.
            Assert.SkipWhen(GameCopies.ClientPackages(RealDataCorpus.GameDir).Count == 0, "the game is not installed");
            string[] args = [await EmptyPackageAsync(folder), RealDataCorpus.GameDir];

            // Sample 26: change a BoneEdit to an adjustment in global space and build a BOND
            RigResource rig = await MorphRigs.FindAsync(Species.Human, AgeGenderFlags.Adult, gameFolder: args[1])
                ?? throw new InvalidOperationException("The game has no rig for an adult human.");
            var edit = new BoneEdit
            {
                BoneHash = BoneDeltaBuilder.BoneHash("b__Head__"),
                OffsetY = 0.02,
                ScaleX = 0.1,
                RotationX = 5,
            };
            SlotAdjustment adjustment = BoneDeltaBuilder.ToAdjustment(edit, BoneAngleUnit.Degrees, BoneSpace.Global, rig);
            RcolResource bond = BoneDeltaBuilder.Build("mymod_longneck", [adjustment]);

            // The way back: the values that MorphMaker shows for the adjustment (the angles are in degrees).
            BoneEdit shown = BoneDeltaBuilder.ToEdit(adjustment, BoneAngleUnit.Degrees, BoneSpace.Global, rig);

            await using (var package = await DbpfPackage.OpenAsync(args[0], readWrite: true))
            {
                package.AddResource(bond.Key, bond);
                await package.SaveAsync();
            }
            Console.WriteLine($"Added {bond.Key}, rotation about X: {shown.RotationX:F3} degrees");
            // end sample

            bond.Key.Instance.Should().Be(BoneDeltaBuilder.InstanceOf("mymod_longneck"));
            ((BondBlock)bond.Chunks[0].Block).Adjustments.Should().ContainSingle();
            shown.BoneHash.Should().Be(edit.BoneHash);
            shown.RotationX.Should().BeApproximately(5, 0.01);
            shown.OffsetY.Should().BeApproximately(0.02, 1e-5);
            await using var again = await DbpfPackage.OpenAsync(args[0]);
            again.ResourceCount.Should().Be(1);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
