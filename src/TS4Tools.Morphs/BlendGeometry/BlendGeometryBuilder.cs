// Source: legacy_references/TS4MorphMaker/src/MakeBGEO.cs lines 130-338 (BGEOgo_button_Click and SortableBlend), with
// BGEO.cs lines 126-196 and 286-337 (the blend map and its writer), lines 234-284 (LOD) and lines 348-402 (Vector,
// as BlendVector.TryFromDelta in TS4Tools.Wrappers); GEOM.cs lines 265-270 (hasVertexIDs), 372-398 (minVertexID and
// maxVertexID), 625-635 (getVertexID, getPosition, getNormal), 2068-2071 (vertexIDsearch) and 3661-3666 (CompareTo);
// Geometry.cs lines 83-90, 118-152 and 507-511 (Vector3: the arithmetic of 32-bit floats, and the equality with a
// tolerance of 0.00005); FNV.cs lines 77-88 (FNV64, which FnvHash.Fnv64Lower gives: FNV-1 of the ASCII bytes of the
// lower-case name).
//
// MorphMaker builds the blend geometry of a base mesh and a morph mesh that it reads into GEOM objects. TS4Tools reads
// them into a MorphMesh (MorphMeshImporter, which gives the vertices in the order of the GEOM of MorphMaker), so
// every index of this file is an index of a vertex of the GEOM of MorphMaker.
//
// What the builder does, in the order of MakeBGEO.cs:
// - Lines 183-203 ("Blender weirdness", OBJ only): when the morph mesh has one group more than the base mesh and its
//   first group has no vertex, that group is dropped. Then, when the vertex counts of the groups of the morph mesh do
//   not fall (some group has fewer vertices than the next one), the groups are sorted by their vertex count, most
//   first. MorphMesh holds no file name, so the builder takes a mesh with no texture coordinate on any vertex as an
//   OBJ mesh (the MS3D import gives each vertex one).
// - Lines 215-229: the two meshes need the same number of groups, and each pair of groups the same number of vertices.
// - Lines 230-312: each group becomes one of the four LODs. The blend map has one entry for each vertex ID from the
//   lowest ID of the base group to the highest, in ID order; an ID that no vertex has gives an entry with no flag.
//   For each vertex of the base group (in vertex order, not ID order) the builder looks for the vertex of the morph
//   group with the same ID (the vertex with the same index when the IDs agree there, else the first vertex that has
//   the ID; a base vertex that has no partner is left out), takes the difference of the positions and of the normals
//   (float subtraction), and counts a difference as no change when it is below 0.00005 on each axis. A position delta
//   is stored first, then a normal delta, each as a BlendVector. The entry of the vertex gets the flags and the
//   difference between the index of its first vector and the index of the vector before it (the vector index of the
//   LOD before, plus the number of vectors of that LOD at the start of each LOD).
// - Lines 315-319: the key is type 0x067CAA11, group 0 and the instance FNV-64(name) | 0x8000000000000000; the
//   resource is ContexData version 3 with that key as its only public key, BGEO version 0x600 and four LODs. A
//   LOD that no group fills is written as (0, 0, 0) (BGEO.cs lines 184, 267-272).
//
// Mirror (lines 254-277): a base vertex with X < 0 takes, as the morph position and normal, those of the LAST vertex
// of the base group whose position is the mirror of its own (X with the other sign, each axis within 0.00005; the
// comparison is Vector3.==, not an exact comparison); the X of both gets the other sign. The scan has no break, so the
// last match wins. The builder finds the matches through the positions sorted by X instead of a scan of every vertex
// for each vertex, which gives the same matches (a test compares both).
//
// Planned differences from legacy (the reasons are in the comments of the code):
// - Each input that makes MorphMaker crash or write a damaged file gives a MorphBuildException: no group, more than 4
//   groups (lods[4] throws), an empty group (minVertexID reads vertID[0]), a base mesh with no vertex IDs
//   (getVertexID reads an empty array), a mirror vertex with no partner in the morph group or a morph mesh with no
//   vertex IDs when the mirror finds a match (getPosition(-1), vertID[m]), vertex IDs that do not fit an int or
//   span more than MaxIdSpan entries, a vector component outside -4.096 to 4.0959 (MorphMaker wraps it in silence;
//   NaN and values beyond int throw), and an index offset outside -8192 to 8191 (MorphMaker cuts it to 14 bits in
//   silence, BGEO.cs line 334). A morph mesh with no group is refused too; with MS3D MorphMaker would write a
//   blend geometry that holds no vertex.
// - The groups of an OBJ morph mesh are sorted with a stable sort (OrderByDescending); MorphMaker uses List.Sort,
//   which is not stable for 3 groups or more than 16, so groups of one size can change places there (see the same
//   difference in MorphMeshImporter).
// - The name is refused when it is empty or only white space; MorphMaker refuses when string.Compare(name, " ") is
//   not above 0 in the culture of the system, which is not the same for control characters.
// - The mirror and the vertex IDs of the morph mesh use a dictionary (the first index of each ID) in place of
//   Array.IndexOf, and sorted X values in place of the scan: the same results in less time.
// - A MorphBuildProgress report and the CancellationToken in place of the wait label and the form thread.
// - MorphMaker saves the file itself (WriteBgeoFile); the builder returns the resource, and the caller writes it.
// - The check "the morphed mesh does not have normals" (lines 176-179) is made by the OBJ import, which refuses a
//   face corner with no normal.

