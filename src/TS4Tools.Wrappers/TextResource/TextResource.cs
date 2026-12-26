// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResource.cs lines 46-77
using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Text/XML resource for tuning files and other plain text content.
/// Resource Types: 0x03B33DDF (Tuning), 0x6017E896 (Buff tuning), and others.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResource.cs
///
/// Legacy keeps the resource stream untouched and only decodes it on demand (<c>Value</c> =
/// <c>new StreamReader(stream, true).ReadToEnd()</c>, lines 52-77); <c>Stream</c> returns the original
/// bytes. Types such as 0x02D5DF13 (JAZZ) in TextResources.txt hold binary data, so decoding and
/// re-encoding would corrupt them. This port likewise keeps the original bytes and only re-encodes once
/// <see cref="Text"/> or <see cref="HasBom"/> is assigned.
/// <para>Planned difference from legacy (issue #264): the setters of <see cref="Text"/> and <see cref="HasBom"/> throw
/// when the stored bytes are not text (<see cref="CanSetText"/>). Legacy <c>TextFileReader</c> (lines 59-71) takes
/// each text and writes it. The text that such bytes decode to does not hold every byte, so a write of an edited copy
/// of it damages the resource. This wrapper has the type of the animation state machines (0x02D5DF13), and the delta
/// builds and the later packs of the game store them in a binary form.</para>
/// </remarks>
public sealed class TextResource : TypedResource, IWriterCheck
{
    private static readonly byte[] Utf8Bom = [0xEF, 0xBB, 0xBF];

    // The resource is in one of two states. Loaded: _stored holds the bytes of the load and their decoded text, and
    // _text is not used. Set: _stored is null and _text is the text, for a resource that was made with no data and
    // after a set of Text or HasBom.
    private StoredBytes? _stored;
    private string _text = string.Empty;
    private bool _hasBom;

    /// <summary>
    /// The bytes of the load, returned verbatim until the text is changed (legacy Stream getter, line 55), with what
    /// was found out about them. One object, so that a change of state drops all of it at once.
    /// </summary>
    private sealed class StoredBytes(byte[] bytes)
    {
        private bool? _isText;
        private string? _decoded;

        public byte[] Bytes => bytes;

        /// <summary>The decoded text, like legacy <c>Value</c>. Decoded when first asked.</summary>
        public string Text => _decoded ??= Decode(bytes);

        /// <summary>Whether the bytes are text (<see cref="TextResource.IsText"/>). Found when first asked.</summary>
        public bool IsText => _isText ??= TextResource.IsText(bytes);
    }

