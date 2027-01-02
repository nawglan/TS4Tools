// Source: legacy_references/TS4MorphMaker/src/MakeDMAP.cs lines 246-310 (the input checks of DMapGo_button_Click),
// 312-320 and 390-431 (the progress bar, the compression and the two maps that the caller saves) and 438-560
// (MakeMap: the size of the map, the deltas of the skin-tight and robe meshes, the columns and rows with data, the
// robe channel and the two maps).
//
// Planned differences from legacy:
// - MorphMaker runs MakeMap in a BackgroundWorker and reports to a progress bar and message boxes. The builder runs
//   on the thread pool, reports MorphBuildProgress to the IProgress of the caller, takes a CancellationToken and throws
//   a MorphBuildException for input that gives no map (see BuildAsync).
// - The checks of the robe meshes and of both delta meshes (OBJ.DeltaOBJ) run before the skin-tight sampling, so that
//   such an error comes at once and not after the longest step. MorphMaker checks the faces of the robe meshes only
//   after the skin-tight sampling (MakeDMAP.cs lines 497-521).
// - Morph meshes that do not differ from their base meshes in the area of the map: MorphMaker writes maps with
//   MinCol = width, MaxCol = 0, MaxRow = 0xFFFFFFFF and no scan lines (MakeMap with no column found, and the flip in
//   DMAP.cs lines 246-252 wraps around), which no reader can take as a map with data. The builder refuses such input.
// - Speed: the fast sampler (see DeformerMapSampler.cs).
// - The defects of MorphMaker that the port found are fixed: the byte of a pixel and the robe of a line
//   (DeformerMapEncoder.cs), the normal delta of a corner and the faces at the seam (DeltaMesh.cs), the order of two
//   reference points at the same distance (DeformerMapSampler.cs) and the size rule of a compressed line
//   (DeformerMapResource.Compression.cs). Only the fix of the pixel byte changes the bytes of the golden samples, so
//   only that rule has the internal DeformerMapRules.MorphMaker, for the golden tests: they compare the rest of the
//   builder with the original code byte for byte.
// - Another number of groups: MorphMaker does not compare the groups of the meshes (DeltaOBJ reads the faces of all
//   groups as one list, MakeDMAP.cs and OBJ.cs lines 440-443), and neither does the builder, because it reads no group
//   of the morph mesh: a morph that a 3D program exported as one object (the morph of issue #410 has one group, its base
//   two) gives the same map. A message about another number of vertices or faces says when the group counts differ too.

using TS4Tools.Morphs.Building;
using TS4Tools.Morphs.Meshes;
using TS4Tools.Wrappers.CasPartResource;

namespace TS4Tools.Morphs.Deformers;

/// <summary>The two deformer maps that <see cref="DeformerMapBuilder.BuildAsync"/> makes.</summary>
/// <param name="Shape">The map of the position deltas (<see cref="ShapeOrNormals.Shape"/>).</param>
/// <param name="Normals">The map of the normal deltas (<see cref="ShapeOrNormals.Normals"/>).</param>
public sealed record DeformerMapBuildResult(DeformerMapResource Shape, DeformerMapResource Normals);

/// <summary>Which rule gives the byte of a pixel (see DeformerMapEncoder.Quantize).</summary>
internal enum DeformerMapRules
{
    /// <summary>The byte nearest to the delta. <see cref="DeformerMapBuilder.BuildAsync"/> uses it.</summary>
    Fixed,

    /// <summary>
    /// The byte of MorphMaker, 1 to 2 steps off: for the golden tests only, which compare the rest of the builder with
    /// the original code byte for byte. The other fixes of the builder give the same bytes for the golden samples.
    /// </summary>
    MorphMaker,
}

/// <summary>
/// Makes the two deformer maps (DMAP, a shape map and a normals map) of a CAS morph from a base mesh and a morph mesh,
/// as TS4 MorphMaker's "Create DMap" does.
/// </summary>
public static class DeformerMapBuilder
{
    /// <summary>The species of a deformer map, in the order of the form of MorphMaker. The check of the options and the
    /// command line of <c>ts4tools morph dmap</c> (help, <c>--species</c> words, error text) both use this list.</summary>
    // Source: legacy_references/TS4MorphMaker/src/MakeDMAP.cs lines 331-336 (the species that the form gives: Human,
    // Dog, Cat, Horse and LittleDog, which this library calls SmallDog), and Form1.Designer.cs lines 835-883 for the
    // order (the buttons from top to bottom: Human, Dog, Cat, LittleDog, Horse).
    internal static readonly Species[] MapSpecies = [Species.Human, Species.Dog, Species.Cat, Species.SmallDog, Species.Horse];

