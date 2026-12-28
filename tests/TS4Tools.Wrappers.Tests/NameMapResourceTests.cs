using AwesomeAssertions;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.Wrappers.Tests;

public class NameMapResourceTests
{
    private static readonly ResourceKey TestKey = new(0x0166038C, 0, 0);

    [Fact]
    public void CreateEmpty_HasNoEntries()
    {
        var nameMap = new NameMapResource(TestKey, ReadOnlyMemory<byte>.Empty);

        nameMap.Count.Should().Be(0);
        nameMap.Version.Should().Be(NameMapResource.CurrentVersion);
    }

    [Fact]
    public void Add_IncreasesCount()
    {
        var nameMap = new NameMapResource(TestKey, ReadOnlyMemory<byte>.Empty);

        nameMap.Add(0x123456789ABCDEF0, "test_name");

        nameMap.Count.Should().Be(1);
        nameMap.IsDirty.Should().BeTrue();
    }

    [Fact]
    public void TryGetValue_ExistingKey_ReturnsTrue()
    {
        var nameMap = new NameMapResource(TestKey, ReadOnlyMemory<byte>.Empty);
        const ulong hash = 0xABCDEF0123456789;
        const string name = "object_name";
        nameMap.Add(hash, name);

        bool found = nameMap.TryGetValue(hash, out string? result);

        found.Should().BeTrue();
        result.Should().Be(name);
    }

    [Fact]
    public void TryGetValue_NonExistingKey_ReturnsFalse()
    {
        var nameMap = new NameMapResource(TestKey, ReadOnlyMemory<byte>.Empty);

        bool found = nameMap.TryGetValue(0x123, out string? result);

        found.Should().BeFalse();
    }

    [Fact]
    public void Indexer_Set_AddsOrUpdates()
    {
        var nameMap = new NameMapResource(TestKey, ReadOnlyMemory<byte>.Empty);
        const ulong hash = 0x123456789ABCDEF0;

        nameMap[hash] = "first";
        nameMap[hash] = "second";

        nameMap.Count.Should().Be(1);
        nameMap[hash].Should().Be("second");
    }

    [Fact]
    public void Indexer_Get_NonExisting_ThrowsKeyNotFoundException()
    {
        var nameMap = new NameMapResource(TestKey, ReadOnlyMemory<byte>.Empty);

        var act = () => _ = nameMap[0x123];

        act.Should().Throw<KeyNotFoundException>();
    }

    [Fact]
    public void Remove_ExistingKey_ReturnsTrue()
    {
        var nameMap = new NameMapResource(TestKey, ReadOnlyMemory<byte>.Empty);
        const ulong hash = 0x123;
        nameMap.Add(hash, "value");

        bool removed = nameMap.Remove(hash);

        removed.Should().BeTrue();
        nameMap.Count.Should().Be(0);
    }

    [Fact]
    public void Remove_NonExistingKey_ReturnsFalse()
    {
        var nameMap = new NameMapResource(TestKey, ReadOnlyMemory<byte>.Empty);

        bool removed = nameMap.Remove(0x123);

        removed.Should().BeFalse();
    }

    [Fact]
    public void RoundTrip_PreservesData()
    {
        var original = new NameMapResource(TestKey, ReadOnlyMemory<byte>.Empty);
        original.Add(0x1234567890ABCDEF, "first_object");
        original.Add(0xFEDCBA0987654321, "second_object");
        original.Add(0xAAAABBBBCCCCDDDD, "unicode_テスト");

        // Serialize
        var serialized = original.Data;

        // Parse
        var parsed = new NameMapResource(TestKey, serialized);

        parsed.Count.Should().Be(original.Count);
        parsed.Version.Should().Be(original.Version);

        foreach (var (hash, name) in original)
        {
            parsed.TryGetValue(hash, out string? value).Should().BeTrue();
            value.Should().Be(name);
        }
    }

    [Fact]
    public void Parse_ValidData_ReadsCorrectly()
    {
        // Manually construct a minimal valid NameMap
        // Version (1), Count (1), Hash (8 bytes), Length (4), Chars
        var data = new byte[]
        {
            // Version (1)
            0x01, 0x00, 0x00, 0x00,
            // Count (1)
            0x01, 0x00, 0x00, 0x00,
            // Hash
            0xEF, 0xCD, 0xAB, 0x90, 0x78, 0x56, 0x34, 0x12,
            // String length (4)
            0x04, 0x00, 0x00, 0x00,
            // Chars "test" - legacy BinaryReader.ReadChars, UTF-8 (NameMapResource.cs line 61)
            0x74, 0x65, 0x73, 0x74
        };

        var nameMap = new NameMapResource(TestKey, data);

        nameMap.Count.Should().Be(1);
        nameMap.Version.Should().Be(1);
        nameMap.TryGetValue(0x1234567890ABCDEF, out string? name).Should().BeTrue();
        name.Should().Be("test");
    }

