namespace TS4Tools.UI.Services;

/// <summary>
/// The names of the files that an external program works on: the file of one run of the text editor, the hex
/// editor or a helper, and the copy of data that a helper returned and that was not applied. Every such file of a
/// resource has the form <c>S4_type_group_instance_time_random[_name]extension</c>. The file of the hex editor of a
/// row of the property grid has another form, <c>ts4tools_row_random.bin</c> (<see cref="PropertyHexEditName"/>).
/// <see cref="IsExternalEditFileName"/> recognizes both forms.
/// </summary>
/// <remarks>
/// <para>
/// Every file gets a new name. A file that holds an edit that was not applied is kept, and a later run for the
/// same resource must not write over it or delete it. Two runs for one resource also do not share a file. The
/// time comes right after the key, so the files of one resource are in time order when they are sorted by name,
/// for the editors and the helpers alike (issue #179). The order holds to the millisecond: two files of one
/// millisecond sort by their random parts. An import of such a file takes the key from its name, and no
/// resource name (<see cref="Tgin.Parse"/>, <see cref="IsRunNamePart"/>).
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
internal static partial class ExternalEditFile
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

    // The time and the random part at the start of the name part, with the "_" before a resource name if one
    // follows.
    [GeneratedRegex("^" + RunSuffixPattern + "(?:_|$)")]
    private static partial Regex RunSuffixAtStartRegex();

    // The whole name part of a file of 0.6.1 and earlier for a resource with no name in the file name: the local time with no milliseconds and no "Z",
    // and the random part. An export name never matches: it holds "-" only as "%2d" (Tgin.Escape).
    [GeneratedRegex("^[0-9]{8}-[0-9]{6}_[0-9a-f]{8}$")]
    private static partial Regex OldRunSuffixRegex();

    /// <summary>
    /// Whether the part of a file name that follows the key is that of a file of an external edit. This is the
    /// read side of <see cref="NewName"/>, for the import of a kept file (<see cref="Tgin.Parse"/>).
    /// </summary>
    /// <param name="namePart">The text after <c>S4_&lt;type&gt;_&lt;group&gt;_&lt;instance&gt;_</c>, with no extension.</param>
    /// <remarks>
    /// <para>
    /// The import takes the key from such a name and no resource name. The name in the file name is not exact:
    /// <see cref="NewName"/> cuts it and writes "_" for a character that a file name cannot hold (":" on Windows,
    /// which many names of tuning have). An import that took it would store a wrong name in the name map of the
    /// package, and nothing would show that.
    /// </para>
    /// <para>
    /// The files of 0.6.1 and earlier that have no resource name are recognized too. A helper file of those
    /// versions for a resource with a name has the time after the name and no extension, and it is not
    /// recognized: its name part can be the name of an export.
    /// </para>
    /// </remarks>
    internal static bool IsRunNamePart(string namePart) =>
        RunSuffixAtStartRegex().IsMatch(namePart) || OldRunSuffixRegex().IsMatch(namePart);

    // The start of the name of a file of an external edit of a resource: S4_type_group_instance_ (Stem), and the rest.
    [GeneratedRegex("^S4_[0-9A-Fa-f]{8}_[0-9A-Fa-f]{8}_[0-9A-Fa-f]{16}_(?<rest>.+)$")]
    private static partial Regex ResourceRunFileRegex();

    // The name of the file of the hex editor of a row of the property grid (PropertyHexEditName).
    [GeneratedRegex("^ts4tools_.+_[0-9a-f]{32}\\.bin$")]
    private static partial Regex PropertyHexEditFileRegex();

    /// <summary>
    /// The start of the name of the file of the hex editor of a row of the property grid. Tools > Open Kept Edits
    /// Folder lists the temporary folder with it (<see cref="IsExternalEditFileName"/>).
    /// </summary>
    internal const string PropertyHexEditPrefix = "ts4tools_";

    /// <summary>
    /// A new name for the file of the hex editor of a row of the property grid:
    /// <c>ts4tools_&lt;row name&gt;_&lt;32 hex digits&gt;.bin</c>. <see cref="IsExternalEditFileName"/> is the read side.
    /// </summary>
    /// <param name="rowName">The name of the row.</param>
    internal static string PropertyHexEditName(string rowName) =>
        $"{PropertyHexEditPrefix}{rowName}_{Guid.NewGuid():N}.bin";

    /// <summary>
    /// Whether <paramref name="fileName"/> is the name of a file of an external edit: a name of <see cref="NewName"/>
    /// (and of 0.6.1 and earlier, as far as <see cref="IsRunNamePart"/> knows them), or a name of
    /// <see cref="PropertyHexEditName"/>. An export name (<c>S4_type_group_instance_name.xml</c>) and the preview file
    /// of Open in Text Editor (<c>ts4tools-&lt;guid&gt;.txt</c>) are not.
    /// </summary>
    /// <param name="fileName">The name of the file, with no folder.</param>
    /// <remarks>No legacy counterpart: legacy keeps no file of an external edit, so it never looks for one.</remarks>
    internal static bool IsExternalEditFileName(string fileName)
    {
        if (PropertyHexEditFileRegex().IsMatch(fileName)) return true;
        if (ResourceRunFileRegex().Match(fileName) is not { Success: true } match) return false;

        // The name part of the run has no extension: the extension is the text from the last dot. A run with no
        // extension and a resource name with a dot loses a part of the name here, and IsRunNamePart looks only at
        // the start of a new name part, so the answer stays the same.
        var rest = match.Groups["rest"].Value;
        var dot = rest.LastIndexOf('.');
        return IsRunNamePart(dot < 0 ? rest : rest[..dot]);
    }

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
