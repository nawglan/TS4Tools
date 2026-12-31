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

using TS4Tools.Morphs.Building;
using TS4Tools.Morphs.Meshes;
using TS4Tools.Wrappers.CasPartResource;

namespace TS4Tools.Morphs.Deformers;

/// <summary>The two deformer maps that <see cref="DeformerMapBuilder.BuildAsync"/> makes.</summary>
/// <param name="Shape">The map of the position deltas (<see cref="ShapeOrNormals.Shape"/>).</param>
/// <param name="Normals">The map of the normal deltas (<see cref="ShapeOrNormals.Normals"/>).</param>
public sealed record DeformerMapBuildResult(DeformerMapResource Shape, DeformerMapResource Normals);

/// <summary>
/// Makes the two deformer maps (DMAP, a shape map and a normals map) of a CAS morph from a base mesh and a morph mesh,
/// as TS4 MorphMaker's "Create DMap" does.
/// </summary>
public static class DeformerMapBuilder
{
    /// <summary>
    /// Makes the shape map and the normals map of version 7, as TS4 MorphMaker makes them.
    /// </summary>
    /// <param name="options">The meshes and the values of the maps.</param>
    /// <param name="progress">
    /// Gets the progress, with MorphMaker's step numbers: step 1 at the start, 2 to 12 for the skin-tight mesh, 13 to
    /// 22 for the robe meshes when there are any, then one step for the maps and one for the compression. The total is
    /// 13 without robe meshes and 23 with them, one more with <see cref="DeformerMapBuildOptions.Compress"/>: 14 or
    /// 24, the maximum of MorphMaker's progress bar, which it reaches only with compression. The builder calls
    /// <see cref="IProgress{T}.Report"/> from one thread at a time, with the steps in increasing order, and the last
    /// step is the total.
    /// </param>
    /// <param name="cancellationToken">Stops the build with an <see cref="OperationCanceledException"/>.</param>
    /// <returns>The two maps. Their <see cref="Resources.TypedResource.Data"/> is the bytes of the files.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/>, its skin-tight base mesh or its skin-tight morph mesh is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The species, the ages and genders, the physique or the size is not a value that the builder takes (see
    /// <see cref="DeformerMapBuildOptions"/>).
    /// </exception>
    /// <exception cref="MorphBuildException">
    /// The meshes give no map: only one robe mesh is given; a morph mesh has no normals; a base mesh and its morph mesh
    /// have another number of vertices or faces, or other faces; a base mesh has a face corner with no texture
    /// coordinate or normal; or the morph meshes do not differ from the base meshes in the area of the map.
    /// </exception>
    public static Task<DeformerMapBuildResult> BuildAsync(
        DeformerMapBuildOptions options, IProgress<MorphBuildProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        CheckOptions(options);
        return Task.Run(() => Build(options, progress, DeformerMapSamplerMode.Fast, cancellationToken), cancellationToken);
    }

    /// <summary>The build on the calling thread, with the sampler that a test chooses.</summary>
    internal static DeformerMapBuildResult Build(
        DeformerMapBuildOptions options, IProgress<MorphBuildProgress>? progress, DeformerMapSamplerMode mode,
        CancellationToken ct)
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
            robe, ShapeOrNormals.Shape, minCol, maxCol, minRow, maxRow, deltasSkin, deltasRobe);
        var normals = DeformerMapEncoder.Encode(options.NormalsKey, options.Species, options.AgeGender,
            options.Physique, robe, ShapeOrNormals.Normals, minCol, maxCol, minRow, maxRow, normalsSkin, normalsRobe);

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
            throw Fail($"The base and morph {what} meshes have another number of vertices: {baseMesh.Positions.Count} and {morphMesh.Positions.Count}.");
    }

    private static void CheckOptions(DeformerMapBuildOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(options.SkinBase, nameof(options));
        ArgumentNullException.ThrowIfNull(options.SkinMorph, nameof(options));

        // The values of MorphMaker's form (MakeDMAP.cs lines 331-364).
        if (options.Species is not (Species.Human or Species.Dog or Species.Cat or Species.SmallDog or Species.Horse))
            throw new ArgumentOutOfRangeException(nameof(options), options.Species,
                MessageText.Format($"The species {(uint)options.Species} is not Human, Dog, Cat, SmallDog or Horse, the species of TS4 MorphMaker."));
        const AgeGenderFlags known = AgeGenderFlags.Baby | AgeGenderFlags.Toddler | AgeGenderFlags.Child
            | AgeGenderFlags.Teen | AgeGenderFlags.YoungAdult | AgeGenderFlags.Adult | AgeGenderFlags.Elder
            | AgeGenderFlags.Infant | AgeGenderFlags.Male | AgeGenderFlags.Female;
        if ((options.AgeGender & ~known) != 0)
            throw new ArgumentOutOfRangeException(nameof(options), options.AgeGender,
                MessageText.Format($"The ages and genders 0x{(uint)options.AgeGender:X8} hold a flag that AgeGenderFlags does not name."));
        if (options.Physique is > Physiques.Ignore and not Physiques.Average)
            throw new ArgumentOutOfRangeException(nameof(options), options.Physique,
                MessageText.Format($"The physique {(byte)options.Physique} is not 0 to 9 or 100 (Average), the physiques of TS4 MorphMaker."));
        if (options.Size is not (DeformerMapSize.Draft or DeformerMapSize.Final))
            throw new ArgumentOutOfRangeException(nameof(options), options.Size,
                MessageText.Format($"The size {(int)options.Size} is not Draft or Final."));
    }

    private static MorphBuildException Fail(ref InvariantText message) => new(message.ToStringAndClear());
}