    [Fact]
    public void Parse_InvalidVersion_ThrowsException()
    {
        var data = new byte[]
        {
            // Invalid version (99)
            0x63, 0x00, 0x00, 0x00,
            // Count (0)
            0x00, 0x00, 0x00, 0x00
        };

        var act = () => new NameMapResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*version*");
    }

    [Fact]
    public void Parse_TooShort_ThrowsException()
    {
        var data = new byte[] { 0x01, 0x00, 0x00 }; // Only 3 bytes

        var act = () => new NameMapResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*too short*");
    }

    [Fact]
    public void Clear_RemovesAllEntries()
    {
        var nameMap = new NameMapResource(TestKey, ReadOnlyMemory<byte>.Empty);
        nameMap.Add(0x1, "a");
        nameMap.Add(0x2, "b");

        nameMap.Clear();

        nameMap.Count.Should().Be(0);
    }

    [Fact]
    public void ContainsKey_ExistingKey_ReturnsTrue()
    {
        var nameMap = new NameMapResource(TestKey, ReadOnlyMemory<byte>.Empty);
        nameMap.Add(0x123, "value");

        nameMap.ContainsKey(0x123).Should().BeTrue();
    }

    [Fact]
    public void ContainsKey_NonExistingKey_ReturnsFalse()
    {
        var nameMap = new NameMapResource(TestKey, ReadOnlyMemory<byte>.Empty);

        nameMap.ContainsKey(0x123).Should().BeFalse();
    }

    [Fact]
    public void Keys_ReturnsAllKeys()
    {
        var nameMap = new NameMapResource(TestKey, ReadOnlyMemory<byte>.Empty);
        nameMap.Add(0x1, "a");
        nameMap.Add(0x2, "b");
        nameMap.Add(0x3, "c");

        nameMap.Keys.Should().HaveCount(3);
        nameMap.Keys.Should().Contain(0x1UL).And.Contain(0x2UL).And.Contain(0x3UL);
    }

    [Fact]
    public void Values_ReturnsAllValues()
    {
        var nameMap = new NameMapResource(TestKey, ReadOnlyMemory<byte>.Empty);
        nameMap.Add(0x1, "a");
        nameMap.Add(0x2, "b");
        nameMap.Add(0x3, "c");

        nameMap.Values.Should().HaveCount(3);
        nameMap.Values.Should().Contain("a").And.Contain("b").And.Contain("c");
    }

    [Fact]
    public void Enumeration_Works()
    {
        var nameMap = new NameMapResource(TestKey, ReadOnlyMemory<byte>.Empty);
        nameMap.Add(0x1, "one");
        nameMap.Add(0x2, "two");

        var items = nameMap.ToList();

        items.Should().HaveCount(2);
    }

    /// <summary>
    /// Regression (real data, Strings_ENG_US.package): names are UTF-8 chars counted in chars
    /// (legacy BinaryReader.ReadChars / BinaryWriter.Write(char[]), NameMapResource.cs lines 60-61, 75-76),
    /// not UTF-16. The port read 2 bytes per char and threw on every real name map.
    /// </summary>
    [Fact]
    public void Parse_RealLayout_Utf8Names_RoundTrips()
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(1u);
        w.Write(2);
        w.Write(0x0000000062660E01UL);
        w.Write(15);
        w.Write("temp-FTUE-PC-en"u8.ToArray());
        w.Write(0x120000000000E882UL);
        w.Write(5);
        w.Write("caf\u00e9!"u8.ToArray()); // 5 chars, 6 bytes
        var data = ms.ToArray();

        var nameMap = new NameMapResource(TestKey, data);

