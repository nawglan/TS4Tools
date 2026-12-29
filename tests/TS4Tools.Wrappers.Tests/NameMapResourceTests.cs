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
    public void Parse_Version99_IsReadWithTheLayoutOfVersion1_AndKeepsTheVersion()
    {
        // Planned difference from legacy: s4pi refuses a version other than 1 (NameMapResource.cs lines 56-58). TS4
        // MorphMaker reads any version with the same layout and writes it back (NameMap.cs lines 34 and 48).
        var data = new byte[]
        {
            // Version (99)
            0x63, 0x00, 0x00, 0x00,
            // Count (0)
            0x00, 0x00, 0x00, 0x00
        };

        var nameMap = new NameMapResource(TestKey, data);

        nameMap.Version.Should().Be(99u);
        nameMap.Count.Should().Be(0);
        nameMap.Data.ToArray().Should().Equal(data);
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

    // A map with a repeated hash: version 1, 3 entries. 0x1122334455667788 "one", 0x0A "ten", 0x1122334455667788
    // "two". s4pi refuses it (Dictionary.Add, NameMapResource.cs line 61). TS4 MorphMaker keeps the three entries in two
    // lists (NameMap.cs lines 12-13 and 32-44), and its lookups take the first index (NameMap.cs lines 58-84).
    private static readonly byte[] RepeatedHash =
    [
        0x01, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00,
        0x88, 0x77, 0x66, 0x55, 0x44, 0x33, 0x22, 0x11, 0x03, 0x00, 0x00, 0x00, 0x6F, 0x6E, 0x65,
        0x0A, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x74, 0x65, 0x6E,
        0x88, 0x77, 0x66, 0x55, 0x44, 0x33, 0x22, 0x11, 0x03, 0x00, 0x00, 0x00, 0x74, 0x77, 0x6F,
    ];

    private const ulong Repeated = 0x1122334455667788;

    [Fact]
    public void Parse_RepeatedHash_KeepsEveryEntry_AndGivesBackItsBytes()
    {
        var nameMap = new NameMapResource(TestKey, RepeatedHash);

        nameMap.Entries.Should().Equal(
            new KeyValuePair<ulong, string>(Repeated, "one"),
            new KeyValuePair<ulong, string>(0x0A, "ten"),
            new KeyValuePair<ulong, string>(Repeated, "two"));
        nameMap.Data.ToArray().Should().Equal(RepeatedHash);
    }

    [Fact]
    public void DictionaryView_OfARepeatedHash_GivesTheFirstEntry_AsMorphMakerLookupsDo()
    {
        var nameMap = new NameMapResource(TestKey, RepeatedHash);

        nameMap.Count.Should().Be(2);
        nameMap[Repeated].Should().Be("one");
        nameMap.TryGetValue(Repeated, out var name).Should().BeTrue();
        name.Should().Be("one");
        nameMap.Keys.Should().Equal(Repeated, 0x0AUL);
        nameMap.Values.Should().Equal("one", "ten");
        nameMap.Should().Equal(
            new KeyValuePair<ulong, string>(Repeated, "one"),
            new KeyValuePair<ulong, string>(0x0A, "ten"));
        nameMap.Contains(new(Repeated, "one")).Should().BeTrue();
        nameMap.Contains(new(Repeated, "two")).Should().BeFalse("the dictionary view does not show the later entry");
        nameMap.Values.Contains("two").Should().BeFalse();
        var copy = new KeyValuePair<ulong, string>[3];
        nameMap.CopyTo(copy, 1);
        copy.Skip(1).Should().Equal(new KeyValuePair<ulong, string>(Repeated, "one"), new KeyValuePair<ulong, string>(0x0A, "ten"));
    }

    [Fact]
    public void Indexer_SetOfARepeatedHash_ChangesTheFirstEntryOnly_AsMorphMakerSetNameDoes()
    {
        var nameMap = new NameMapResource(TestKey, RepeatedHash);

        nameMap[Repeated] = "uno";

        nameMap[Repeated].Should().Be("uno");
        nameMap.Data.ToArray().Should().Equal(
            0x01, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00,
            0x88, 0x77, 0x66, 0x55, 0x44, 0x33, 0x22, 0x11, 0x03, 0x00, 0x00, 0x00, 0x75, 0x6E, 0x6F,
            0x0A, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x74, 0x65, 0x6E,
            0x88, 0x77, 0x66, 0x55, 0x44, 0x33, 0x22, 0x11, 0x03, 0x00, 0x00, 0x00, 0x74, 0x77, 0x6F);
    }

    [Fact]
    public void Remove_OfARepeatedHash_RemovesEveryEntryWithIt()
    {
        // MorphMaker deleteName (NameMap.cs lines 107-120) removes only the first entry, so "two" would then show as the
        // name of the hash. A dictionary has no key after Remove, so this class removes every entry with the hash.
        var nameMap = new NameMapResource(TestKey, RepeatedHash);

        nameMap.Remove(Repeated).Should().BeTrue();

        nameMap.ContainsKey(Repeated).Should().BeFalse();
        nameMap.Count.Should().Be(1);
        nameMap.Data.ToArray().Should().Equal(
            0x01, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00,
            0x0A, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x74, 0x65, 0x6E);
    }

    [Fact]
    public void RemovePair_OfARepeatedHash_ComparesTheFirstName()
    {
        var nameMap = new NameMapResource(TestKey, RepeatedHash);

        nameMap.Remove(new KeyValuePair<ulong, string>(Repeated, "two")).Should().BeFalse();
        nameMap.Entries.Should().HaveCount(3);
        nameMap.IsDirty.Should().BeFalse();

        nameMap.Remove(new KeyValuePair<ulong, string>(Repeated, "one")).Should().BeTrue();
        nameMap.Entries.Should().ContainSingle().Which.Should().Be(new KeyValuePair<ulong, string>(0x0A, "ten"));
    }

    [Fact]
    public void Add_OfAHashThatTheMapHolds_Throws_AndChangesNothing()
    {
        var nameMap = new NameMapResource(TestKey, RepeatedHash);

        var act = () => nameMap.Add(Repeated, "three");

        act.Should().Throw<ArgumentException>().WithMessage("The NameMap holds an entry with the hash 0x1122334455667788.*");
        nameMap.IsDirty.Should().BeFalse();
        nameMap.Data.ToArray().Should().Equal(RepeatedHash);
    }

    [Fact]
    public void Add_And_IndexerSet_OfANewHash_AddAnEntryAtTheEnd()
    {
        var nameMap = new NameMapResource(TestKey, RepeatedHash);

        nameMap.Add(0x0B, "b");
        nameMap[0x0C] = "c";

        nameMap.Entries.Select(e => e.Key).Should().Equal(Repeated, 0x0AUL, Repeated, 0x0BUL, 0x0CUL);
        nameMap.Keys.Should().Equal(Repeated, 0x0AUL, 0x0BUL, 0x0CUL);
    }

    [Fact]
    public void Remove_ThenAdd_PutsTheNewEntryAtTheEnd()
    {
        // A Dictionary reuses the slot of a removed entry, so TS4Tools 0.7.0 could write the new entry in its place. The
        // list keeps the order of the edits.
        var nameMap = new NameMapResource(TestKey, ReadOnlyMemory<byte>.Empty);
        nameMap.Add(1, "a");
        nameMap.Add(2, "b");
        nameMap.Add(3, "c");

        nameMap.Remove(1);
        nameMap.Add(4, "d");

        nameMap.Keys.Should().Equal(2UL, 3UL, 4UL);
    }

    [Fact]
    public void Enumeration_StopsAfterAnEntryWithANewHashWasAdded()
    {
        var nameMap = new NameMapResource(TestKey, RepeatedHash);

        var act = () =>
        {
            foreach (var (hash, _) in nameMap)
                nameMap[hash + 100] = "x";
        };

        act.Should().Throw<InvalidOperationException>().WithMessage(
            "An entry with a new hash was added to the NameMap while it was enumerated. Add the entries after the loop, or loop over a copy (ToList()).");
    }

    // The three tests below: the map of 0.7.0 was a Dictionary, whose enumerator allows a new value for a key that it
    // holds, Remove and Clear inside a loop. Code written for 0.7.0 renames or removes names in such a loop.
    [Fact]
    public void Enumeration_GoesOnAfterANewNameForAHashOfTheMap_AndGivesTheNewName()
    {
        var nameMap = new NameMapResource(TestKey, RepeatedHash);
        var seen = new List<string>();

        foreach (var (hash, name) in nameMap)
        {
            seen.Add(name);
            nameMap[0x0A] = "TEN";
            nameMap[hash] = name + "!";
        }

        seen.Should().Equal("one", "TEN");
        nameMap.Entries.Select(e => e.Value).Should().Equal("one!", "TEN!", "two");
    }

    [Fact]
    public void Enumeration_GoesOnAfterRemove_AndLeavesOutTheRemovedHash()
    {
        var nameMap = new NameMapResource(TestKey, ReadOnlyMemory<byte>.Empty);
        nameMap.Add(1, "a");
        nameMap.Add(2, "b");
        nameMap.Add(3, "c");
        var seen = new List<ulong>();

        foreach (ulong hash in nameMap.Keys)
        {
            seen.Add(hash);
            if (hash == 1)
                nameMap.Remove(2);
            nameMap.Remove(hash);
        }

        seen.Should().Equal(1UL, 3UL);
        nameMap.Should().BeEmpty();
    }

    [Fact]
    public void Enumeration_EndsAfterClear()
    {
        var nameMap = new NameMapResource(TestKey, RepeatedHash);
        int rounds = 0;

        foreach (var _ in nameMap)
        {
            rounds++;
            nameMap.Clear();
        }

        rounds.Should().Be(1);
        nameMap.Entries.Should().BeEmpty();
    }

    [Fact]
    public void KeysAndValues_AreReadOnlyViewsThatFollowTheEdits()
    {
        var nameMap = new NameMapResource(TestKey, ReadOnlyMemory<byte>.Empty);
        var keys = nameMap.Keys;
        var values = nameMap.Values;

        nameMap.Add(5, "five");

        nameMap.Keys.Should().BeSameAs(keys);
        nameMap.Values.Should().BeSameAs(values);
        keys.Should().Equal(5UL);
        values.Should().Equal("five");
        keys.IsReadOnly.Should().BeTrue();
        var add = () => keys.Add(6);
        add.Should().Throw<NotSupportedException>();
        var remove = () => values.Remove("five");
        remove.Should().Throw<NotSupportedException>();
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
    public void Parse_Version2_IsRead_AndGivesBackItsBytes()
    {
        // s4pi refuses a version other than 1 (NameMapResource.cs lines 56-58). MorphMaker reads any version (NameMap.cs
        // line 34). No game or sample mod name map has another version, so MorphMaker wins (DECISIONS.md D-0024).
        byte[] data = [0x02, 0, 0, 0, 0x01, 0, 0, 0, 0x88, 0x77, 0x66, 0x55, 0x44, 0x33, 0x22, 0x11, 0x03, 0, 0, 0, 0x61, 0x62, 0x63];

        var nameMap = new NameMapResource(TestKey, data);

        nameMap.Version.Should().Be(2u);
        nameMap[0x1122334455667788].Should().Be("abc");
        nameMap.Data.ToArray().Should().Equal(data);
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