using TS4Tools.Wrappers.CasPartResource;
using TS4Tools.Wrappers.Hashing;
using TS4Tools.Morphs.Building;
using TS4Tools.Morphs.Meshes;

namespace TS4Tools.Morphs.BlendGeometry;

/// <summary>Builds the blend geometry (BGEO) of a morph from a base mesh and a morph mesh, as TS4 MorphMaker does.</summary>
public static class BlendGeometryBuilder
{
    /// <summary>The number of LOD entries of the resource: one for each group at most, and always 4 in the file.</summary>
    public const int LodCount = 4;

    /// <summary>
    /// The most entries of one blend map LOD: the highest vertex ID of a group minus the lowest, plus 1. A group of a
    /// game mesh has far fewer.
    /// </summary>
    public static int MaxIdSpan => 1 << 20;

    // Source: legacy_references/TS4MorphMaker/src/Geometry.cs lines 507-511 (AlmostEquals).
    private const float Epsilon = 0.00005f;

    // Source: legacy_references/TS4MorphMaker/src/BGEO.cs lines 326-337: 14 bits of signed offset in a blend map entry.
    private const int MinOffset = -8192;
    private const int MaxOffset = 8191;

    /// <summary>Builds the blend geometry.</summary>
    /// <param name="baseMesh">The base mesh: the groups in LOD order, each vertex with its vertex ID.</param>
    /// <param name="morphMesh">The morphed mesh, with the same groups and vertices.</param>
    /// <param name="options">The name of the morph or the key, and the options.</param>
    /// <param name="progress">Receives the progress, or null.</param>
    /// <param name="cancellationToken">Cancels the build.</param>
    /// <returns>The blend geometry, with the key of the options (<see cref="BlendGeometryBuildOptions.Key"/>), else the
    /// key 0x067CAA11, group 0 and the instance of the name.</returns>
    /// <exception cref="ArgumentNullException">A mesh or the options is null, or the options have neither a key nor a
    /// morph name.</exception>
    /// <exception cref="ArgumentException">The morph name is empty, only white space, or has a char outside printable
    /// ASCII, the key of the options is not of the blend geometry type, or a mesh holds a group or a vertex that is
    /// null. The checks run before the task starts.</exception>
    /// <exception cref="MorphBuildException">The input gives no blend geometry (see the remarks).</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    /// <remarks>
    /// The input is refused when: the meshes have another number of groups (the message gives both
    /// counts and says that the morph mesh must hold each LOD group of the base mesh), none, or more than 4
    /// (after the fix of the groups of an OBJ morph mesh); a pair of groups has another number of vertices; a base group
    /// has no vertex; the base mesh has no vertex IDs; the IDs of a group do not fit an int or span more than
    /// <see cref="MaxIdSpan"/>; a vector component is outside -4.096 to 4.0959 or is not a number; an index offset of the
    /// blend map is outside -8192 to 8191; or with <see cref="BlendGeometryBuildOptions.MirrorRightToLeft"/> a vertex has
    /// a mirror vertex that has no partner in the morph group, or the morph mesh has no vertex IDs.
    /// </remarks>
    public static Task<BlendGeometryResource> BuildAsync(
        MorphMesh baseMesh,
        MorphMesh morphMesh,
        BlendGeometryBuildOptions options,
        IProgress<MorphBuildProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(baseMesh);
        ArgumentNullException.ThrowIfNull(morphMesh);
        ArgumentNullException.ThrowIfNull(options);
        if (options.Key is { } key)
        {
            if (key.ResourceType != BlendGeometryResource.TypeId)
                throw MessageText.ArgumentError(
                    $"The key has the type 0x{key.ResourceType:X8}, and a blend geometry has the type 0x{BlendGeometryResource.TypeId:X8}.",
                    nameof(options));
        }
        else
        {
            ArgumentNullException.ThrowIfNull(options.MorphName);
        }
        CheckItems(baseMesh, "base", nameof(baseMesh));
        CheckItems(morphMesh, "morph", nameof(morphMesh));
        // Source: MakeBGEO.cs lines 137-141. The name gives the blend geometry its instance (MorphNames gives the
        // planned difference from legacy).
        if (options.Key is null)
            MorphNames.Check(options.MorphName!, "a blend geometry", nameof(options));
        return Task.Run(() => Build(baseMesh, morphMesh, options, progress, cancellationToken), cancellationToken);
    }

