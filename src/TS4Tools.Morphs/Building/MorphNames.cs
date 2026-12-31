// Source: legacy_references/TS4MorphMaker/src/MakeBGEO.cs lines 138-142 and 328-336, and MakeBoneDelta.cs lines
// 271-281: MorphMaker refuses an empty name only, and hashes the name with FNV.cs lines 77-88.
// Planned difference from legacy: MorphMaker takes a name with a char outside printable ASCII. The hash reads such a
// char as '?', so two different names give one instance, and one morph replaces the other in the game. This check
// refuses such a name, for the blend geometry and for the bone delta, so that the two builders have one rule.

using TS4Tools.Morphs.Meshes;

namespace TS4Tools.Morphs.Building;

/// <summary>The rule for a name that gives a morph resource its instance.</summary>
internal static class MorphNames
{
    /// <summary>
    /// Refuses a name that is empty, only white space, or has a char outside printable ASCII (U+0020 to U+007E).
    /// </summary>
    /// <param name="name">The name. It is not null.</param>
    /// <param name="what">The resource with its article, for example <c>a BOND</c>.</param>
    /// <param name="paramName">The name of the argument of the caller.</param>
    /// <exception cref="ArgumentException">The name is refused.</exception>
    internal static void Check(string name, string what, string paramName)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw MessageText.ArgumentError($"The name of {what} is empty or only white space. Give a unique name.", paramName);
        for (int i = 0; i < name.Length; i++)
        {
            if (name[i] < ' ' || name[i] > '~')
            {
                int code = name[i];
                throw MessageText.ArgumentError(
                    $"The name of {what} has the char U+{code:X4} at char index {i}. The hash reads only printable ASCII chars and would take it as '?'. Give a name of printable ASCII chars.",
                    paramName);
            }
        }
    }
}
