namespace TS4Tools;

/// <summary>
/// The stage of a package save that a <see cref="PackageSaveProgress"/> report describes.
/// </summary>
/// <remarks>
/// No legacy counterpart: legacy s4pi saves without reporting progress (Package.cs lines 54-174) and s4pe only
/// shows a wait cursor (MainForm.cs lines 853-863).
/// A later version can add phases, and a new phase can count in a different unit. A receiver must not treat an
/// unknown phase as one that it knows: show it without a unit, for example as a share of the total.
/// The numeric values are fixed. A new phase gets the next value.
/// </remarks>
public enum PackageSavePhase
{
    /// <summary>
    /// The resources are being written to the new package image. <see cref="PackageSaveProgress.Completed"/> and
    /// <see cref="PackageSaveProgress.Total"/> count resources; entries marked deleted are not counted.
    /// </summary>
    WritingResources = 0,

    /// <summary>
    /// An in-place save (<c>DbpfPackage.SaveAsync</c>) is copying the finished image from its temporary file over
    /// the package's own file. <see cref="PackageSaveProgress.Completed"/> and
    /// <see cref="PackageSaveProgress.Total"/> count bytes.
    /// </summary>
    ReplacingFile = 1,
}

/// <summary>
/// Progress of a package save, reported through an <see cref="IProgress{T}"/> passed to a save overload that takes
/// one.
/// </summary>
/// <remarks>
/// The type is in this assembly, with the other package contracts, so that a package implementation or a later
/// member of <see cref="IMutablePackage"/> can use it. In this version only <c>DbpfPackage</c> in TS4Tools.Core
/// reports progress, through its overloads of <c>SaveAsync</c>, <c>SaveAsAsync</c> and <c>SaveToStreamAsync</c>;
/// <see cref="IMutablePackage"/> has no member for it.
/// Each phase starts with a report of 0. A phase that completes ends with a report where <see cref="Completed"/>
/// equals <see cref="Total"/>. A phase that stops before it completes sends no last report: a write error, a cancel
/// or a receiver that throws ends <see cref="PackageSavePhase.WritingResources"/> in that way. In
/// <see cref="PackageSavePhase.ReplacingFile"/> the save ignores an exception of the receiver and sends no more
/// reports. A save can also fail or be cancelled after a phase reported <c>Completed == Total</c>: the index and
/// the header are written, and the file is moved into place or copied, after the last report of the resources.
/// After the last report of <see cref="PackageSavePhase.ReplacingFile"/>, an in-place save still cuts the file to
/// its new length, flushes it, and reads the header and the index back.
/// So a report never says that the save ended or that it worked. The end of the save is the end of the call, and
/// only a call that returns with no exception is a save that worked. An exception does not always mean that the
/// file is as it was before: an in-place save that fails while it writes over the file throws
/// <see cref="PackageSaveDamagedException"/>. The file can be damaged then, and the exception names the file that
/// holds the complete saved package. In between, reports are thinned out (about one
/// per 0.1 %), so a package with tens of thousands of resources does not produce one report per resource.
/// No legacy counterpart: legacy s4pi saves without reporting progress (Package.cs lines 54-174).
/// The three positional members are fixed. A later version adds data only as properties with an init accessor, so
/// that the constructor and the deconstruction that callers use do not change.
/// </remarks>
/// <param name="Phase">The stage of the save; it sets the unit of <see cref="Completed"/> and <see cref="Total"/>.</param>
/// <param name="Completed">Resources written, or bytes copied, so far.</param>
/// <param name="Total">Resources to write, or bytes to copy, in this phase.</param>
public readonly record struct PackageSaveProgress(PackageSavePhase Phase, long Completed, long Total);