    // No legacy equivalent: MorphMaker reads its meshes from files. A mesh that a caller builds can hold a null item,
    // and the builder names it, as BoneDeltaBuilder.Build names a null adjustment.
    private static void CheckItems(MorphMesh mesh, string what, string paramName)
    {
        for (int g = 0; g < mesh.Groups.Count; g++)
        {
            var group = mesh.Groups[g];
            if (group is null)
                throw MessageText.ArgumentError($"Group {g + 1} of the {what} mesh is null.", paramName);
            for (int v = 0; v < group.Vertices.Count; v++)
            {
                if (group.Vertices[v] is null)
                    throw MessageText.ArgumentError($"Vertex {v + 1} of {MessageText.Group(g + 1, group.Name)} of the {what} mesh is null.", paramName);
            }
        }
    }

    private static BlendGeometryResource Build(
        MorphMesh baseMesh, MorphMesh morphMesh, BlendGeometryBuildOptions options,
        IProgress<MorphBuildProgress>? progress, CancellationToken ct)
    {
        var baseGroups = baseMesh.Groups;
        var morphGroups = SortedMorphGroups(baseMesh, morphMesh);

        // Source: MakeBGEO.cs lines 215-221. Planned difference from legacy: the release of MorphMaker has no check
        // here and fails with an IndexOutOfRangeException, and the check of the later commit (6893e519) does not give
        // the counts. The message gives both counts and says what the morph mesh must hold. The count is the one of the
        // file: the fix of the groups drops an empty first group only when it makes the counts equal.
        if (baseGroups.Count != morphGroups.Count)
            throw Error($"the base mesh has {MessageText.Count(baseGroups.Count, "group", "groups")} and the morph mesh has {MessageText.Count(morphGroups.Count, "group", "groups")}; the morph mesh must hold each LOD group of the base mesh, with the same number of groups, so export all of its LODs");
        if (baseGroups.Count == 0)
            throw Error($"the meshes have no group");
        if (baseGroups.Count > LodCount)
            throw Error($"the meshes have {MessageText.Count(baseGroups.Count, "group", "groups")}, and a blend geometry holds {LodCount} LODs at most");

        int total = baseGroups.Count + 1;
        progress?.Report(new MorphBuildProgress(0, total, MorphBuildStage.SettingUp));

        var state = new BuildState();
        for (int i = 0; i < baseGroups.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            BuildGroup(state, i, baseMesh, baseGroups[i], morphMesh, morphGroups[i], options, ct);
            progress?.Report(new MorphBuildProgress(i + 1, total, MorphBuildStage.Creating));
        }

        // Source: BGEO.cs lines 184 and 267-272: a LOD that no group fills is written as (0, 0, 0).
        while (state.Lods.Count < LodCount)
            state.Lods.Add(new BlendGeometryLod(0, 0, 0));

        // Source: MakeBGEO.cs lines 315-319 and FNV.cs lines 77-88. The size of the object that MakeBGEO.cs line 315
        // computes is the size of the body that BlendGeometryResource writes.
        // A key of the options is taken as it is (BlendGeometryBuildOptions gives the planned difference from legacy).
        var key = options.Key ?? new ResourceKey(BlendGeometryResource.TypeId, 0,
            FnvHash.Fnv64Lower(options.MorphName!) | 0x8000000000000000UL);
        var resource = new BlendGeometryResource(key, ReadOnlyMemory<byte>.Empty);
        resource.Lods.AddRange(state.Lods);
        resource.BlendMap.AddRange(state.BlendMap);
        resource.Vectors.AddRange(state.Vectors);
        progress?.Report(new MorphBuildProgress(total, total, MorphBuildStage.Creating));
        return resource;
    }