    /// <summary>
    /// The text content of this resource.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The setter got another text while <see cref="CanSetText"/> is false.
    /// </exception>
    /// <exception cref="ArgumentNullException">The setter got null.</exception>
    public string Text
    {
        get => _stored?.Text ?? _text;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (Text != value)
            {
                ThrowIfNotText();
                _text = value;
                _stored = null;
                OnChanged();
            }
        }
    }

    /// <summary>
    /// Whether the original data had a UTF-8 BOM.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The setter got another value while <see cref="CanSetText"/> is false.
    /// </exception>
    public bool HasBom
    {
        get => _hasBom;
        set
        {
            if (_hasBom != value)
            {
                ThrowIfNotText();
                _text = Text;
                _stored = null;
                _hasBom = value;
                OnChanged();
            }
        }
    }

    /// <summary>
    /// Whether <see cref="Text"/> and <see cref="HasBom"/> can be set. It is false when the stored bytes are not text:
    /// they hold a sequence that is not valid in their encoding. The encoding is the one that their first bytes show
    /// (a byte-order mark of UTF-8, UTF-16 or UTF-32), else UTF-8.
    /// </summary>
    /// <remarks>
    /// <see cref="Text"/> shows a replacement character for each sequence that is not valid, so the text does not hold
    /// every byte, and the writer cannot give the stored bytes back for it. To give such a resource new content,
    /// replace the resource in its package with a new one. A resource that was made with no data, or whose text was
    /// set, holds text only, so the value is true for it.
    /// </remarks>
    public bool CanSetText => _stored?.IsText ?? true;

    private void ThrowIfNotText()
    {
        if (!CanSetText)
        {
            throw new InvalidOperationException(
                "The data of this resource is not text, so a write of changed text would damage it. " +
                "To give the resource new content, replace it with a new resource.");
        }
    }

    /// <summary>
    /// Gets the text encoding (always UTF-8).
    /// </summary>
    public static Encoding Encoding => Encoding.UTF8;

    /// <summary>
    /// Creates a new text resource by parsing data.
    /// </summary>
    public TextResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data)
    {
    }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        _stored = new StoredBytes(data.ToArray()); // decoded lazily, like legacy Value
        _hasBom = data.StartsWith(Utf8Bom);
    }

    /// <summary>
    /// Decodes like legacy <c>new StreamReader(stream, true).ReadToEnd()</c> (TextResource.cs line 64):
    /// byte-order-mark detection, UTF-8 otherwise.
    /// </summary>
    private static string Decode(byte[] raw)
    {
        using var reader = OpenReader(raw);
        return reader.ReadToEnd();
    }

    private static StreamReader OpenReader(byte[] raw) =>
        new(new MemoryStream(raw, writable: false), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);

    /// <summary>
    /// Whether each byte sequence of <paramref name="raw"/> is valid in the encoding that <see cref="Decode"/> reads
    /// it with. Legacy has no counterpart: it never asks (see the planned difference in the class remarks).
    /// </summary>
    private static bool IsText(byte[] raw)
    {
        Encoding detected;
        using (var reader = OpenReader(raw))
        {
            // The reader chooses the encoding when it reads the first bytes.
            _ = reader.Peek();
            detected = reader.CurrentEncoding;
        }

        if (detected.CodePage == Encoding.UTF8.CodePage)
            return Utf8.IsValid(raw);

        // UTF-16 or UTF-32, by a byte-order mark. The mark itself decodes as a character.
        var strict = Encoding.GetEncoding(detected.CodePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        try
        {
            _ = strict.GetCharCount(raw);
            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _stored?.Bytes ?? Encode();

    /// <inheritdoc/>
    /// <remarks>
    /// The writer of a text is the encoder: an edit sets the whole text, and the encoder writes it. This runs the
    /// encoder on the text that the stored bytes decode to. It gives no bytes while <see cref="CanSetText"/> is false,
    /// because the setters refuse each edit then, and none after the text was set, because <see cref="Serialize"/>
    /// runs the encoder then.
    /// </remarks>
    bool IWriterCheck.TryWriteFromState(out ReadOnlyMemory<byte> data)
    {
        if (_stored is not { IsText: true })
        {
            data = default;
            return false;
        }

        data = Encode();
        return true;
    }

    /// <summary>Encodes <see cref="Text"/> as UTF-8, after a byte-order mark when <see cref="HasBom"/> is set.</summary>
    private byte[] Encode()
    {
        byte[] textBytes = Encoding.UTF8.GetBytes(Text);

        if (_hasBom)
        {
            byte[] result = new byte[Utf8Bom.Length + textBytes.Length];
            Utf8Bom.CopyTo(result.AsSpan());
            textBytes.CopyTo(result.AsSpan(Utf8Bom.Length));
            return result;
        }

        return textBytes;
    }

    /// <inheritdoc/>
    protected override void InitializeDefaults()
    {
        _text = string.Empty;
        _stored = null;
        _hasBom = false;
    }

    /// <summary>
    /// Gets the number of lines in the text.
    /// </summary>
    public int LineCount => string.IsNullOrEmpty(Text) ? 0 : Text.Replace("\r\n", "\n").Split('\n').Length;

    /// <summary>
    /// Gets whether this appears to be XML content.
    /// </summary>
    public bool IsXml => Text.TrimStart().StartsWith("<?xml", StringComparison.OrdinalIgnoreCase)
                      || Text.TrimStart().StartsWith('<');
}