    /// <summary>
    /// Makes the shape map and the normals map of version 7, as TS4 MorphMaker makes them, with the defects of
    /// MorphMaker that the port found fixed (see the remarks).
    /// </summary>
    /// <param name="options">The meshes and the values of the maps.</param>
    /// <param name="progress">
    /// Gets the progress, with MorphMaker's step numbers: steps 1 and 2 for the setup, 3 to 12 for the skin-tight mesh, 13 to
    /// 22 for the robe meshes when there are any, then one step for the maps and one for the compression. The total is
    /// 13 without robe meshes and 23 with them, one more with <see cref="DeformerMapBuildOptions.Compress"/>: 14 or
    /// 24, the maximum of MorphMaker's progress bar, which it reaches only with compression. The builder calls
    /// <see cref="IProgress{T}.Report"/> from one thread at a time, with the steps in increasing order, and the last
    /// step is the total.
    /// </param>
    /// <param name="cancellationToken">Stops the build with an <see cref="OperationCanceledException"/>.</param>
    /// <returns>The two maps. Their <see cref="Resources.TypedResource.Data"/> is the bytes of the files.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/>, its skin-tight base mesh or its skin-tight
    /// morph mesh is null. This check and the checks of the next two exceptions run before the task starts.</exception>
    /// <exception cref="ArgumentException">The shape map and the normals map have the same key, or a mesh holds a
    /// group that is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The species, the ages and genders, the physique or the size is not a value that the builder takes (see
    /// <see cref="DeformerMapBuildOptions"/>).
    /// </exception>
    /// <exception cref="MorphBuildException">
    /// This exception comes through the task. The meshes give no map: only one robe mesh is given; a morph mesh has no normals; a base mesh and its morph mesh
    /// have another number of vertices or faces (the message gives both counts, and the group counts when they differ
    /// too), or other faces with another number of normals; a face corner of a base mesh has no texture coordinate or
    /// normal, or one of a morph mesh names no normal; the difference of a position or of a normal between a base
    /// mesh and its morph mesh is not a finite number, or gives a delta of the map that is larger than half of the largest float; or the morph meshes do not differ from the base meshes in the
    /// area of the map.
    /// </exception>
    /// <remarks>
    /// <para>Planned differences from TS4 MorphMaker, each a defect of MorphMaker that gives a map with other values than
    /// the meshes:</para>
    /// <list type="bullet">
    /// <item>The byte of a pixel is the byte whose value is nearest to the delta (MorphMaker's bytes read back 1 to 2
    /// steps of the range off). No delta stays 0x80, as in the maps of the game.</item>
    /// <item>The normal delta of a base normal comes from the morph corner of the same face and position, not from the
    /// morph normal of the same index (MorphMaker mixes the index spaces when the morph has other normal indices).</item>
    /// <item>A face corner at most half a pixel left of the seam (texture coordinate U 0.5) counts as a corner on the
    /// seam, so that the faces at the centre line of a body keep their deltas (MorphMaker drops them, issue #410).</item>
    /// <item>A difference between a base mesh and its morph mesh that is not a finite number, or that gives a delta of
    /// the map larger than half of the largest float (about 1.7e38), is refused (MorphMaker writes a map with an infinite range, of which no byte decodes
    /// to a number).</item>
    /// <item>Of two reference points of a pixel at the same distance the first one counts, the line of a robe is
    /// compared in the columns that the map stores only, and a compressed line replaces a line only when it is
    /// smaller.</item>
    /// </list>
    /// </remarks>
    public static Task<DeformerMapBuildResult> BuildAsync(
        DeformerMapBuildOptions options, IProgress<MorphBuildProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        CheckOptions(options);
        return Task.Run(() => Build(options, progress, DeformerMapSamplerMode.Fast, cancellationToken), cancellationToken);
    }