    /// <summary>The groups of the morph mesh after the two fixes of MakeBGEO.cs lines 183-203 (OBJ meshes only).</summary>
    // Source: MakeBGEO.cs lines 183-203.
    private static List<MorphMeshGroup> SortedMorphGroups(MorphMesh baseMesh, MorphMesh morphMesh)
    {
        var groups = new List<MorphMeshGroup>(morphMesh.Groups);
        if (!IsObjMesh(baseMesh) || !IsObjMesh(morphMesh))
            return groups;

        // MorphMaker reads morphGeom[0] here, which throws for a mesh with no group; the check of the count then
        // gives the message.
        if (groups.Count > 0 && groups[0].Vertices.Count == 0 && groups.Count == baseMesh.Groups.Count + 1)
            groups.RemoveAt(0);

        bool sort = false;
        for (int i = 0; i < groups.Count - 1; i++)
        {
            if (groups[i].Vertices.Count < groups[i + 1].Vertices.Count)
            {
                sort = true;
                break;
            }
        }

        // Planned difference from legacy: MakeBGEO.cs line 201 uses List.Sort (GEOM.CompareTo, more vertices first),
        // which is not stable for 3 groups or more than 16. A stable sort keeps the order of groups of one size.
        return sort ? [.. groups.OrderByDescending(g => g.Vertices.Count)] : groups;
    }

    /// <summary>True when no vertex has a texture coordinate: the OBJ import gives none, the MS3D import gives each one.</summary>
    private static bool IsObjMesh(MorphMesh mesh) =>
        mesh.Groups.All(g => g.Vertices.All(v => v.TextureCoordinate is null));

