namespace TS4Tools.UI.Services;

/// <summary>
/// The names of the files that an external program works on: the file of one run of the text editor, the hex
/// editor or a helper, and the copy of data that a helper returned and that was not applied. Every such file has
/// the form <c>S4_type_group_instance_time_random[_name]extension</c>.
/// </summary>
/// <remarks>
/// <para>
/// Every file gets a new name. A file that holds an edit that was not applied is kept, and a later run for the
/// same resource must not write over it or delete it. Two runs for one resource also do not share a file. The
/// time comes right after the key, so the files of one resource are in time order when they are sorted by name,
/// for the editors and the helpers alike (issue #179). The order holds to the millisecond: two files of one
/// millisecond sort by their random parts. An import of such a file takes the key and the resource name from
/// its name and leaves out the time and the random part (<see cref="Tgin.Parse"/>,
/// <see cref="RunSuffixPattern"/>).
/// </para>
/// <para>
/// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1215-1218 (EditOte: a new name for every run, from
/// the time) and legacy_references/Sims4Tools/s4pi Extras/Extensions/TGIN.cs lines 160-181 (the helper file:
/// S4_type_group_instance[_name]%%+TAG.ext).
/// </para>
/// <para>
/// Planned difference from legacy: the legacy helper edit uses one name for each key
/// (legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs lines 126 and 209). It can do that because it
/// blocks its window while the program runs and never keeps the file. The name here has the time and a random
/// part, the resource name after them, and the plain extension of the type with no <c>%%+TAG</c> part: the tag
/// has no use for the program, and the extension is what tells it the kind of the file.
/// </para>
/// </remarks>
internal static class ExternalEditFile
{
    /// <summary>
    /// The most UTF-8 bytes of a resource name that go into a file name. A longer name is cut. The key and the
    /// time identify the file, so the cut loses nothing. The limit keeps the whole file name far below the 255
    /// bytes that a file system takes (a name of 190 bytes made the write fail, issue #179), and leaves room for
    /// the folder in the 260 characters that many Windows programs take for a path.
    /// </summary>
    internal const int MaxNameBytes = 100;

    /// <summary>
    /// A regular expression for the part of a name that <see cref="NewRunSuffix"/> makes. Keep the two in step.
    /// </summary>
    internal const string RunSuffixPattern = "[0-9]{8}-[0-9]{6}-[0-9]{3}Z_[0-9a-f]{8}";

    /// <summary>The most bytes of a whole file name on the file systems in use.</summary>
    private const int MaxFileNameBytes = 255;

    /// <summary>The start of a file name for a resource key: S4_type_group_instance.</summary>
    /// <param name="key">The key of the resource.</param>
    internal static string Stem(ResourceKey key) =>
        string.Create(CultureInfo.InvariantCulture,
            $"S4_{key.ResourceType:X8}_{key.ResourceGroup:X8}_{key.Instance:X16}");

    /// <summary>Makes a new file name for one external edit of a resource.</summary>
    /// <param name="key">The key of the edited resource.</param>
    /// <param name="extension">The extension of the file, with its dot, or an empty string.</param>
    /// <param name="resourceName">The name of the resource, if it has one. It is made safe for a file name and cut.</param>
    /// <param name="clock">The clock for the time in the name; null for the clock of the system.</param>
    /// <returns>The file name, with no folder.</returns>
    internal static string NewName(ResourceKey key, string extension, string? resourceName = null,
        TimeProvider? clock = null)
    {
        var start = $"{Stem(key)}_{NewRunSuffix(clock)}";
        var room = Math.Min(MaxNameBytes,
            MaxFileNameBytes - Encoding.UTF8.GetByteCount(start) - Encoding.UTF8.GetByteCount(extension) - 1);
        var name = SafeNamePart(resourceName, room);
        return name.Length == 0 ? start + extension : $"{start}_{name}{extension}";
    }

    /// <summary>
    /// The part of a file name that differs for every run: the time in UTC with milliseconds
    /// (<c>yyyyMMdd-HHmmss-fff</c> and the letter Z) and a random part. The time is UTC in the invariant culture. A local time repeats one hour at the end of daylight saving time, and the current
    /// culture can have a calendar with another year, so neither sorts in time order (issue #179).
    /// </summary>
    /// <param name="clock">The clock; null for the clock of the system.</param>
    internal static string NewRunSuffix(TimeProvider? clock = null)
    {
        var now = (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;
        var time = now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
        return $"{time}Z_{Guid.NewGuid().ToString("N")[..8]}";
    }

    /// <summary>
    /// Makes a resource name safe for a file name (each character that a file name cannot hold becomes "_"), and
    /// cuts it to a number of UTF-8 bytes. The cut is between two characters, never inside one.
    /// </summary>
    private static string SafeNamePart(string? resourceName, int maxBytes)
    {
        if (string.IsNullOrEmpty(resourceName) || maxBytes <= 0) return string.Empty;

        // Source: the name part of the legacy helper file (TGIN.cs lines 211-224). Planned difference from
        // legacy: legacy writes each character that a Windows file name or path cannot hold, and "-", as %xx,
        // because an export name must give back the exact resource name on every system (Tgin.Escape does the
        // same). This file is for a program and a person to read, so such a character becomes "_", and only the
        // characters that the current system refuses are replaced.
        var safe = string.Join("_", resourceName.Split(Path.GetInvalidFileNameChars()));
        var result = new StringBuilder(Math.Min(safe.Length, maxBytes));
        var bytes = 0;
        foreach (var rune in safe.EnumerateRunes())
        {
            bytes += rune.Utf8SequenceLength;
            if (bytes > maxBytes) break;
            result.Append(rune.ToString());
        }

        return result.ToString();
    }
}
