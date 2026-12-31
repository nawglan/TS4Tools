// Source: legacy_references/TS4MorphMaker/src/Form1.cs lines 290-357 (GetTS4Rig and SelectRig) and RIG.cs lines
// 297-353 (the rotations of the bones). Real game data: skips when the game is not installed (see
// docs/real-data-validation.md). It reads the game read-only.

using AwesomeAssertions;
using TS4Tools.Morphs.BoneDeltas;
using TS4Tools.Morphs.Rigs;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.CasPartResource;
using TS4Tools.Wrappers.Tests.RealData;
using Xunit;

namespace TS4Tools.Morphs.Tests.Rigs;

public class MorphRigsRealDataTests
{
    private static readonly AgeGenderFlags[] Ages =
    [
        AgeGenderFlags.Baby, AgeGenderFlags.Infant, AgeGenderFlags.Toddler, AgeGenderFlags.Child,
        AgeGenderFlags.Teen, AgeGenderFlags.YoungAdult, AgeGenderFlags.Adult, AgeGenderFlags.Elder,
    ];

    [Fact]
    public async Task EverySpeciesAndAge_GivesAGameRig_ThatLoads_AndThatTheBuilderReads()
    {
        Assert.SkipWhen(GameCopies.ClientPackages(RealDataCorpus.GameDir).Count == 0, "the game is not installed");

        var names = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var species in Enum.GetValues<Species>().Where(s => s != Species.Invalid))
        {
            foreach (var age in Ages)
                names.Add(MorphRigs.GetRigName(species, age));
        }
        foreach (var age in new[] { AgeGenderFlags.Teen, AgeGenderFlags.YoungAdult, AgeGenderFlags.Adult, AgeGenderFlags.Elder })
            names.Add(MorphRigs.GetRigName(Species.Human, age, werewolf: true));
        names.Should().HaveCount(13);

        foreach (var name in names)
        {
            var rig = await MorphRigs.FindAsync(name, RealDataCorpus.GameDir);

            rig.Should().NotBeNull($"the game holds {name}");
            rig!.Format.Should().Be(RigFormat.Clear);
            rig.Bones.Should().NotBeEmpty();
            // The claims of BoneDeltaBuilder.BoneHash and RigRotations: each bone stores the FNV-32 hash of its name
            // in lower case, each parent comes before its child, and no orientation is off unit length by more than
            // 1e-6, so the planned differences from legacy of RigRotations do not change a result for these rigs.
            for (int i = 0; i < rig.Bones.Count; i++)
            {
                var bone = rig.Bones[i];
                bone.Hash.Should().Be(BoneDeltaBuilder.BoneHash(bone.Name), $"{name} bone {bone.Name}");
                bone.ParentBoneIndex.Should().BeLessThan(i, $"{name} bone {bone.Name}");
                var o = bone.Orientation;
                double length2 = ((double)o.X * o.X) + ((double)o.Y * o.Y) + ((double)o.Z * o.Z) + ((double)o.W * o.W);
                bool empty = o.X == 0 && o.Y == 0 && o.Z == 0 && (o.W == 0 || o.W == 1);
                (empty || Math.Abs(length2 - 1d) <= 1e-6).Should().BeTrue($"{name} bone {bone.Name}");
            }

            // Every bone of the rig, global and back.
            var edit = new BoneEdit { OffsetX = 0.01, OffsetY = -0.02, OffsetZ = 0.03, RotationX = 5, RotationY = -10, RotationZ = 15 };
            foreach (var bone in rig.Bones)
            {
                var adjustment = BoneDeltaBuilder.ToAdjustment(edit with { BoneHash = bone.Hash }, BoneAngleUnit.Degrees,
                    BoneSpace.Global, rig);
                var back = BoneDeltaBuilder.ToEdit(adjustment, BoneAngleUnit.Degrees, BoneSpace.Global, rig);
                back.OffsetX.Should().BeApproximately(0.01, 1e-5, $"{name} bone {bone.Name}");
                back.OffsetZ.Should().BeApproximately(0.03, 1e-5, $"{name} bone {bone.Name}");
                back.RotationY.Should().BeApproximately(-10, 1e-3, $"{name} bone {bone.Name}");
            }
        }
    }
}