    // Source: MakeBGEO.cs lines 230-312.
    private static void BuildGroup(
        BuildState state, int groupIndex, MorphMesh baseMesh, MorphMeshGroup baseGroup, MorphMesh morphMesh,
        MorphMeshGroup morphGroup, BlendGeometryBuildOptions options, CancellationToken ct)
    {
        var vectors = state.Vectors;
        int number = groupIndex + 1;
        int count = baseGroup.Vertices.Count;
        if (count != morphGroup.Vertices.Count)
            throw Error($"{MessageText.Group(number, baseGroup.Name)} of the base mesh has {MessageText.Count(count, "vertex", "vertices")} and {MessageText.Group(number, morphGroup.Name)} of the morph mesh has {MessageText.Count(morphGroup.Vertices.Count, "vertex", "vertices")}; the two groups of one LOD must have the same number of vertices");

        // MorphMaker reads vertID[0] in minVertexID (GEOM.cs lines 372-382), which throws for no vertex and for a
        // GEOM with no vertex ID (GEOMsFromOBJ gives it an empty array, line 1162).
        if (count == 0)
            throw Error($"{MessageText.Group(number, baseGroup.Name)} of the base mesh has no vertex");
        if (!baseMesh.HasVertexIds)
            throw Error($"the base mesh has no vertex IDs; give them with the vertex ID tool, because the blend map is in the order of the vertex IDs");
        uint[] baseIds = IdsOf(baseGroup, number, "base");
        uint[]? morphIds = morphMesh.HasVertexIds ? IdsOf(morphGroup, number, "morph") : null;

        // Source: GEOM.cs lines 372-398: (int) casts of the lowest and highest ID.
        uint minId = baseIds.Min();
        uint maxId = baseIds.Max();
        if (maxId > int.MaxValue)
            throw Error($"{MessageText.Group(number, baseGroup.Name)} of the base mesh has the vertex ID {maxId}, which is above {int.MaxValue}");
        long span = (long)maxId - minId + 1;
        if (span > MaxIdSpan)
            throw Error($"the vertex IDs of {MessageText.Group(number, baseGroup.Name)} of the base mesh go from {minId} to {maxId}, which are {span} entries; the most is {MaxIdSpan}");
        int startVert = (int)minId;
        int numberVerts = (int)span;

        // Source: GEOM.cs lines 2068-2071 (Array.IndexOf: the first index of an ID).
        Dictionary<uint, int>? morphIndexOf = null;
        if (morphIds is not null)
        {
            morphIndexOf = new Dictionary<uint, int>(count);
            for (int k = 0; k < count; k++)
                morphIndexOf.TryAdd(morphIds[k], k);
        }

        var flags = new byte[numberVerts];
        var vectorIndexes = new int[numberVerts];
        int numberVectors = 0;
        var mirrorIndex = options.MirrorRightToLeft ? new MirrorIndex(baseGroup) : null;
        var matches = new List<int>();

        for (int j = 0; j < count; j++)
        {
            ct.ThrowIfCancellationRequested();
            uint id = baseIds[j];
            int ind = j;
            if (morphIds is not null && id != morphIds[j])
                ind = morphIndexOf!.GetValueOrDefault(id, -1);
            if (ind < 0)
                continue;

            Vector3 basePos = baseGroup.Vertices[j].Position;
            Vector3 baseNorm = baseGroup.Vertices[j].Normal;
            Vector3 morphPos = morphGroup.Vertices[ind].Position;
            Vector3 morphNorm = morphGroup.Vertices[ind].Normal;

            if (mirrorIndex is not null && basePos.X < 0)
            {
                // The last vertex that matches wins (no break in MakeBGEO.cs lines 258-276). Each match must have a
                // partner: MorphMaker reads getPosition(-1) for none, and the IDs of a morph mesh that has none.
                mirrorIndex.Find(new Vector3(-basePos.X, basePos.Y, basePos.Z), matches);
                int last = -1;
                foreach (int m in matches)
                {
                    if (morphIds is null)
                        throw Error($"the vertex {j + 1} of {MessageText.Group(number, baseGroup.Name)} has a mirror vertex, and the mirror needs vertex IDs in the morph mesh to pair the vertices");
                    int ind2 = baseIds[m] == morphIds[m] ? m : morphIndexOf!.GetValueOrDefault(baseIds[m], -1);
                    if (ind2 < 0)
                        throw Error($"the vertex {m + 1} of {MessageText.Group(number, baseGroup.Name)}, the mirror of the vertex {j + 1}, has the vertex ID {baseIds[m]}, which the morph mesh does not have");
                    last = Math.Max(last, m);
                }

                if (last >= 0)
                {
                    int ind2 = baseIds[last] == morphIds![last] ? last : morphIndexOf!.GetValueOrDefault(baseIds[last], -1);
                    var p = morphGroup.Vertices[ind2].Position;
                    var n = morphGroup.Vertices[ind2].Normal;
                    morphPos = new Vector3(-p.X, p.Y, p.Z);
                    morphNorm = new Vector3(-n.X, n.Y, n.Z);
                }
            }

            // Source: Geometry.cs lines 131-142 (the subtraction of 32-bit floats) and 144-152, 176-179 (!= with a tolerance).
            var deltaPos = morphPos - basePos;
            var deltaNorm = morphNorm - baseNorm;
            bool hasPos = !IsZero(deltaPos);
            bool hasNorm = !options.IgnoreNormals && !IsZero(deltaNorm);
            int vectorIndex = vectors.Count;
            if (hasPos)
            {
                vectors.Add(Vector(deltaPos, "position", j, number, baseGroup.Name));
                numberVectors++;
            }

            if (hasNorm)
            {
                vectors.Add(Vector(deltaNorm, "normal", j, number, baseGroup.Name));
                numberVectors++;
            }

            if (hasPos || hasNorm)
            {
                // A later vertex with the same ID replaces the entry, as in MorphMaker; its vectors stay in the list.
                flags[id - minId] = (byte)((hasPos ? 1 : 0) | (hasNorm ? 2 : 0));
                vectorIndexes[id - minId] = vectorIndex;
            }
        }

        state.Lods.Add(new BlendGeometryLod(minId, (uint)numberVerts, (uint)numberVectors));
        int lastIndex = state.LastIndex + state.PreviousVectorCount;
        for (int j = 0; j < numberVerts; j++)
        {
            if (flags[j] != 0)
            {
                int offset = vectorIndexes[j] - lastIndex;
                if (offset < MinOffset || offset > MaxOffset)
                    throw Error($"the vector index of the vertex ID {(uint)(startVert + j)} of {MessageText.Group(number, baseGroup.Name)} is {offset} away from the one before, and a blend map entry holds -8192 to 8191; give the vertices of the group an order that follows their IDs");
                state.BlendMap.Add(new BlendMapEntry(unchecked((ushort)((offset << 2) + flags[j]))));
                lastIndex = vectorIndexes[j];
            }
            else
            {
                state.BlendMap.Add(new BlendMapEntry(0));
            }
        }

        state.LastIndex = lastIndex;
        state.PreviousVectorCount = numberVectors;
    }