    /// <summary>The build on the calling thread, with the sampler and the rules that a test chooses.</summary>
    internal static DeformerMapBuildResult Build(
        DeformerMapBuildOptions options, IProgress<MorphBuildProgress>? progress, DeformerMapSamplerMode mode,
        CancellationToken ct, DeformerMapRules rules = DeformerMapRules.Fixed)
    {
        CheckOptions(options);
        bool gotRobe = options.RobeBase is not null || options.RobeMorph is not null;
        int total = (gotRobe ? 23 : 13) + (options.Compress ? 1 : 0);
        int step = 1;
        progress?.Report(new MorphBuildProgress(step, total, MorphBuildStage.SettingUp));

        // MorphMaker's progress numbers (ReportProgress) each move its bar one step: 1 is the setup, 2 to 11 the
        // skin-tight mesh, 12 to 21 the robe meshes and 22 the maps (MakeDMAP.cs lines 390-396).
        void Report(int legacyProgress)
        {
            var stage = legacyProgress switch
            {
                1 => MorphBuildStage.SettingUp,
                < 12 => MorphBuildStage.Skintight,
                < 22 => MorphBuildStage.Robe,
                _ => MorphBuildStage.Creating,
            };
            // MorphMaker looks for a cancel after some of its steps only (lines 544, 569 and 608). The builder looks
            // before each step too, so that no step comes after a cancel.
            ct.ThrowIfCancellationRequested();
            step++;
            progress?.Report(new MorphBuildProgress(step, total, stage));
        }

        // Source: MakeDMAP.cs lines 248-310 (the checks of the caller) and OBJ.cs lines 442-477 (DeltaOBJ).
        if (gotRobe && (options.RobeBase is null || options.RobeMorph is null))
            throw Fail($"A robe morph needs both a robe base mesh and a robe morph mesh: give both, or neither.");
        CheckPair(options.SkinBase, options.SkinMorph, "skin-tight");
        if (gotRobe)
            CheckPair(options.RobeBase!, options.RobeMorph!, "robe");

        Report(1);

        // Source: MakeDMAP.cs lines 445-482. The size of the map.
        bool small = options.Size == DeformerMapSize.Draft;
        float workWidth = small ? 256 : 512;
        float workHeight = options.Species == Species.Human ? workWidth * 2 : workWidth;

        var deltaSkin = DeltaMesh.Create(options.SkinBase, options.SkinMorph, "skin-tight");
        var deltaRobe = gotRobe ? DeltaMesh.Create(options.RobeBase!, options.RobeMorph!, "robe") : null;

        uint minCol = (uint)workWidth;
        uint maxCol = 0;
        uint minRow = (uint)workHeight;
        uint maxRow = 0;
        DeformerMapSampler.GetDeltas(
            deltaSkin.ChangedPointTextureCoordinates(), deltaSkin.TrianglesUV1(workWidth, workHeight), workWidth,
            workHeight, options.IgnoreNormals, mode, 2, Report, ct, out var deltasSkin, out var normalsSkin);
        FindData(deltasSkin, ref minCol, ref maxCol, ref minRow, ref maxRow);

        Vector3[][]? deltasRobe = null;
        Vector3[][]? normalsRobe = null;
        RobeChannel robe;
        if (deltaRobe is not null)
        {
            DeformerMapSampler.GetDeltas(
                deltaRobe.ChangedPointTextureCoordinates(), deltaRobe.TrianglesUV1(workWidth, workHeight), workWidth,
                workHeight, options.IgnoreNormals, mode, 12, Report, ct, out deltasRobe, out normalsRobe);
            FindData(deltasRobe, ref minCol, ref maxCol, ref minRow, ref maxRow);
            robe = RobeChannel.Present;
        }
        else
        {
            robe = options.RobeIsCopyOfSkin ? RobeChannel.IsCopy : RobeChannel.Dropped;
        }

        ct.ThrowIfCancellationRequested();
        if (minCol > maxCol)
            throw Fail($"The morph {(gotRobe ? "meshes give" : "mesh gives")} no pixel of the map (texture coordinate U from 0.5 to 1) a position delta of 0.00005 or more, so the maps would hold no data.");
        Report(22);

        var shape = DeformerMapEncoder.Encode(options.ShapeKey, options.Species, options.AgeGender, options.Physique,
            robe, ShapeOrNormals.Shape, minCol, maxCol, minRow, maxRow, deltasSkin, deltasRobe, rules);
        var normals = DeformerMapEncoder.Encode(options.NormalsKey, options.Species, options.AgeGender,
            options.Physique, robe, ShapeOrNormals.Normals, minCol, maxCol, minRow, maxRow, normalsSkin, normalsRobe, rules);

        if (options.Compress)
        {
            // Source: MakeDMAP.cs lines 416-422
            ct.ThrowIfCancellationRequested();
            step++;
            progress?.Report(new MorphBuildProgress(step, total, MorphBuildStage.Compressing));
            shape.Compress();
            normals.Compress();
        }

        return new DeformerMapBuildResult(shape, normals);
    }

