// Source: legacy_references/TS4MorphMaker/src/MakeBGEO.cs lines 138-142 and 328-336, and MakeBoneDelta.cs lines
// 271-281: MorphMaker refuses an empty name only, and hashes the name with FNV.cs lines 77-88.
// Planned difference from legacy: MorphMaker takes a name with a char outside printable ASCII. The hash lower-cases the
// name and encodes it as ASCII, and no char above U+007F stays itself there: U+212A (the Kelvin sign) becomes 'k' in
// lower case, and every other one becomes '?' (MorphNamesTests checks each char). So two different names give one
// instance, and one morph replaces the other in the game. A control char (below U+0020, and U+007F) keeps its own byte in the hash. It is
// refused too, because it does not show in a name, so two names that look the same would give two instances. This
// check is the one rule of the blend geometry and of the bone delta.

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
                if (code > 0x7F)
                {
                    throw MessageText.ArgumentError(
                        $"The name of {what} has the char U+{code:X4} at char index {i}. The hash does not keep a char above U+007F (it reads it as '?', and U+212A as 'k'), so two names would give one instance. Give a name of printable ASCII chars.",
                        paramName);
                }

                throw MessageText.ArgumentError(
                    $"The name of {what} has the control char U+{code:X4} at char index {i}, which does not show in a name. Give a name of printable ASCII chars.",
                    paramName);
            }
        }
    }
}
