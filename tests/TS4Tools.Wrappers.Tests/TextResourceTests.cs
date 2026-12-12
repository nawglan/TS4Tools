using AwesomeAssertions;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.Wrappers.Tests;

public class TextResourceTests
{
    private static readonly ResourceKey TestKey = new(0x03B33DDF, 0, 0);

    [Fact]
    public void CreateEmpty_HasEmptyText()
    {
        var resource = new TextResource(TestKey, ReadOnlyMemory<byte>.Empty);

        resource.Text.Should().BeEmpty();
        resource.HasBom.Should().BeFalse();
        resource.LineCount.Should().Be(0);
    }

    [Fact]
    public void Parse_PlainText_ReadsCorrectly()
    {
        const string text = "Hello, World!";
        var data = Encoding.UTF8.GetBytes(text);

        var resource = new TextResource(TestKey, data);

        resource.Text.Should().Be(text);
        resource.HasBom.Should().BeFalse();
    }

    [Fact]
    public void Parse_TextWithBom_DetectsBom()
    {
        const string text = "Hello, World!";
        var bom = new byte[] { 0xEF, 0xBB, 0xBF };
        var textBytes = Encoding.UTF8.GetBytes(text);
        var data = new byte[bom.Length + textBytes.Length];
        bom.CopyTo(data, 0);
        textBytes.CopyTo(data, bom.Length);

        var resource = new TextResource(TestKey, data);

        resource.Text.Should().Be(text);
        resource.HasBom.Should().BeTrue();
    }

    [Fact]
    public void SetText_MarksAsDirty()
    {
        var resource = new TextResource(TestKey, ReadOnlyMemory<byte>.Empty);

        resource.Text = "New content";

        resource.IsDirty.Should().BeTrue();
    }

    [Fact]
    public void RoundTrip_PreservesText()
    {
        const string text = "Line 1\nLine 2\nLine 3";
        var original = new TextResource(TestKey, ReadOnlyMemory<byte>.Empty);
        original.Text = text;

        var serialized = original.Data;
        var parsed = new TextResource(TestKey, serialized);

        parsed.Text.Should().Be(text);
    }

    [Fact]
    public void RoundTrip_PreservesBom()
    {
        const string text = "Content with BOM";
        var bom = new byte[] { 0xEF, 0xBB, 0xBF };
        var textBytes = Encoding.UTF8.GetBytes(text);
        var data = new byte[bom.Length + textBytes.Length];
        bom.CopyTo(data, 0);
        textBytes.CopyTo(data, bom.Length);

        var original = new TextResource(TestKey, data);
        var serialized = original.Data;
        var parsed = new TextResource(TestKey, serialized);

        parsed.Text.Should().Be(text);
        parsed.HasBom.Should().BeTrue();
    }

    [Fact]
    public void LineCount_CountsNewlines()
    {
        const string text = "Line 1\nLine 2\nLine 3";
        var data = Encoding.UTF8.GetBytes(text);

        var resource = new TextResource(TestKey, data);

        resource.LineCount.Should().Be(3);
    }

    [Fact]
    public void IsXml_DetectsXmlDeclaration()
    {
        const string xml = "<?xml version=\"1.0\"?>\n<root></root>";
        var data = Encoding.UTF8.GetBytes(xml);

        var resource = new TextResource(TestKey, data);

        resource.IsXml.Should().BeTrue();
    }

    [Fact]
    public void IsXml_DetectsXmlTags()
    {
        const string xml = "<root>\n  <child>value</child>\n</root>";
        var data = Encoding.UTF8.GetBytes(xml);

        var resource = new TextResource(TestKey, data);

        resource.IsXml.Should().BeTrue();
    }

    [Fact]
    public void IsXml_FalseForPlainText()
    {
        const string text = "Just some plain text without XML";
        var data = Encoding.UTF8.GetBytes(text);

        var resource = new TextResource(TestKey, data);

        resource.IsXml.Should().BeFalse();
    }

    [Fact]
    public void Encoding_IsUtf8()
    {
        TextResource.Encoding.Should().Be(Encoding.UTF8);
    }

    [Fact]
    public void Parse_Unicode_PreservesCharacters()
    {
        const string text = "Unicode: 日本語 emoji: 🎮";
        var data = Encoding.UTF8.GetBytes(text);

        var resource = new TextResource(TestKey, data);

        resource.Text.Should().Be(text);
    }

