// Source: no legacy counterpart (s4pe has no Blender support). Nearest legacy code:
// legacy_references/Sims4Tools/s4pi Wrappers/AnimationResources/S3CLIP.cs (the channel container that the Blender
// exchange carries). This file defines the two failures of finding and running Blender.

namespace TS4Tools.Blender;

/// <summary>No Blender was found, or the Blender that was found is older than <see cref="BlenderLocator.MinimumVersion"/>.
/// The message says which places were tried and what was wrong with each.</summary>
public sealed class BlenderNotFoundException(string message) : Exception(message);

/// <summary>The TS4Tools script in Blender failed, or Blender did not finish within the time limit. The message is the
/// error text of the script, or the last lines of Blender's output.</summary>
public sealed class BlenderScriptException(string message) : Exception(message)
{
    /// <summary>True when Blender did not finish within the time limit and was stopped. A caller that has a time limit
    /// option can name it then.</summary>
    public bool TimedOut { get; init; }
}