    /// <summary>What the groups give to the resource, and the two counters that run from one group to the next.</summary>
    private sealed class BuildState
    {
        public List<BlendGeometryLod> Lods { get; } = new(LodCount);

        public List<BlendMapEntry> BlendMap { get; } = [];

        public List<BlendVector> Vectors { get; } = [];

        /// <summary>The number of vectors of the LOD before (previousNumberVectors).</summary>
        public int PreviousVectorCount { get; set; }

        /// <summary>The index of the vector of the last entry with a flag, over all LODs so far (lastIndex).</summary>
        public int LastIndex { get; set; }
    }

    private static uint[] IdsOf(MorphMeshGroup group, int number, string which)
    {
        var ids = new uint[group.Vertices.Count];
        for (int k = 0; k < ids.Length; k++)
            ids[k] = group.Vertices[k].VertexId
                ?? throw Error($"the vertex {k + 1} of {MessageText.Group(number, group.Name)} of the {which} mesh has no vertex ID");
        return ids;
    }

    private static BlendVector Vector(Vector3 delta, string what, int vertex, int number, string groupName)
    {
        // Planned difference from legacy: see BlendVector.TryFromDelta.
        if (!BlendVector.TryFromDelta(delta.X, delta.Y, delta.Z, out var v))
            throw Error($"the {what} delta of the vertex {vertex + 1} of {MessageText.Group(number, groupName)} is ({delta.X}, {delta.Y}, {delta.Z}), and a blend geometry holds -4.096 to 4.0959 on each axis");
        return v;
    }

    // Source: Geometry.cs lines 144-152 and 507-511: AlmostEquals(d, 0) on each axis.
    private static bool IsZero(Vector3 d) =>
        MathF.Abs(d.X - 0f) < Epsilon && MathF.Abs(d.Y - 0f) < Epsilon && MathF.Abs(d.Z - 0f) < Epsilon;

    private static MorphBuildException Error(ref InvariantText message) => new(message.ToStringAndClear());

    /// <summary>The vertices of a group by their X, to find the vertices at a position within the tolerance.</summary>
    internal sealed class MirrorIndex
    {
        private readonly MorphMeshGroup _group;
        private readonly double[] _sortedX;
        private readonly int[] _order;

        public MirrorIndex(MorphMeshGroup group)
        {
            _group = group;
            // A NaN never matches (MathF.Abs(NaN) < e is false), so it is left out.
            _order = [.. Enumerable.Range(0, group.Vertices.Count)
                .Where(k => !float.IsNaN(group.Vertices[k].Position.X))
                .OrderBy(k => group.Vertices[k].Position.X)];
            _sortedX = [.. _order.Select(k => (double)group.Vertices[k].Position.X)];
        }

        /// <summary>
        /// Puts the index of every vertex whose position equals the point on each axis within 0.00005 into
        /// <paramref name="matches"/>, as <c>Vector3.==</c> of MorphMaker does (in no order).
        /// </summary>
        public void Find(Vector3 point, List<int> matches)
        {
            matches.Clear();
            // A difference of 0.00005 or more in the real numbers is that or more after the float subtraction too (the
            // rounding is monotone and 0.00005f is a float), so only vertices within 0.00005 on X can match. The
            // window is twice as wide, and the exact test decides.
            double low = point.X - 2.0 * Epsilon;
            int lo = 0, hi = _sortedX.Length;
            while (lo < hi)
            {
                int mid = (lo + hi) >>> 1;
                if (_sortedX[mid] < low)
                    lo = mid + 1;
                else
                    hi = mid;
            }

            double high = point.X + 2.0 * Epsilon;
            for (int k = lo; k < _order.Length && _sortedX[k] <= high; k++)
            {
                var p = _group.Vertices[_order[k]].Position;
                if (MathF.Abs(point.X - p.X) < Epsilon && MathF.Abs(point.Y - p.Y) < Epsilon && MathF.Abs(point.Z - p.Z) < Epsilon)
                    matches.Add(_order[k]);
            }
        }
    }
}
