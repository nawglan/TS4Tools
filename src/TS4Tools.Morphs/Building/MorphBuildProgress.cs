// Source: legacy_references/TS4MorphMaker/src/MakeDMAP.cs lines 314-320 and 390-396 (the progress bar of the DMAP
// builder: a maximum of 14 or 24 steps and the texts "Setting Up", "Processing Skintight Data", "Processing Robe
// Data", "Creating DMaps", "Compressing Data...") and MakeBGEO.cs line 206 (the label "Creating BGEO, please
// wait...").
// Planned difference from legacy: MorphMaker moves a WinForms progress bar from a BackgroundWorker. A library has
// no window, so a builder reports this value to an IProgress of the caller, and the stage is an enum value, not an
// English text, so that a caller can show it in its own words.

namespace TS4Tools.Morphs.Building;

/// <summary>The part of a build that a <see cref="MorphBuildProgress"/> reports.</summary>
public enum MorphBuildStage
{
    /// <summary>The builder checks the input and sets up its data.</summary>
    SettingUp = 0,

    /// <summary>The builder works on the skin-tight mesh.</summary>
    Skintight = 1,

    /// <summary>The builder works on the robe mesh.</summary>
    Robe = 2,

    /// <summary>The builder makes the resource from the data.</summary>
    Creating = 3,

    /// <summary>The builder compresses the resource.</summary>
    Compressing = 4,
}

/// <summary>How far a morph build is.</summary>
/// <param name="Step">The number of steps that are done, from 0 to <paramref name="Total"/>.</param>
/// <param name="Total">The number of steps of the whole build. It does not change during one build.</param>
/// <param name="Stage">The part of the build that runs now.</param>
public readonly record struct MorphBuildProgress(int Step, int Total, MorphBuildStage Stage);