    /// <summary>
    /// Regression (real data): 0x02D5DF13 (JAZZ) is listed in TextResources.txt but holds binary
    /// "DATA" content. Legacy TextResource.Stream returns the original stream (TextResource.cs line 55),
    /// so the bytes must survive even though they are not valid UTF-8.
    /// </summary>
    [Fact]
    public void Data_BinaryContent_RoundTripsByteIdentical()
    {
        byte[] data = [0x44, 0x41, 0x54, 0x41, 0x01, 0x01, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xD9, 0x54, 0xBE, 0xCE, 0xC5, 0x9D, 0x1C, 0x81];

        var resource = new TextResource(new ResourceKey(0x02D5DF13, 0, 0), data);

        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Data_AfterTextChange_IsReencoded()
    {
        byte[] data = [0xEF, 0xBB, 0xBF, (byte)'a', (byte)'c'];
        var resource = new TextResource(TestKey, data);

        resource.Text = "b";

        resource.Data.ToArray().Should().Equal(0xEF, 0xBB, 0xBF, (byte)'b');
    }

    /// <summary>
    /// A null text made a resource that failed at the next read of <c>Text</c> or <c>Data</c>. The setter refuses it.
    /// </summary>
    [Fact]
    public void SetText_Null_Throws_AndChangesNothing()
    {
        byte[] data = "abc"u8.ToArray();
        var resource = new TextResource(TestKey, data);
        int changed = 0;
        resource.Changed += (_, _) => changed++;

        var act = () => resource.Text = null!;

        act.Should().Throw<ArgumentNullException>();
        changed.Should().Be(0);
        ((IResource)resource).IsDirty.Should().BeFalse();
        resource.Text.Should().Be("abc");
        resource.Data.ToArray().Should().Equal(data);
    }

    #region Bytes that are not text (issue #264)

    // The first bytes of a state machine in the binary form, as the game stores it under 0x02D5DF13.
    private static readonly byte[] BinaryStateMachine =
        [0x44, 0x41, 0x54, 0x41, 0x01, 0x01, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xD9, 0x54, 0xBE, 0xCE, 0xC5, 0x9D, 0x1C, 0x81];

    public static TheoryData<string, byte[], bool> CanSetTextCases => new()
    {
        { "UTF-8", "<a>é日本語🎮</a>"u8.ToArray(), true },
        { "UTF-8 with a byte-order mark", [0xEF, 0xBB, 0xBF, (byte)'a'], true },
        { "a byte-order mark of UTF-8 only", [0xEF, 0xBB, 0xBF], true },
        { "UTF-8 with control characters", [0x00, 0x01, (byte)'a', 0x7F], true },
        { "UTF-16 LE", [0xFF, 0xFE, (byte)'a', 0x00, 0x3D, 0xD8, 0xAE, 0xDF], true },
        { "UTF-16 BE", [0xFE, 0xFF, 0x00, (byte)'a'], true },
        { "UTF-32 LE", [0xFF, 0xFE, 0x00, 0x00, (byte)'a', 0x00, 0x00, 0x00], true },
        { "UTF-32 BE", [0x00, 0x00, 0xFE, 0xFF, 0x00, 0x00, 0x00, (byte)'a'], true },
        { "a binary state machine", BinaryStateMachine, false },
        { "UTF-8 with one byte that is not valid", [(byte)'a', 0xFF, (byte)'b'], false },
        { "UTF-8 that stops inside a character", [(byte)'a', 0xE6, 0x97], false },
        { "UTF-16 LE with half of a surrogate pair", [0xFF, 0xFE, 0x3D, 0xD8, (byte)'a', 0x00], false },
        { "UTF-16 LE with an odd count of bytes", [0xFF, 0xFE, (byte)'a', 0x00, 0x62], false },
        { "UTF-32 LE with a value above U+10FFFF", [0xFF, 0xFE, 0x00, 0x00, 0x00, 0x00, 0x11, 0x00], false },
    };

    [Theory]
    [MemberData(nameof(CanSetTextCases))]
    public void CanSetText_IsTrueOnlyForBytesThatDecodeWithNoLoss(string what, byte[] data, bool expected)
    {
        var resource = new TextResource(TestKey, data);

        resource.CanSetText.Should().Be(expected, what);
        resource.Data.ToArray().Should().Equal(data, "the question changes nothing");
        ((IResource)resource).IsDirty.Should().BeFalse();
    }

    [Fact]
    public void CanSetText_IsTrueForANewResource()
    {
        var resource = new TextResource(TestKey, ReadOnlyMemory<byte>.Empty);

        resource.CanSetText.Should().BeTrue();
        resource.Text = "a";
        resource.CanSetText.Should().BeTrue();
    }

    [Fact]
    public void SetText_OnBytesThatAreNotText_ThrowsAndChangesNothing()
    {
        var resource = new TextResource(new ResourceKey(0x02D5DF13, 0, 0), BinaryStateMachine);
        int changed = 0;
        resource.Changed += (_, _) => changed++;

        var act = () => resource.Text = resource.Text + "x";

        act.Should().Throw<InvalidOperationException>().WithMessage("*not text*");
        resource.Data.ToArray().Should().Equal(BinaryStateMachine);
        changed.Should().Be(0);
        ((IResource)resource).IsDirty.Should().BeFalse();
    }

    [Fact]
    public void SetText_ToTheSameText_OnBytesThatAreNotText_DoesNotThrow()
    {
        var resource = new TextResource(new ResourceKey(0x02D5DF13, 0, 0), BinaryStateMachine);

        var act = () => resource.Text = resource.Text;

        act.Should().NotThrow("a set of the same value is no change for each property of the wrapper");
        resource.Data.ToArray().Should().Equal(BinaryStateMachine);
    }

    [Fact]
    public void SetHasBom_OnBytesThatAreNotText_ThrowsAndChangesNothing()
    {
        var resource = new TextResource(new ResourceKey(0x02D5DF13, 0, 0), BinaryStateMachine);

        var act = () => resource.HasBom = true;

        act.Should().Throw<InvalidOperationException>().WithMessage("*not text*");
        resource.HasBom.Should().BeFalse();
        resource.Data.ToArray().Should().Equal(BinaryStateMachine);
    }

    [Fact]
    public void RunWriter_OnText_GivesTheStoredBytes_AndChangesNothing()
    {
        byte[] plain = "<a>é日本語🎮</a>\r\n"u8.ToArray();
        byte[] withBom = [0xEF, 0xBB, 0xBF, .. plain];
        foreach (var data in new[] { plain, withBom })
        {
            var resource = new TextResource(TestKey, data);

            var written = WriterCheck.RunWriter(resource);

            written.Should().NotBeNull();
            written!.Value.ToArray().Should().Equal(data);
            ((IResource)resource).IsDirty.Should().BeFalse();
            resource.Data.ToArray().Should().Equal(data);
        }
    }

    [Fact]
    public void RunWriter_OnBytesThatAreNotText_GivesNothing()
    {
        var resource = new TextResource(new ResourceKey(0x02D5DF13, 0, 0), BinaryStateMachine);

        WriterCheck.RunWriter(resource).Should().BeNull("the setters refuse each edit, so no writer runs for these bytes");

        resource.Data.ToArray().Should().Equal(BinaryStateMachine);
    }

    /// <summary>
    /// The writer writes UTF-8. For text in UTF-16 the check therefore shows other bytes than the stored ones: an
    /// edit of such a text changes the encoding of the whole resource. No resource of the game is of this kind.
    /// </summary>
    [Fact]
    public void RunWriter_OnUtf16Text_GivesUtf8()
    {
        byte[] data = [0xFF, 0xFE, (byte)'a', 0x00, (byte)'b', 0x00];
        var resource = new TextResource(TestKey, data);

        var written = WriterCheck.RunWriter(resource);

        written.Should().NotBeNull();
        written!.Value.ToArray().Should().Equal((byte)'a', (byte)'b');
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void RunWriter_AfterAnEdit_GivesNothing_BecauseDataRunsTheWriter()
    {
        var resource = new TextResource(TestKey, "abc"u8.ToArray());
        resource.Text = "abd";

        WriterCheck.RunWriter(resource).Should().BeNull();
        resource.Data.ToArray().Should().Equal("abd"u8.ToArray());
    }

    [Fact]
    public void RunWriter_OnAWrapperWithoutTheInterface_GivesNothing()
    {
        var resource = new SimDataResource(new ResourceKey(0x545AC67A, 0, 0), ReadOnlyMemory<byte>.Empty);

        WriterCheck.RunWriter(resource).Should().BeNull();
    }

    #endregion
}
