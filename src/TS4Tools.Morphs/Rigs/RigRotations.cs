// Source: legacy_references/TS4MorphMaker/src/RIG.cs lines 297-303 (Bone.MorphRotation: the global rotation of the
// parent bone, the identity for a bone with no parent) and lines 336-353 (Bone.CalculateTransforms: the local rotation
// is the orientation, the identity for an empty one, and globalRotation is the global rotation of the parent times the
// local rotation, or the local rotation for a bone with no parent).
//
// Planned differences from legacy:
// - The local rotation of an orientation that is not of unit length is divided by its length, where MorphMaker calls
//   Quaternion.Balance (RIG.cs line 340), which gives no unit quaternion (see MorphQuaternion). No bone of the 13 rigs
//   of MorphRigs in the game of December 2026 is off unit length by more than 1e-6, so this gives the same result for
//   them. GeomMeshExporter.EulerOf makes the same choice.
// - MorphMaker computes the global rotations once, in the order of the bones, when it reads the rig (RIG.cs lines
//   176-179). A bone whose parent comes after it then takes the global rotation of a parent that is not computed
//   yet, which is (0, 0, 0, 0), and so do all bones below it. This class computes the rotation of each parent first.
//   No bone of the 13 rigs of MorphRigs in the game has a parent after it, so this gives the same result for them.
// - A chain of parents that comes back to a bone, and a bone whose parent index is past the last bone, give an
//   ArgumentException here. MorphMaker gives the first the (0, 0, 0, 0) rotation of the case above, and throws an
//   IndexOutOfRangeException for the second (RIG.cs line 301). A parent of a parent that is past the last bone is a
//   bone with no parent in MorphMaker (RIG.cs line 344), and here too.
// - An orientation that is not finite gives an ArgumentException. MorphMaker computes with it.

using TS4Tools.Morphs.Geometry;
using TS4Tools.Morphs.Meshes;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.MeshChunks;

namespace TS4Tools.Morphs.Rigs;

/// <summary>The rotations of the bones of a rig that the morph code uses, as TS4 MorphMaker computes them.</summary>
internal static class RigRotations
{
    /// <summary>
    /// The local rotation of an orientation: the identity for (0, 0, 0, 0) and (0, 0, 0, 1), the orientation divided
    /// by its length when the square of the length is off 1 by more than 1e-6, else the orientation.
    /// </summary>
    // Source: RIG.cs lines 338-340
    internal static MorphQuaternion LocalRotation(MeshVector4 orientation)
    {
        var q = new MorphQuaternion(orientation.X, orientation.Y, orientation.Z, orientation.W);
        if (q.IsEmpty)
            return MorphQuaternion.Identity;
        return q.IsNormalized ? q : q.Normalize();
    }

    /// <summary>
    /// The rotation that MorphMaker calls the morph rotation of a bone: the global rotation of its parent, or the
    /// identity for a bone with no parent (a negative parent index).
    /// </summary>
    /// <param name="rig">The rig.</param>
    /// <param name="boneIndex">The index of the bone in <see cref="RigResource.Bones"/>.</param>
    /// <exception cref="ArgumentException">The parent index of the bone is past the last bone, a chain of parents
    /// comes back to a bone, or an orientation of the chain is not finite.</exception>
    internal static MorphQuaternion MorphRotation(RigResource rig, int boneIndex)
    {
        var bones = rig.Bones;
        int parent = bones[boneIndex].ParentBoneIndex;
        if (parent < 0)
            return MorphQuaternion.Identity;
        if (parent >= bones.Count)
        {
            string count = MessageText.Count(bones.Count, "bone", "bones");
            throw MessageText.ArgumentError(
                $"The {BoneText(boneIndex, bones[boneIndex])} has the parent bone index {parent}, and the rig has {count}.",
                nameof(rig));
        }
        return GlobalRotation(rig, parent);
    }

    // Source: RIG.cs lines 344-353: the global rotation is the product of the local rotations from the root down. A
    // parent index that is negative or past the last bone ends the chain.
    private static MorphQuaternion GlobalRotation(RigResource rig, int boneIndex)
    {
        var bones = rig.Bones;
        var chain = new List<int>();
        var seen = new HashSet<int>();
        int index = boneIndex;
        while (index >= 0 && index < bones.Count)
        {
            if (!seen.Add(index))
            {
                throw MessageText.ArgumentError(
                    $"The chain of parents of {BoneText(boneIndex, bones[boneIndex])} comes back to {BoneText(index, bones[index])}.",
                    nameof(rig));
            }
            chain.Add(index);
            index = bones[index].ParentBoneIndex;
        }

        var global = MorphQuaternion.Identity;
        for (int i = chain.Count - 1; i >= 0; i--)
        {
            var bone = bones[chain[i]];
            var o = bone.Orientation;
            if (!float.IsFinite(o.X) || !float.IsFinite(o.Y) || !float.IsFinite(o.Z) || !float.IsFinite(o.W))
                throw MessageText.ArgumentError($"The {BoneText(chain[i], bone)} has an orientation that is not finite.", nameof(rig));
            var local = LocalRotation(o);
            // The root of the chain has no parent: its global rotation is its local rotation (RIG.cs line 352).
            global = i == chain.Count - 1 ? local : global * local;
        }
        return global;
    }

    /// <summary>A rig bone for a message: <c>rig bone 3 ('b__Pelvis__')</c>, the number counted from 1.</summary>
    private static string BoneText(int index, RigBone bone) =>
        MessageText.Format($"rig bone {index + 1} ('{MessageText.Quote(bone.Name)}')");
}
