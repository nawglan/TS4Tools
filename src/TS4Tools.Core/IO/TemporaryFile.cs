// Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 64-79 (Save writes to Path.GetTempFileName() in
//   the system temp folder and copies back). TS4Tools writes beside the output under "<output>.tmp-xxxxxxxx", as
//   release 0.5.0 did. Legacy has no counterpart for the cut of a long name.

// TS4Tools.Blender and TS4Tools.UI compile this file too (a linked file, so that they need no InternalsVisibleTo grant
// of Core). Each copy has a namespace of its own: the CLI sees the internals of Core and of Blender, and two types
// with one full name would be ambiguous there (CS0433).
#if TS4TOOLS_TEMPORARYFILE_BLENDER
namespace TS4Tools.Blender.IO;
#elif TS4TOOLS_TEMPORARYFILE_UI
namespace TS4Tools.UI.IO;
#else
namespace TS4Tools.IO;
#endif

/// <summary>
/// The name of a temporary file beside an output: <c>&lt;output file name&gt;.tmp-xxxxxxxx</c> (8 random hex digits).
/// When that name would have more than 255 UTF-8 bytes, the part of the output name is cut after a whole character,
/// so that a long output name (up to the 255 bytes of a file name) can still be written.
/// </summary>
internal static class TemporaryFile
{
    /// <summary>The longest file name in UTF-8 bytes (Linux, macOS). On Windows the limit is 255 UTF-16 units, which
    /// a name of at most 255 UTF-8 bytes never passes.</summary>
    private const int MaxNameBytes = 255;

    /// <summary>The length of ".tmp-" and 8 digits.</summary>
    private const int SuffixLength = 13;

    /// <summary>A new temporary name beside <paramref name="path"/>, as a full path. The file is not created.</summary>
    /// <param name="path">The output.</param>
    public static string Beside(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        string full = Path.GetFullPath(path);
        string folder = Path.GetDirectoryName(full) ?? Path.GetPathRoot(full)!;
        string name = Path.GetFileName(full);
        return Path.Combine(folder, Cut(name, MaxNameBytes - SuffixLength) + ".tmp-" + Guid.NewGuid().ToString("N")[..8]);
    }

    /// <summary><paramref name="name"/> with at most <paramref name="maxBytes"/> UTF-8 bytes, cut after a whole
    /// character (never inside a UTF-8 sequence or a surrogate pair).</summary>
    internal static string Cut(string name, int maxBytes)
    {
        if (Encoding.UTF8.GetByteCount(name) <= maxBytes)
            return name;
        int bytes = 0;
        int end = 0;
        foreach (var rune in name.EnumerateRunes())
        {
            if (bytes + rune.Utf8SequenceLength > maxBytes)
                break;
            bytes += rune.Utf8SequenceLength;
            end += rune.Utf16SequenceLength;
        }
        return name[..end];
    }
}