    // Source: MakeDMAP.cs lines 499-511 and 523-535: the columns and rows of the pixels whose position delta is not
    // zero (with the tolerance of MorphMaker's Vector3 "!=").
    private static void FindData(Vector3[][] deltas, ref uint minCol, ref uint maxCol, ref uint minRow, ref uint maxRow)
    {
        for (uint h = 0; h < deltas.Length; h++)
        {
            for (uint w = 0; w < deltas[h].Length; w++)
            {
                if (!DeltaMesh.IsAlmostZero(deltas[h][w]))
                {
                    if (w < minCol) minCol = w;
                    if (w > maxCol) maxCol = w;
                    if (h < minRow) minRow = h;
                    if (h > maxRow) maxRow = h;
                }
            }
        }
    }

    // Source: MakeDMAP.cs lines 277-286 and 300-309
    private static void CheckPair(ObjMesh baseMesh, ObjMesh morphMesh, string what)
    {
        if (!morphMesh.HasNormals)
            throw Fail($"The {what} morph mesh has no normals. Export it with normals.");
        if (baseMesh.Positions.Count != morphMesh.Positions.Count)
            throw Fail($"The base and morph {what} meshes have another number of vertices: {baseMesh.Positions.Count} and {morphMesh.Positions.Count}.{DeltaMesh.GroupHint(baseMesh, morphMesh)}");
    }

    // No legacy equivalent: MorphMaker reads its meshes from files. A mesh that a caller builds can hold a null group,
    // and the builder names it, as BoneDeltaBuilder.Build names a null adjustment.
    private static void CheckGroups(ObjMesh? mesh, string what)
    {
        if (mesh is null)
            return;
        for (int g = 0; g < mesh.Groups.Count; g++)
        {
            if (mesh.Groups[g] is null)
                throw MessageText.ArgumentError($"Group {g + 1} of the {what} mesh is null.", "options");
        }
    }

    private static void CheckOptions(DeformerMapBuildOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(options.SkinBase, nameof(options));
        ArgumentNullException.ThrowIfNull(options.SkinMorph, nameof(options));
        CheckGroups(options.SkinBase, "skin-tight base");
        CheckGroups(options.SkinMorph, "skin-tight morph");
        CheckGroups(options.RobeBase, "robe base");
        CheckGroups(options.RobeMorph, "robe morph");

        // No legacy equivalent: MorphMaker saves each map as a file with no key. Two resources with one key in a
        // package show as one in the game.
        if (options.ShapeKey == options.NormalsKey)
        {
            var key = options.ShapeKey;
            throw MessageText.ArgumentError(
                $"The shape map and the normals map have the same key {key.ResourceType:X8}:{key.ResourceGroup:X8}:{key.Instance:X16}. Give ShapeKey and NormalsKey different instances.",
                nameof(options));
        }

        // The values of MorphMaker's form (MakeDMAP.cs lines 331-364).
        if (Array.IndexOf(MapSpecies, options.Species) < 0)
            throw new ArgumentOutOfRangeException(nameof(options),
                MessageText.Format($"The species {(uint)options.Species} is not {string.Join(", ", MapSpecies[..^1])} or {MapSpecies[^1]}, the species of TS4 MorphMaker."));
        const AgeGenderFlags known = AgeGenderFlags.Baby | AgeGenderFlags.Toddler | AgeGenderFlags.Child
            | AgeGenderFlags.Teen | AgeGenderFlags.YoungAdult | AgeGenderFlags.Adult | AgeGenderFlags.Elder
            | AgeGenderFlags.Infant | AgeGenderFlags.Male | AgeGenderFlags.Female;
        if ((options.AgeGender & ~known) != 0)
            throw new ArgumentOutOfRangeException(nameof(options),
                MessageText.Format($"The ages and genders 0x{(uint)options.AgeGender:X8} hold a flag that AgeGenderFlags does not name."));
        if (options.Physique is > Physiques.Ignore and not Physiques.Average)
            throw new ArgumentOutOfRangeException(nameof(options),
                MessageText.Format($"The physique {(byte)options.Physique} is not 0 to 9 or 100 (Average), the physiques of TS4 MorphMaker."));
        if (options.Size is not (DeformerMapSize.Draft or DeformerMapSize.Final))
            throw new ArgumentOutOfRangeException(nameof(options),
                MessageText.Format($"The size {(int)options.Size} is not Draft or Final."));
    }

    private static MorphBuildException Fail(ref InvariantText message) => new(message.ToStringAndClear());
}