        nameMap[0x0000000062660E01UL].Should().Be("temp-FTUE-PC-en");
        nameMap[0x120000000000E882UL].Should().Be("caf\u00e9!");
        nameMap.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_EntryCountLargerThanData_ThrowsBeforeAllocating()
    {
        var data = new byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(data, NameMapResource.CurrentVersion);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), 50_000_000);

        var act = () => new NameMapResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*NameMap entry count*");
    }

    /// <summary>
    /// Legacy NameMapResource.cs line 61 adds entries with Dictionary.Add, which throws on a repeated hash. Keeping
    /// the last value would silently drop the first entry on the next save.
    /// </summary>
    [Fact]
    public void Parse_DuplicateHash_Throws()
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(NameMapResource.CurrentVersion);
        w.Write(2);
        w.Write(0x1122334455667788UL);
        w.Write(3);
        w.Write("one"u8.ToArray());
        w.Write(0x1122334455667788UL);
        w.Write(3);
        w.Write("two"u8.ToArray());

        var act = () => new NameMapResource(TestKey, ms.ToArray());

        act.Should().Throw<ResourceFormatException>().WithMessage("*Duplicate NameMap hash*");
    }

    private static byte[] OneEntry(uint version = 1)
    {
        // version, count 1, hash, name length 3, "abc"
        var data = new byte[8 + 12 + 3];
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), 1);
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(8), 0x1122334455667788);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(16), 3);
        "abc"u8.CopyTo(data.AsSpan(20));
        return data;
    }

    [Fact]
    public void Parse_BytesAfterTheLastEntry_AreRefused()
    {
        // s4pi NameMapResource.cs lines 63-64 throws when the position is not the length.
        byte[] data = [.. OneEntry(), 0x00];

        var act = () => new NameMapResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*unexpected bytes*");
    }

    [Fact]
    public void Parse_OneEntryWithNoTrailingBytes_RoundTrips()
    {
        byte[] data = OneEntry();

        var nameMap = new NameMapResource(TestKey, data);

        nameMap[0x1122334455667788].Should().Be("abc");
        nameMap.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_Version2_IsAnUnsupportedVersion()
    {
        // s4pi refuses a version other than 1 (NameMapResource.cs lines 54-56). MorphMaker reads any version.
        var act = () => new NameMapResource(TestKey, OneEntry(version: 2));

        var ex = act.Should().Throw<UnsupportedResourceVersionException>().Which;
        ex.Version.Should().Be(2u);
        ex.MaxSupportedVersion.Should().Be(NameMapResource.CurrentVersion);
    }

    [Fact]
    public void Serialize_NullName_IsRefusedAndNamesTheHash()
    {
        // The reader never gives a null name (it reads a count of chars). The s4pi writer would throw a
        // NullReferenceException at kvp.Value.Length (NameMapResource.cs line 76), and TS4Tools 0.7.0 threw an
        // ArgumentNullException. This writer refuses the state and names the hash.
        var nameMap = new NameMapResource(TestKey, OneEntry());
        nameMap[0x0102] = null!;

        var act = () => nameMap.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("*hash 0x0000000000000102 is null*");
        nameMap[0x0102] = "x";
        new NameMapResource(TestKey, nameMap.Data).Data.ToArray().Should().Equal(nameMap.Data.ToArray());
    }

    // A lone surrogate (half of a UTF-16 pair) has no UTF-8 form. The s4pi writer (NameMapResource.cs lines 70 and
    // 75-77, BinaryWriter.Write(char[]) on new BinaryWriter(stream), .NET Framework 4.0) throws EncoderFallbackException
    // for it, so s4pi does not save the name. Modern .NET stores EF BF BD, and TS4Tools 0.7.0 did that, so "A\uD800"
    // read back as "A\uFFFD". The writer refuses such a name with InvalidOperationException and names the hash, the
    // position and the code.

    [Theory]
    [InlineData(@"A\uD800", 1, "D800")]
    [InlineData(@"\uDC00b", 0, "DC00")]
    public void Serialize_NameWithALoneSurrogate_IsRefusedAndNamesTheHash(string name, int position, string code)
    {
        var nameMap = new NameMapResource(TestKey, ReadOnlyMemory<byte>.Empty);
        nameMap[1] = System.Text.RegularExpressions.Regex.Unescape(name); // an attribute cannot hold half of a pair, so the data holds the escape as text

        var act = () => nameMap.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage(
            $"NameMap name of hash 0x0000000000000001 holds half of a surrogate pair, U+{code} at char {position}*Remove the char or complete the surrogate pair.");
    }

    [Fact]
    public void Serialize_NameWithACompleteSurrogatePair_ReadsBack()
    {
        var nameMap = new NameMapResource(TestKey, ReadOnlyMemory<byte>.Empty);
        nameMap[1] = "A\uD83D\uDE00";

        var reread = new NameMapResource(TestKey, nameMap.Data);

        reread[1].Should().Be("A\U0001F600");
    }

    [Fact]
    public void Parse_InvalidUtf8_GivesU_FFFD_AndSavesWithNoEdit()
    {
        // ED A0 80 is the UTF-8 form of the surrogate U+D800, which UTF-8 does not allow. The reader gives U+FFFD for
        // each byte, as the legacy ReadChars does (NameMapResource.cs line 61). U+FFFD is a valid char, so the writer
        // does not refuse a name that was read.
        byte[] data = [1, 0, 0, 0, 1, 0, 0, 0, 7, 0, 0, 0, 0, 0, 0, 0, 3, 0, 0, 0, 0xED, 0xA0, 0x80];

        var nameMap = new NameMapResource(TestKey, data);

        nameMap[7].Should().Be("\uFFFD\uFFFD\uFFFD");
        var act = () => nameMap.Data;
        act.Should().NotThrow();
    }
}
