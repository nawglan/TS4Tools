// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: it shows a Sims 4 animation state machine as text and cannot save an edit
// of it. Where the state machine editor saves is a TS4Tools addition.

using TS4Tools.UI.Services;

namespace TS4Tools.UI.ViewModels.Editors.AsmViewer;

/// <summary>How a save ended.</summary>
public enum AsmSaveResult
{
    Saved,

    /// <summary>
    /// A save as override into the file of the package that is open in the main window: the target saved into the open
    /// package instead, as Save does.
    /// </summary>
    SavedIntoPackage,

    Cancelled,

    /// <summary>The package of the state machine is not open any more, or the resource was deleted.</summary>
    PackageGone,

    /// <summary>The resource (or a tuning resource) changed outside the editor since it was read.</summary>
    ChangedOutside,

    /// <summary>The chosen file is in the game folder, which the editor never writes.</summary>
    RefusedGameFolder,
}

/// <summary>
/// What a save as override does now (<see cref="IAsmSaveTarget.SaveAsOverrideAsync"/>), for the status line of the
/// editor. Each step can wait for minutes on a share that does not answer (GitHub issue 316).
/// </summary>
public enum AsmOverrideStage
{
    /// <summary>It finds out whether the chosen file is the file of the package that is open in the main window.</summary>
    Checking,

    /// <summary>It writes the override package.</summary>
    Writing,

    /// <summary>
    /// It writes no override package now: a question or a message is open, or the chosen file is the open package and
    /// the target saves into that package.
    /// </summary>
    NotWriting,
}

/// <summary>Where the editor saves. The main window gives it; a test gives a fake.</summary>
public interface IAsmSaveTarget
{
    AsmPackageKind Kind { get; }

    /// <summary>Into the open package. overwrite is false for the first try and true after the user chose to overwrite.</summary>
    Task<AsmSaveResult> SaveAsync(byte[] document, IReadOnlyList<(ResourceKey Key, byte[] Data)> tuning, bool overwrite);

    /// <summary>
    /// Into an override package. When <paramref name="packagePath"/> is the file of the open package, the target saves
    /// into the open package and returns <see cref="AsmSaveResult.SavedIntoPackage"/>.
    /// </summary>
    /// <param name="stage">Receives each step of the save on the UI thread, so that the status line says what the
    /// save waits for; null for none.</param>
    Task<AsmSaveResult> SaveAsOverrideAsync(string packagePath, byte[] document, IReadOnlyList<(ResourceKey Key, byte[] Data)> tuning,
        Action<AsmOverrideStage>? stage = null);
}
