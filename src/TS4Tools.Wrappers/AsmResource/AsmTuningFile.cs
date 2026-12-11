// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: legacy shows tuning and a state machine as text and does not follow the
// references from one to the other. This is the tuning code of 'ts4tools asm', moved here so that the command line
// and the app read, check and rename tuning with the same code.

namespace TS4Tools.Wrappers;

/// <summary>
/// One tuning resource or file that can name state machines: its XML, written back in the style it was read in,
/// and the <see cref="AsmTuningReference"/> values in it.
/// </summary>
public sealed class AsmTuningFile : IAsmTuning
{
    /// <summary>
    /// The largest tuning resource that <see cref="TryRead"/> reads, in bytes. The value is a part of
    /// <see cref="AsmTuningCache.Rules"/>, because the cache records a larger resource as "not tuning".
    /// </summary>
    public const int MaxSize = 4 * 1024 * 1024;

    private IReadOnlyList<AsmTuningReference>? _references;
    private IReadOnlyList<AsmTuningNames>? _names;

    private AsmTuningFile(string source, ResourceKey? key, StyledXml xml, IReadOnlyList<AsmTuningReference> references)
    {
        Source = source;
        Key = key;
        Xml = xml;
        _references = references;
    }

    /// <summary>
    /// Reads a tuning resource that names at least one state machine.
    /// </summary>
    /// <param name="source">The name of the resource in messages (a file path, or a package path and a key).</param>
    /// <param name="key">The resource key, when it is known.</param>
    /// <param name="data">The resource bytes.</param>
    /// <returns>
    /// Null when the data is larger than <see cref="MaxSize"/>, is not XML, has no <c>asm_key</c>, is not
    /// well-formed, or names no state machine.
    /// </returns>
    public static AsmTuningFile? TryRead(string source, ResourceKey? key, ReadOnlyMemory<byte> data)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!CanHoldTuning(data.Span))
            return null;
        try
        {
            var xml = StyledXml.Parse(data);
            var references = AsmTuningReference.Find(xml.Root);
            return references.Count == 0 ? null : new AsmTuningFile(source, key, xml, references);
        }
        catch (ResourceFormatException)
        {
            // A damaged tuning file names no state machine.
            return null;
        }
    }

    /// <summary>
    /// True for a resource that <see cref="TryRead"/> can take as tuning: not a state machine, not a clip, and not
    /// larger than <see cref="MaxSize"/>. This is the one rule for which resources of a package the tool reads to
    /// find the tuning of a state machine.
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="size">The size of the resource data in bytes (the memory size of an index entry).</param>
    public static bool CanBeTuning(ResourceKey key, long size) =>
        key.ResourceType != AsmDocument.TypeId && key.ResourceType != AsmDocument.ClipTypeId && size <= MaxSize;

    /// <summary>
    /// The cheap tests of <see cref="TryRead"/>: false for data that is larger than <see cref="MaxSize"/>, is not
    /// XML, or has no <c>asm_key</c>. A caller that reads many resources uses it to keep only the data that
    /// <see cref="TryRead"/> can take.
    /// </summary>
    public static bool CanHoldTuning(ReadOnlySpan<byte> data) =>
        data.Length <= MaxSize && AsmDocument.DetectForm(data) == AsmForm.Xml && data.IndexOf("asm_key"u8) >= 0;

    /// <summary>
    /// Reads the data of one resource of a package that can be tuning (<see cref="CanBeTuning"/>). This is the one
    /// place that decides which failed reads make a resource "cannot be read" for the tuning cache
    /// (<see cref="AsmPackageTuningCache.SetTuning"/>), and what the message of such a resource is. The command
    /// line and the state machine editor both read through it, so their cache records agree.
    /// </summary>
    /// <param name="package">The open package.</param>
    /// <param name="entry">The resource.</param>
    /// <param name="redactor">Hides the folders of the user in the message (the cache file keeps the message).</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>
    /// The data, or the message of a read that failed because the stored data is damaged or cannot be decompressed
    /// (<see cref="InvalidDataException"/>, <see cref="PackageFormatException"/>). Any other failure is thrown.
    /// </returns>
    public static async ValueTask<AsmTuningData> ReadDataAsync(TS4Tools.Package.DbpfPackage package, IResourceIndexEntry entry,
        TS4Tools.Privacy.PathRedactor redactor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(redactor);
        try
        {
            return AsmTuningData.Read(await package.GetResourceDataAsync(entry, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is InvalidDataException or PackageFormatException)
        {
            return AsmTuningData.Unreadable(redactor.RedactMessage(ex));
        }
    }

    /// <summary>The name of the resource in messages.</summary>
    public string Source { get; }

    /// <summary>The resource key, when it is known.</summary>
    public ResourceKey? Key { get; }

    /// <summary>The tuning XML.</summary>
    public StyledXml Xml { get; }

    /// <summary>The references to state machines, read again after an edit.</summary>
    public IReadOnlyList<AsmTuningReference> References => _references ??= AsmTuningReference.Find(Xml.Root);

    /// <summary>
    /// The names of each reference (<see cref="AsmTuningReference.ToNames"/>), read again after an edit of this
    /// object (<see cref="RenameState"/>, <see cref="RenameActor"/>). The list is kept between two edits, because
    /// each check of a state machine reads it.
    /// </summary>
    public IReadOnlyList<AsmTuningNames> Names => _names ??= [.. References.Select(r => r.ToNames())];

    /// <summary>True when an edit changed the tuning.</summary>
    public bool IsModified => Xml.IsModified;

    /// <summary>
    /// The references to one state machine: those whose key has the state machine type and this instance.
    /// </summary>
    public IReadOnlyList<AsmTuningReference> ReferencesTo(ulong asmInstance) =>
        References.Where(r => r.Key.ResourceType == AsmDocument.TypeId && r.Key.Instance == asmInstance).ToList();

    /// <summary>Changes each state name <paramref name="oldName"/> in the references to one state machine.</summary>
    /// <returns>The number of values that changed.</returns>
    public int RenameState(ulong asmInstance, string oldName, string newName) =>
        Rename(asmInstance, oldName, newName, r => r.States);

    /// <summary>Changes each actor name <paramref name="oldName"/> in the references to one state machine.</summary>
    /// <returns>The number of values that changed.</returns>
    public int RenameActor(ulong asmInstance, string oldName, string newName) =>
        Rename(asmInstance, oldName, newName, r => r.Actors);

    /// <summary>
    /// Checks the state and actor names of the references to one state machine against that state machine.
    /// </summary>
    /// <param name="target">The state machine.</param>
    /// <param name="asmInstance">The instance of the state machine.</param>
    /// <returns>
    /// ASM071 and ASM072 (see <see cref="AsmTuningNames.Validate"/>). The message starts with
    /// <see cref="Source"/>, and the line and column are those in the tuning.
    /// </returns>
    public IReadOnlyList<AsmIssue> Validate(AsmDocument target, ulong asmInstance) =>
        [.. AsmValidator.TuningFindings(target, [this], asmInstance).Select(f => f.WithSource())];

    /// <summary>The bytes of the tuning: the bytes that were read, when no edit changed them.</summary>
    public byte[] ToBytes() => Xml.ToBytes();

    private int Rename(ulong asmInstance, string oldName, string newName, Func<AsmTuningReference, IReadOnlyList<XElement>> values)
    {
        ArgumentException.ThrowIfNullOrEmpty(oldName);
        ArgumentException.ThrowIfNullOrEmpty(newName);
        int count = 0;
        foreach (var reference in ReferencesTo(asmInstance))
        {
            foreach (var element in values(reference))
                count += SetDirectText(element, oldName, newName);
        }
        if (count > 0)
        {
            _references = null;
            _names = null;
        }
        return count;
    }

    /// <summary>
    /// Changes the text of a tuning value and keeps the comment that can follow it
    /// (<c>&lt;T&gt;old&lt;!--note--&gt;&lt;/T&gt;</c>).
    /// </summary>
    private static int SetDirectText(XElement element, string oldValue, string newValue)
    {
        if (AsmTuningReference.DirectText(element) != oldValue)
            return 0;
        var texts = element.Nodes().OfType<XText>().ToList();
        texts[0].Value = texts[0].Value.Replace(oldValue, newValue, StringComparison.Ordinal);
        return 1;
    }
}

/// <summary>
/// What <see cref="AsmTuningFile.ReadDataAsync"/> read of one resource of a package: its data, or the message of a
/// read that failed. One of the two, never both and never none.
/// </summary>
public readonly struct AsmTuningData
{
    private AsmTuningData(ReadOnlyMemory<byte> data, string? unreadableMessage)
    {
        Data = data;
        UnreadableMessage = unreadableMessage;
    }

    /// <summary>The result of a read that gave the data of the resource.</summary>
    public static AsmTuningData Read(ReadOnlyMemory<byte> data) => new(data, null);

    /// <summary>The result of a read that failed.</summary>
    /// <param name="message">The message of the read, with the folders of the user hidden.</param>
    public static AsmTuningData Unreadable(string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        return new(default, message);
    }

    /// <summary>True when the read failed: <see cref="UnreadableMessage"/> then tells why, and there is no data.</summary>
    [MemberNotNullWhen(true, nameof(UnreadableMessage))]
    public bool IsUnreadable => UnreadableMessage is not null;

    /// <summary>The data of the resource. Empty when <see cref="IsUnreadable"/> is true.</summary>
    public ReadOnlyMemory<byte> Data { get; }

    /// <summary>For a read that failed, its message with the folders of the user hidden. Else null.</summary>
    public string? UnreadableMessage { get; }
}
