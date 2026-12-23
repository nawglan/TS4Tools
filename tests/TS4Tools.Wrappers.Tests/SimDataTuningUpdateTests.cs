// Source: legacy s4pi and s4pe have no counterpart: legacy does not write a SimData value from its tuning. The cases come
// from the rule of the check (SimDataTuningCheckTests, GitHub issue 295 step 2) and from step 3 of the issue: write the
// scalar values of an existing column that differ, refuse the rest with a reason. The oracle of each written value is
// SimDataXml.FromXml of the same SimData with the expected value: the bytes must be the same.

using AwesomeAssertions;
using Xunit;

namespace TS4Tools.Wrappers.Tests;

public class SimDataTuningUpdateTests
{
    private const uint BuffGroup = 0x0017E8F6; // FNV-24 of "buff"

    private static readonly ResourceKey Key = new(0x545AC67A, BuffGroup, 74074);

    private static readonly SimDataUpdateOptions Partial = new() { AllowPartial = true };

    // ---- helpers (the forms of SimDataTuningCheckTests) ----

    private static string SimDataXmlText(string columns, string values, string extraSchemas = "", string name = "buff_x") => $"""
        <?xml version="1.0" encoding="utf-8"?>
        <SimData version="0x00000101" u="0x00000000">
          <Instances>
            <I name="{name}" schema="S" type="Object">
              {values}
            </I>
          </Instances>
          <Schemas>
            <Schema name="S" schema_hash="0x00000001">
              <Columns>
                {columns}
              </Columns>
            </Schema>
            {extraSchemas}
          </Schemas>
        </SimData>
        """;

    private static byte[] SimData(string columns, string values, string extraSchemas = "", string name = "buff_x") =>
        SimDataXml.FromXml(Encoding.UTF8.GetBytes(SimDataXmlText(columns, values, extraSchemas, name)));

    private static string Column(string name, string type) => $"""<Column name="{name}" type="{type}" flags="0x00000000"/>""";

    private static byte[] OneColumn(string type, string value) =>
        SimData(Column("c", type), $"<T name=\"c\">{value}</T>");

    private static TuningInstance Tuning(string members, string name = "buff_x") =>
        TuningXml.Read(Encoding.UTF8.GetBytes($"""<I c="Buff" i="buff" m="buffs.buff" n="{name}" s="74074">{members}</I>""")).Instances.Single();

    private static SimDataUpdateResult Update(string tuningMembers, byte[] simData, SimDataUpdateOptions? options = null) =>
        SimDataTuningUpdate.Update([Tuning(tuningMembers)], simData, "test", Key, options, TestContext.Current.CancellationToken);

    private static void ShouldUpdate(SimDataUpdateResult result, byte[] expected)
    {
        result.Outcome.Should().Be(SimDataUpdateOutcome.Updated, result.Error ?? string.Join("; ", result.Refused.Select(r => r.Reason)));
        result.Refused.Should().BeEmpty();
        result.NewData.Should().NotBeNull();
        result.NewData!.Should().Equal(expected);
    }

    private static SimDataRefusedCell ShouldRefuse(SimDataUpdateResult result, string path, string reasonPart,
        SimDataRefusalReason? code = null)
    {
        result.Outcome.Should().Be(SimDataUpdateOutcome.Refused, result.Error);
        result.NewData.Should().BeNull();
        var cell = result.Refused.Should().ContainSingle(r => r.Finding.Path == path).Which;
        cell.Reason.Should().Contain(reasonPart);
        if (code is not null)
            cell.ReasonCode.Should().Be(code);
        return cell;
    }

    // ---- what is written ----

    [Theory]
    [InlineData("Boolean", "True", "0", "1")]
    [InlineData("Boolean", "false", "1", "0")]
    [InlineData("Int32", " 3 ", "20", "3")]
    [InlineData("Int8", "-3", "4", "-3")]
    [InlineData("UInt8", "200", "4", "200")]
    [InlineData("Int16", "-300", "4", "-300")]
    [InlineData("UInt16", "60000", "4", "60000")]
    [InlineData("Int32", "3", "20", "3")]
    [InlineData("UInt32", "7", "8", "7")]
    [InlineData("Int64", "-2", "2", "-2")]
    [InlineData("UInt64", "5", "6", "5")]
    [InlineData("UInt64", "18446744073709551615", "6", "18446744073709551615")]
    [InlineData("TableSetReference", "16705", "16706", "16705")]
    [InlineData("Single", "0.15", "1", "0.15")]
    [InlineData("Single", "0.100000001", "1", "0.1")]
    [InlineData("Single", "-2.5e3", "1", "-2500")]
    [InlineData("LocalizationKey", "0x2CBE83D", "0x00000000", "0x02CBE83D")]
    [InlineData("LocalizationKey", "46917693", "0x00000000", "0x02CBE83D")]
    [InlineData("String", "carryObject", "carry", "carryObject")]
    [InlineData("HashedString", "carryObject", "carry", "carryObject")]
    public void Scalar_ThatDiffers_IsWrittenInTheFormOfTheColumn(string type, string tuning, string simData, string written)
    {
        var result = Update($"<T n=\"c\">{tuning}</T>", OneColumn(type, simData));

        ShouldUpdate(result, OneColumn(type, written));
        var cell = result.Updated.Should().ContainSingle().Which;
        cell.Finding.Path.Should().Be("c");
        cell.Finding.Type.Should().Be(type);
        cell.OldValue.Should().Be(simData);
        cell.NewValue.Should().Be(written);
    }

    [Fact]
    public void Text_WithACharacterThatXmlEscapes_IsWrittenAsTheText()
    {
        var result = Update("<T n=\"c\">a &amp; &lt;b&gt;</T>", OneColumn("String", "carry"));

        ShouldUpdate(result, OneColumn("String", "a &amp; &lt;b&gt;"));
        result.Updated.Single().NewValue.Should().Be("a & <b>");
    }

    [Theory]
    [InlineData("UInt32", "-1", "4294967295")]
    [InlineData("UInt8", "-1", "255")]
    [InlineData("UInt64", "-1", "18446744073709551615")]
    [InlineData("Int32", "4294967295", "-1")]
    [InlineData("Int8", "255", "-1")]
    [InlineData("LocalizationKey", "-1", "0xFFFFFFFF")]
    public void Number_WithTheBitsOfAValueOfTheOtherSign_IsWrittenAsTheColumnHoldsIt(string type, string tuning, string written)
    {
        // The check takes -1 and 4294967295 as one value in a 32-bit column, so the update writes the bits.
        var result = Update($"<T n=\"c\">{tuning}</T>", OneColumn(type, type == "LocalizationKey" ? "0x00000005" : "5"));

        ShouldUpdate(result, OneColumn(type, written));
    }

    [Fact]
    public void NoDifference_WritesNothing()
    {
        var result = Update("<T n=\"c\">3</T>", OneColumn("Int32", "3"));

        result.Outcome.Should().Be(SimDataUpdateOutcome.NoDifference);
        result.NewData.Should().BeNull();
        result.Updated.Should().BeEmpty();
        result.Refused.Should().BeEmpty();
        result.Check!.Counts.Agree.Should().Be(2);
    }

    [Fact]
    public void CellInANestedObject_IsWritten()
    {
        const string colorSchema = """
            <Schema name="Color" schema_hash="0x4A938D09">
              <Columns>
                <Column name="a" type="Int32" flags="0x00000000"/>
                <Column name="r" type="Int32" flags="0x00000000"/>
              </Columns>
            </Schema>
            """;
        static byte[] Stored(int r) => SimData(Column("color", "Object") + Column("n", "Int32"),
            $"<U name=\"color\" schema=\"Color\"><T name=\"a\">255</T><T name=\"r\">{r}</T></U><T name=\"n\">7</T>", colorSchema);

        var result = Update("<U n=\"color\"><T n=\"r\">11</T></U><T n=\"n\">7</T>", Stored(10));

        ShouldUpdate(result, Stored(11));
        result.Updated.Single().Finding.Path.Should().Be("color.r");
    }

    [Fact]
    public void CellInAVariantBody_AndAnEnabledOptionalValue_AreWritten()
    {
        const string bodySchema = """
            <Schema name="Body" schema_hash="0x00000002">
              <Columns>
                <Column name="x" type="Int32" flags="0x00000000"/>
              </Columns>
            </Schema>
            """;
        uint custom = SimDataTuningCheck.Fnv32Lower("custom");
        byte[] Stored(int x, string key) => SimData(Column("v", "Variant") + Column("c", "LocalizationKey"),
            $"<V name=\"v\" variant=\"0x{custom:X8}\" schema=\"Body\"><T name=\"x\">{x}</T></V><T name=\"c\">{key}</T>", bodySchema);

        var result = Update("<V n=\"v\" t=\"custom\"><U n=\"custom\"><T n=\"x\">6</T></U></V>"
            + "<V n=\"c\" t=\"enabled\"><T n=\"enabled\">0x1</T></V>", Stored(5, "0xC66DA233"));

        ShouldUpdate(result, Stored(6, "0x00000001"));
        result.Updated.Select(u => u.Finding.Path).Should().Equal("v/custom.x", "c");
    }

    private static byte[] Numbers(params int[] values) =>
        SimData(Column("list", "Vector"), "<L name=\"list\">" + string.Concat(values.Select(v => $"<T type=\"Int32\">{v}</T>")) + "</L>");

    private static string TuningList(params int[] values) =>
        "<L n=\"list\">" + string.Concat(values.Select(v => $"<T>{v}</T>")) + "</L>";

    [Fact]
    public void CellInAListItemPairedInItsPlace_IsWritten()
    {
        var result = Update(TuningList(1, 2, 3), Numbers(1, 2, 4));

        ShouldUpdate(result, Numbers(1, 2, 3));
        result.Updated.Single().Finding.Path.Should().Be("list[2]");
    }

    [Fact]
    public void CellInAListWhoseItemsMoved_IsRefused()
    {
        // The check pairs tuning 1 with SimData item 2 and tuning 2 with the left-over 9. A write of 2 into the place
        // of 9 would make the list a list in another order, which the check does not count as a difference.
        var result = Update(TuningList(1, 2, 3), Numbers(3, 9, 1));

        ShouldRefuse(result, "list[1]", "items in other places", SimDataRefusalReason.MovedList);
    }

    [Fact]
    public void ListOfAnotherLength_IsRefused() =>
        ShouldRefuse(Update(TuningList(1, 2), Numbers(1, 2, 3)), "list", "does not add or remove items", SimDataRefusalReason.ItemCount)
            .Finding.Type.Should().Be("Vector length");

    [Fact]
    public void ListItemsThatNoOrderMatches_AreRefused()
    {
        const string animalSchema = """
            <Schema name="Animal" schema_hash="0x00000005">
              <Columns>
                <Column name="count" type="Int32" flags="0x00000000"/>
                <Column name="kind" type="Int64" flags="0x00000000"/>
              </Columns>
            </Schema>
            """;
        var simData = SimData(Column("list", "Vector"), "<L name=\"list\">" + string.Concat(new[] { (1, 5), (2, 3), (3, 8) }.Select(i =>
            $"<U type=\"Object\" schema=\"Animal\"><T name=\"count\">{i.Item2}</T><T name=\"kind\">{i.Item1}</T></U>")) + "</L>", animalSchema);
        var tuning = "<L n=\"list\">" + string.Concat(new[] { ("SHEEP", 3), ("GOAT", 5), ("COW", 7) }.Select(i =>
            $"<U><E n=\"kind\">{i.Item1}</E><T n=\"count\">{i.Item2}</T></U>")) + "</L>";

        ShouldRefuse(Update(tuning, simData), "list", "no order of them agrees", SimDataRefusalReason.ItemOrder).Finding.Type.Should().Be("Vector items");
    }

    [Fact]
    public void VariantChoice_IsRefused()
    {
        uint choice = SimDataTuningCheck.Fnv32Lower("globally");
        var simData = SimData(Column("v", "Variant"), $"<V name=\"v\" variant=\"0x{choice:X8}\"/>");

        ShouldRefuse(Update("<V n=\"v\" t=\"locally\" />", simData), "v", "another option of the variant", SimDataRefusalReason.VariantOption);
    }

    [Fact]
    public void ResourceKey_IsRefused() =>
        ShouldRefuse(Update("<T n=\"c\">2f7d0004:00000000:30f0846c783606f9</T>",
            OneColumn("ResourceKey", "00B2D882-00000000-30F0846C783606F8")), "c", "resource key", SimDataRefusalReason.ResourceKey);

    // Texts in a reference column that the update does not hash: a text with the form of a number, a number larger
    // than 64 bits, a text with a '.', a path separator or a drive colon (get_resource_key can hash only a part of it),
    // a text with white space around it (the check removes it), a text that is not printable ASCII, and a text with
    // the prefix of a number in another base.
    [Theory]
    [InlineData("+5", SimDataRefusalReason.FormNotWritten, "so it has the form of a number, and the update does not write it as a name")]
    [InlineData("1_000", SimDataRefusalReason.FormNotWritten, "so it has the form of a number, and the update does not write it as a name")]
    [InlineData("\uFF15", SimDataRefusalReason.FormNotWritten, "so it has the form of a number, and the update does not write it as a name")]
    [InlineData("\u0663", SimDataRefusalReason.FormNotWritten, "so it has the form of a number, and the update does not write it as a name")]
    [InlineData("\U0001D7CE", SimDataRefusalReason.FormNotWritten, "so it has the form of a number, and the update does not write it as a name")]
    [InlineData("18446744073709551616", SimDataRefusalReason.OutOfRange, "outside the range of the column")]
    [InlineData("99999999999999999999", SimDataRefusalReason.OutOfRange, "outside the range of the column")]
    [InlineData("mymod:slot.v2", SimDataRefusalReason.FormNotWritten, "has a '.', a path separator or a drive colon")]
    [InlineData("a/b", SimDataRefusalReason.FormNotWritten, "has a '.', a path separator or a drive colon")]
    [InlineData("a\\b", SimDataRefusalReason.FormNotWritten, "has a '.', a path separator or a drive colon")]
    [InlineData("x:slot", SimDataRefusalReason.FormNotWritten, "has a '.', a path separator or a drive colon")]
    [InlineData(" buff_Dust_Clean_FreshNFrisky\n", SimDataRefusalReason.FormNotWritten, "white space around it")]
    [InlineData("buff_Dust_Clean_FreshNFrisky\u00A0", SimDataRefusalReason.FormNotWritten, "white space around it")]
    [InlineData("buff_Caf\u00E9", SimDataRefusalReason.FormNotWritten, "only from printable ASCII characters")]
    [InlineData("buff_a\nb", SimDataRefusalReason.FormNotWritten, "only from printable ASCII characters")]
    [InlineData("0b101", SimDataRefusalReason.FormNotWritten, "starts with 0x, 0b or 0o")]
    [InlineData("0o17", SimDataRefusalReason.FormNotWritten, "starts with 0x, 0b or 0o")]
    [InlineData("0x1FFFFFFFFFFFFFFFFFF", SimDataRefusalReason.FormNotWritten, "starts with 0x, 0b or 0o")]
    [InlineData("0x", SimDataRefusalReason.FormNotWritten, "starts with 0x, 0b or 0o")]
    [InlineData("-0B1", SimDataRefusalReason.FormNotWritten, "starts with 0x, 0b or 0o")]
    public void ReferenceTextThatIsNoPlainName_IsRefused(string text, SimDataRefusalReason code, string reasonPart)
    {
        foreach (string type in new[] { "UInt64", "TableSetReference" })
            ShouldRefuse(Update($"<T n=\"c\">{text}</T>", OneColumn(type, "12")), "c", reasonPart, code);
    }

    // The whole sentence of each refusal of a reference name: the property that the rule tests, what the update does,
    // and a next step, with no statement about what the game does with this exact text except with "can". 0x1F, -0x1F
    // and 0X1f are numbers for the check, so no FNV-64 number stands beside the tuning value and the parenthesis is
    // left out. The texts were checked with Python 3.7.17 and get_resource_key (resources.py lines 254-265).
    [Theory]
    [InlineData("+5", "'+5' has only digits, '+', '-', '_', white space and control characters, so it has the form of a "
        + "number, and the update does not write it as a name: write the instance number of the resource in "
        + "plain decimal digits in the tuning, or change the SimData by hand (the FNV-64 number beside the "
        + "tuning value is the hash of the text, which the update does not write for this text)")]
    [InlineData(" +5", "' +5' has only digits, '+', '-', '_', white space and control characters, so it has the form of a "
        + "number, and the update does not write it as a name: write the instance number of the resource in "
        + "plain decimal digits in the tuning, or change the SimData by hand (the FNV-64 number beside the "
        + "tuning value is the hash of the text, which the update does not write for this text)")]
    [InlineData("1 2", "'1 2' has only digits, '+', '-', '_', white space and control characters, so it has the form of a "
        + "number, and the update does not write it as a name: write the instance number of the resource in "
        + "plain decimal digits in the tuning, or change the SimData by hand (the FNV-64 number beside the "
        + "tuning value is the hash of the text, which the update does not write for this text)")]
    [InlineData("5-5", "'5-5' has only digits, '+', '-', '_', white space and control characters, so it has the form of a "
        + "number, and the update does not write it as a name: write the instance number of the resource in "
        + "plain decimal digits in the tuning, or change the SimData by hand (the FNV-64 number beside the "
        + "tuning value is the hash of the text, which the update does not write for this text)")]
    [InlineData("0b101", "'0b101' starts with 0x, 0b or 0o after optional white space and an optional + or -, the prefix of a "
        + "number in another base, and the update does not tell such a number from a name that starts so, so it"
        + " does not write the text as a name, and it writes a number only from plain decimal digits: write the"
        + " instance number of the resource in plain decimal digits in the tuning, or change the SimData by "
        + "hand (the FNV-64 number beside the tuning value is the hash of the text, which the update does not "
        + "write for this text)")]
    [InlineData("0x1F", "'0x1F' starts with 0x, 0b or 0o after optional white space and an optional + or -, the prefix of a "
        + "number in another base, and the update does not tell such a number from a name that starts so, so it"
        + " does not write the text as a name, and it writes a number only from plain decimal digits: write the"
        + " instance number of the resource in plain decimal digits in the tuning, or change the SimData by "
        + "hand")]
    [InlineData("-0x1F", "'-0x1F' starts with 0x, 0b or 0o after optional white space and an optional + or -, the prefix of a "
        + "number in another base, and the update does not tell such a number from a name that starts so, so it"
        + " does not write the text as a name, and it writes a number only from plain decimal digits: write the"
        + " instance number of the resource in plain decimal digits in the tuning, or change the SimData by "
        + "hand")]
    [InlineData("0X1f", "'0X1f' starts with 0x, 0b or 0o after optional white space and an optional + or -, the prefix of a "
        + "number in another base, and the update does not tell such a number from a name that starts so, so it"
        + " does not write the text as a name, and it writes a number only from plain decimal digits: write the"
        + " instance number of the resource in plain decimal digits in the tuning, or change the SimData by "
        + "hand")]
    [InlineData("0xylo", "'0xylo' starts with 0x, 0b or 0o after optional white space and an optional + or -, the prefix of a "
        + "number in another base, and the update does not tell such a number from a name that starts so, so it"
        + " does not write the text as a name, and it writes a number only from plain decimal digits: write the"
        + " instance number of the resource in plain decimal digits in the tuning, or change the SimData by "
        + "hand (the FNV-64 number beside the tuning value is the hash of the text, which the update does not "
        + "write for this text)")]
    [InlineData(" 0x1F ", "' 0x1F ' starts with 0x, 0b or 0o after optional white space and an optional + or -, the prefix of a"
        + " number in another base, and the update does not tell such a number from a name that starts so, so "
        + "it does not write the text as a name, and it writes a number only from plain decimal digits: write "
        + "the instance number of the resource in plain decimal digits in the tuning, or change the SimData by "
        + "hand")]
    [InlineData(" 0b101", "' 0b101' starts with 0x, 0b or 0o after optional white space and an optional + or -, the prefix of a"
        + " number in another base, and the update does not tell such a number from a name that starts so, so "
        + "it does not write the text as a name, and it writes a number only from plain decimal digits: write "
        + "the instance number of the resource in plain decimal digits in the tuning, or change the SimData by "
        + "hand (the FNV-64 number beside the tuning value is the hash of the text, which the update does not "
        + "write for this text)")]
    [InlineData("0x1F\u3000", "'0x1F\u3000' starts with 0x, 0b or 0o after optional white space and an optional + or -, the prefix "
        + "of a number in another base, and the update does not tell such a number from a name that starts so, "
        + "so it does not write the text as a name, and it writes a number only from plain decimal digits: "
        + "write the instance number of the resource in plain decimal digits in the tuning, or change the "
        + "SimData by hand")]
    [InlineData(" slot ", "' slot ' has white space around it, which the check removes before it hashes the name, and the "
        + "update writes the hash of a name only from a text with none: remove the white space in the tuning")]
    [InlineData(" a/b", "' a/b' has white space around it, which the check removes before it hashes the name, and the update "
        + "writes the hash of a name only from a text with none: remove the white space in the tuning")]
    [InlineData("a.b ", "'a.b ' has white space around it, which the check removes before it hashes the name, and the update "
        + "writes the hash of a name only from a text with none: remove the white space in the tuning")]
    [InlineData("buff_Caf\u00E9", "'buff_Caf\u00E9' has a character that is not printable ASCII, and the update writes the hash of a "
        + "name only from printable ASCII characters, because the names of the game data have only those: write"
        + " the instance number of the resource in plain decimal digits in the tuning, or change the SimData by"
        + " hand (the FNV-64 number beside the tuning value is the hash of the text, which the update does not "
        + "write for this text)")]
    [InlineData("a/b", "'a/b' has a '.', a path separator or a drive colon, and the game's reader for a reference name "
        + "(get_resource_key) can hash only a part of such a text, so the update does not write the hash of the"
        + " whole text: write the instance number of the resource in plain decimal digits in the tuning, or "
        + "change the SimData by hand (the FNV-64 number beside the tuning value is the hash of the text, which"
        + " the update does not write for this text)")]
    [InlineData(".abc", "'.abc' has a '.', a path separator or a drive colon, and the game's reader for a reference name "
        + "(get_resource_key) can hash only a part of such a text, so the update does not write the hash of the"
        + " whole text: write the instance number of the resource in plain decimal digits in the tuning, or "
        + "change the SimData by hand (the FNV-64 number beside the tuning value is the hash of the text, which"
        + " the update does not write for this text)")]
    public void ReferenceTextThatIsNoPlainName_GivesOneSentenceWithTheNextStep(string text, string sentence)
    {
        foreach (string type in new[] { "UInt64", "TableSetReference" })
        {
            ShouldRefuse(Update($"<T n=\"c\">{text}</T>", OneColumn(type, "12")), "c", sentence, SimDataRefusalReason.FormNotWritten)
                .Reason.Should().Be(sentence);
        }
    }

    [Theory]
    [InlineData("0x1F")]
    [InlineData("-0x1F")]
    [InlineData(" 0x1F ")]
    public void PrefixInAColumnThatIsNoReference_KeepsTheGeneralSentence(string text) =>
        ShouldRefuse(Update($"<T n=\"c\">{text}</T>", OneColumn("Int32", "12")), "c",
            "the update writes a number only from decimal digits with an optional '-', no leading zero and only ASCII white space around them",
            SimDataRefusalReason.FormNotWritten);

    [Theory]
    [InlineData("+5", true)]
    [InlineData(" -0_1 ", true)]
    [InlineData("\u3000\uFF15", true)]
    [InlineData("\u001C5", true)]
    [InlineData("1 2", true)]
    [InlineData("5-5", true)]
    [InlineData("-", false)]
    [InlineData("_", false)]
    [InlineData("slot_1", false)]
    [InlineData("", false)]
    // Samples only. The full list was checked once with a probe: python3 3.7.17 on this machine (Unicode 11.0.0, the
    // version of the game) listed every code point that int() reads as one character (610) and every character that
    // str.isspace() takes (29), and the same rule code refused all 19,520 texts made from them (d, +d, -d_d, and
    // <space>-d<space>).
    public void IntCanRead_Samples(string text, bool expected) =>
        GameText.IntCanRead(text).Should().Be(expected);

    // The FNV-64 hash of the lower-case name: slot_OvenCook has the high bit set by the hash itself,
    // buff_Dust_Clean_FreshNFrisky has it clear. The update writes the plain hash and never adds or clears the bit.
    [Theory]
    [InlineData("TableSetReference", "slot_OvenCook", "11606974341266322546")]
    [InlineData("UInt64", "slot_OvenCook", "11606974341266322546")]
    [InlineData("TableSetReference", "buff_Dust_Clean_FreshNFrisky", "3114134875984001044")]
    [InlineData("UInt64", "buff_Dust_Clean_FreshNFrisky", "3114134875984001044")]
    [InlineData("UInt64", "BUFF_DUST_CLEAN_FRESHNFRISKY", "3114134875984001044")]
    [InlineData("UInt64", "puheadModifier_ Ears_RotateIn", "2325989768875208646")]
    public void ReferenceGivenAsAName_IsWrittenAsThePlainHash(string type, string name, string hash)
    {
        SimDataTuningCheck.Fnv64Lower(name.Trim()).ToString(CultureInfo.InvariantCulture).Should().Be(hash);

        var result = Update($"<T n=\"c\">{name}</T>", OneColumn(type, "12"));

        ShouldUpdate(result, OneColumn(type, hash));
        var cell = result.Updated.Should().ContainSingle().Which;
        cell.OldValue.Should().Be("12");
        cell.NewValue.Should().Be(hash);
    }

    [Fact]
    public void ReferenceGivenAsAName_WithTheHashAndTheHighBitAdded_AgreesAndIsNotChanged()
    {
        // The check takes the hash with the high bit added as agreeing (it reads mods): there is no difference, so the
        // update does not change the cell.
        ulong added = SimDataTuningCheck.Fnv64Lower("buff_Dust_Clean_FreshNFrisky") | (1UL << 63);
        var simData = OneColumn("UInt64", added.ToString(CultureInfo.InvariantCulture));

        var result = Update("<T n=\"c\">buff_Dust_Clean_FreshNFrisky</T>", simData);

        result.Outcome.Should().Be(SimDataUpdateOutcome.NoDifference, result.Error);
        result.NewData.Should().BeNull();
    }

    [Fact]
    public void ReferenceGivenAsAName_InAListItem_IsWritten_AndNoOtherByteChanges()
    {
        static byte[] Stored(string second) => SimData(Column("list", "Vector") + Column("n", "Int32"),
            $"<L name=\"list\"><T type=\"UInt64\">11606974341266322546</T><T type=\"UInt64\">{second}</T></L><T name=\"n\">7</T>");

        var result = Update("<L n=\"list\"><T>slot_OvenCook</T><T>buff_Dust_Clean_FreshNFrisky</T></L><T n=\"n\">7</T>", Stored("5"));

        ShouldUpdate(result, Stored("3114134875984001044"));
        result.Updated.Single().Finding.Path.Should().Be("list[1]");
        var before = Encoding.UTF8.GetString(SimDataXml.ToXml(Stored("5"))).Split('\n');
        var after = Encoding.UTF8.GetString(SimDataXml.ToXml(result.NewData!)).Split('\n');
        Enumerable.Range(0, before.Length).Where(i => before[i] != after[i]).Should().ContainSingle();
    }

    [Theory]
    [InlineData("Int8", "300")]
    [InlineData("Int8", "-129")]
    [InlineData("UInt8", "-200")]
    [InlineData("Int32", "4294967296")]
    [InlineData("LocalizationKey", "0x100000000")]
    public void NumberOutsideTheRangeOfTheColumn_IsRefused(string type, string tuning) =>
        ShouldRefuse(Update($"<T n=\"c\">{tuning}</T>", OneColumn(type, type == "LocalizationKey" ? "0x00000001" : "1")), "c",
            "outside the range of the column", SimDataRefusalReason.OutOfRange);

    [Fact]
    public void FloatThatDoesNotFitInASingle_IsRefused() =>
        ShouldRefuse(Update("<T n=\"c\">1e39</T>", OneColumn("Single", "1")), "c", "does not fit in a 32-bit float", SimDataRefusalReason.OutOfRange);

    [Fact]
    public void PartOfAVectorOfFloats_IsRefused() =>
        ShouldRefuse(Update("<U n=\"c\"><T n=\"x\">1</T><T n=\"y\">0.25</T></U>", OneColumn("Float3", "1,0.5,2")), "c.y",
            "vector of floats", SimDataRefusalReason.FloatVector);

    [Theory]
    [InlineData("Boolean", "1", "0", SimDataRefusalReason.GameDoesNotRead, "uses its default for '1'")]
    [InlineData("Boolean", "0", "1", SimDataRefusalReason.GameDoesNotRead, "uses its default for '0'")]
    [InlineData("Boolean", " True ", "0", SimDataRefusalReason.GameDoesNotRead, "uses its default for ' True '")]
    [InlineData("Int32", "True", "20", SimDataRefusalReason.FormNotWritten, "refuses 'True' with and without base 0")]
    [InlineData("UInt32", "False", "20", SimDataRefusalReason.FormNotWritten, "refuses 'False' with and without base 0")]
    [InlineData("Int64", "True", "2", SimDataRefusalReason.FormNotWritten, "refuses 'True' with and without base 0")]
    [InlineData("UInt64", "False", "6", SimDataRefusalReason.FormNotWritten, "the column is a reference, and the check reads 'False' as 1 or 0")]
    [InlineData("TableSetReference", "True", "6", SimDataRefusalReason.FormNotWritten, "give the number or the name of the reference in the tuning")]
    [InlineData("UInt64", " True ", "6", SimDataRefusalReason.FormNotWritten, "the column is a reference")]
    [InlineData("UInt64", "007", "6", SimDataRefusalReason.FormNotWritten, "does not write '007'")]
    [InlineData("Int32", "-0x10", "20", SimDataRefusalReason.FormNotWritten, "does not write '-0x10'")]
    [InlineData("Int32", "\u00A05", "20", SimDataRefusalReason.FormNotWritten, "does not write")]
    [InlineData("Int32", "007", "20", SimDataRefusalReason.FormNotWritten, "does not write '007'")]
    [InlineData("Int32", "0x10", "20", SimDataRefusalReason.FormNotWritten, "does not write '0x10'")]
    [InlineData("UInt64", "0x10", "6", SimDataRefusalReason.FormNotWritten, "'0x10' starts with 0x, 0b or 0o after optional white space and an optional + or -, the prefix of a number in another base")]
    [InlineData("TableSetReference", "0x10", "6", SimDataRefusalReason.FormNotWritten, "'0x10' starts with 0x, 0b or 0o after optional white space and an optional + or -, the prefix of a number in another base")]
    [InlineData("LocalizationKey", "007", "0x00000000", SimDataRefusalReason.FormNotWritten, "does not write '007'")]
    [InlineData("Single", "nan", "1", SimDataRefusalReason.FormNotWritten, "does not write 'nan'")]
    [InlineData("Single", "Infinity", "1", SimDataRefusalReason.FormNotWritten, "does not write 'Infinity'")]
    public void TextThatTheUpdateDoesNotWrite_IsRefused(string type, string tuning, string simData, SimDataRefusalReason code,
        string reasonPart)
    {
        // GameDoesNotRead: a tunable of type bool reads with BoolWrapper (tunable.py line 57, tunable_base.py lines
        // 240-255) and uses its default for any other text (tunable.py lines 132-151).
        // True and False in a reference column: the check compares them with 1 and 0, so a hash would not agree.
        // FormNotWritten: any other text that is not in the one plain form of the column type. The game scripts do
        // not say which tunable class stands in which column type, so that sentence claims nothing about the game.
        // The check still reads all these texts, so it finds the difference.
        var check = SimDataTuningCheck.Compare([Tuning($"<T n=\"c\">{tuning}</T>")], OneColumn(type, simData), "test", Key);
        check.Counts.Differ.Should().Be(1, "the check reads the text as a value");

        ShouldRefuse(Update($"<T n=\"c\">{tuning}</T>", OneColumn(type, simData)), "c", reasonPart, code);
    }

    [Theory]
    [InlineData("Int32", "+5", "20")]
    [InlineData("Int32", "1_000", "20")]
    public void TextThatTheCheckDoesNotRead_IsNotWritten(string type, string tuning, string simData)
    {
        // Python reads both (int('+5') is 5, int('1_000') is 1000), but the check does not judge them, so there is no
        // difference to write.
        var check = SimDataTuningCheck.Compare([Tuning($"<T n=\"c\">{tuning}</T>")], OneColumn(type, simData), "test", Key);
        check.Counts.Differ.Should().Be(0);

        var result = Update($"<T n=\"c\">{tuning}</T>", OneColumn(type, simData));
        result.Outcome.Should().Be(SimDataUpdateOutcome.NoDifference);
        result.NewData.Should().BeNull();
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("TRUE", true)]
    [InlineData("t", true)]
    [InlineData("False", false)]
    [InlineData("f", false)]
    [InlineData("1", null)]
    [InlineData(" True", null)]
    [InlineData("True ", null)]
    [InlineData("yes", null)]
    public void GameText_Boolean_TakesOnlyWhatBoolWrapperTakes(string text, bool? value) =>
        GameText.Boolean(text).Should().Be(value);

    [Theory]
    [InlineData("5", true, true)]
    [InlineData(" -5\n", true, true)]
    [InlineData("0", true, true)]
    [InlineData("-0", true, true)]
    [InlineData("007", false, false)]
    [InlineData("0x10", false, true)]
    [InlineData("-0X1f", false, true)]
    [InlineData("0x", false, false)]
    [InlineData("+5", false, false)]
    [InlineData("1_000", false, false)]
    [InlineData("True", false, false)]
    [InlineData("\u00A05", false, false)]
    [InlineData("", false, false)]
    public void GameText_Integers(string text, bool decimalForm, bool base0)
    {
        GameText.Integer(text).Should().Be(decimalForm);
        GameText.IntegerBase0(text).Should().Be(base0);
    }

    [Theory]
    [InlineData("0.15", true)]
    [InlineData(" -2.5e3 ", true)]
    [InlineData("1.", true)]
    [InlineData(".5", true)]
    [InlineData("+1E-3", true)]
    [InlineData(".", false)]
    [InlineData("1e", false)]
    [InlineData("1,5", false)]
    [InlineData("inf", false)]
    [InlineData("NaN", false)]
    [InlineData("Infinity", false)]
    [InlineData("1_0", false)]
    [InlineData("0x10", false)]
    public void GameText_Float(string text, bool read) => GameText.Float(text).Should().Be(read);

    // ---- the instance name ----

    [Fact]
    public void InstanceName_ThatIsNotTheTuningName_IsWritten()
    {
        var result = SimDataTuningUpdate.Update([Tuning("<T n=\"c\">2</T>", name: "buff_new")], OneColumn("Int32", "1"), "test", Key,
            cancellationToken: TestContext.Current.CancellationToken);

        ShouldUpdate(result, SimData(Column("c", "Int32"), "<T name=\"c\">2</T>", name: "buff_new"));
        result.Updated.Select(u => (u.Finding.Path, u.OldValue, u.NewValue)).Should().Equal(("(name)", "buff_x", "buff_new"), ("c", "1", "2"));
    }

    // ---- all or nothing ----

    private static byte[] IntAndKey(int value, string key) =>
        SimData(Column("k", "ResourceKey") + Column("n", "Int32"), $"<T name=\"k\">{key}</T><T name=\"n\">{value}</T>");

    private const string IntAndKeyTuning = "<T n=\"n\">3</T><T n=\"k\">2f7d0004:00000000:0000000000000002</T>";

    [Fact]
    public void OneRefusedDifference_StopsTheWholeSimData_ByDefault()
    {
        var result = Update(IntAndKeyTuning, IntAndKey(1, "00B2D882-00000000-0000000000000001"));

        ShouldRefuse(result, "k", "resource key");
        result.Updated.Should().ContainSingle().Which.Finding.Path.Should().Be("n");
        result.Refused.Should().ContainSingle();
    }

    [Fact]
    public void AllowPartial_WritesWhatItCan_AndListsTheRefusedDifferences()
    {
        var result = Update(IntAndKeyTuning, IntAndKey(1, "00B2D882-00000000-0000000000000001"), Partial);

        result.Outcome.Should().Be(SimDataUpdateOutcome.Refused);
        result.NewData!.Should().Equal(IntAndKey(3, "00B2D882-00000000-0000000000000001"));
        result.Updated.Should().ContainSingle().Which.Finding.Path.Should().Be("n");
        result.Refused.Should().ContainSingle().Which.Finding.Path.Should().Be("k");
    }

    [Fact]
    public void AllowPartial_WithNothingToWrite_WritesNothing()
    {
        var result = Update("<T n=\"c\">2f7d0004:00000000:30f0846c783606f9</T>",
            OneColumn("ResourceKey", "00B2D882-00000000-30F0846C783606F8"), Partial);

        result.Outcome.Should().Be(SimDataUpdateOutcome.Refused);
        result.NewData.Should().BeNull();
    }

    // ---- the bytes outside the written cells ----

    [Fact]
    public void Write_ChangesOnlyTheLineOfTheCellInTheXmlForm()
    {
        var columns = Column("a", "Int32") + Column("b", "String") + Column("c", "Single") + Column("d", "Vector");
        const string values = "<T name=\"a\">1</T><T name=\"b\">text</T><T name=\"c\">0.5</T>"
            + "<L name=\"d\"><T type=\"UInt32\">7</T><T type=\"UInt32\">8</T></L>";
        var simData = SimData(columns, values);

        var result = Update("<T n=\"a\">1</T><T n=\"b\">text</T><T n=\"c\">0.75</T><L n=\"d\"><T>7</T><T>8</T></L>", simData);

        result.Outcome.Should().Be(SimDataUpdateOutcome.Updated, result.Error);
        var before = Encoding.UTF8.GetString(SimDataXml.ToXml(simData)).Split('\n');
        var after = Encoding.UTF8.GetString(SimDataXml.ToXml(result.NewData!)).Split('\n');
        after.Length.Should().Be(before.Length);
        var changed = Enumerable.Range(0, before.Length).Where(i => before[i] != after[i]).ToList();
        changed.Should().ContainSingle();
        before[changed[0]].Trim().Should().Be("<T name=\"c\">0.5</T>");
        after[changed[0]].Trim().Should().Be("<T name=\"c\">0.75</T>");
    }

    [Fact]
    public void SimDataInTheXmlForm_GivesBinaryData()
    {
        var xml = Encoding.UTF8.GetBytes(SimDataXmlText(Column("c", "Int32"), "<T name=\"c\">20</T>"));

        var result = Update("<T n=\"c\">3</T>", xml);

        ShouldUpdate(result, OneColumn("Int32", "3"));
    }

    [Fact]
    public void SimDataWhoseXmlFormDoesNotGiveBackTheSameBytes_IsRefusedAsAWhole()
    {
        // A text of only white space: the reader of the tree drops it, so a write would store an empty text.
        var simData = SimData(Column("s", "String") + Column("n", "Int32"), "<T name=\"s\"> </T><T name=\"n\">1</T>");
        SimDataXml.TryToExactXml(simData, out _).Should().BeTrue("the exact XML form keeps the white space");

        var result = Update("<T n=\"n\">3</T>", simData, Partial);

        ShouldRefuse(result, "n", "does not give back the same bytes", SimDataRefusalReason.NotExact);
        result.Updated.Should().BeEmpty();
    }

    // ---- the size of the edited XML ----

    [Fact]
    public void Text_ThatWouldMakeTheXmlLargerThanTheLimit_IsRefused()
    {
        // The tuning reader takes a text of up to 32 MiB, and the encoder data of up to 100 MB. The update has its own
        // limit of 8 MiB for the edited XML, which it checks before it changes the document.
        string large = new('a', SimDataTuningUpdate.MaxEditedXmlBytes);

        var result = Update($"<T n=\"c\">{large}</T>", OneColumn("String", "carry"));

        ShouldRefuse(result, "c", "the limit of 8,388,608 bytes");
    }

    [Fact]
    public void Texts_WhoseSumPassesTheLimit_AreRefusedFromTheFirstThatPassesIt()
    {
        string half = new('b', (SimDataTuningUpdate.MaxEditedXmlBytes / 2) + 1);
        var simData = SimData(Column("a", "String") + Column("b", "String"), "<T name=\"a\">x</T><T name=\"b\">y</T>");

        var result = Update($"<T n=\"a\">{half}</T><T n=\"b\">{half}</T>", simData, Partial);

        result.Updated.Should().ContainSingle().Which.Finding.Path.Should().Be("a");
        result.Refused.Should().ContainSingle().Which.Reason.Should().Contain("would pass the limit");
        result.Refused.Single().ReasonCode.Should().Be(SimDataRefusalReason.XmlSizeLimit);
        result.NewData.Should().NotBeNull();
    }

    [Fact]
    public void EscapedCharacters_CountFiveBytesMoreEach()
    {
        // 1.7 million '&' are 1.7 MB of UTF-8, below the limit. Each is written as &amp; (5 bytes), so the XML has 8.5 MB.
        string amps = new('&', 1_700_000);

        var result = Update($"<T n=\"c\">{amps.Replace("&", "&amp;", StringComparison.Ordinal)}</T>", OneColumn("String", "carry"));

        ShouldRefuse(result, "c", "would pass the limit");
    }

    // ---- the check of the new data ----

    [Fact]
    public void NewDataThatChangesAnotherValue_IsAnError()
    {
        var simData = SimData(Column("a", "Int32") + Column("b", "Int32"), "<T name=\"a\">1</T><T name=\"b\">2</T>");
        SimDataTuningCheck.TryReadTree(simData, keepElements: true, out var tree, out var binary, out var error).Should().BeTrue(error);

        // The seam changes the column b, which no difference names, before the conversion.
        var result = SimDataTuningUpdate.Update([Tuning("<T n=\"a\">5</T>")], tree!, binary, "test", Key, null,
            TestContext.Current.CancellationToken, beforeEncode: t => t.Instances[0].Columns[1].Value.Element!.Value = "9");

        result.Outcome.Should().Be(SimDataUpdateOutcome.Error);
        result.Error.Should().Contain("'b'");
        result.NewData.Should().BeNull();
        result.Updated.Should().BeEmpty();
    }

    [Fact]
    public void NewDataThatStillDiffers_IsAnError()
    {
        var simData = OneColumn("Int32", "1");
        SimDataTuningCheck.TryReadTree(simData, keepElements: true, out var tree, out var binary, out var error).Should().BeTrue(error);

        var result = SimDataTuningUpdate.Update([Tuning("<T n=\"c\">5</T>")], tree!, binary, "test", Key, null,
            TestContext.Current.CancellationToken, beforeEncode: t => t.Instances[0].Columns[0].Value.Element!.Value = "1");

        result.Outcome.Should().Be(SimDataUpdateOutcome.Error);
        result.Error.Should().Contain("'c'");
    }

    // ---- outcomes that write nothing ----

    [Fact]
    public void EmptyData_IsEmpty() =>
        SimDataTuningUpdate.Update([Tuning("")], ReadOnlyMemory<byte>.Empty, "test",
            cancellationToken: TestContext.Current.CancellationToken).Outcome.Should().Be(SimDataUpdateOutcome.Empty);

    [Fact]
    public void NoTuning_IsNoTuning() =>
        SimDataTuningUpdate.Update([], OneColumn("Int32", "1"), "test",
            cancellationToken: TestContext.Current.CancellationToken).Outcome.Should().Be(SimDataUpdateOutcome.NoTuning);

    [Fact]
    public void DataThatIsNotSimData_IsAnError()
    {
        var result = SimDataTuningUpdate.Update([Tuning("")], new byte[] { 1, 2, 3, 4 }, "test",
            cancellationToken: TestContext.Current.CancellationToken);

        result.Outcome.Should().Be(SimDataUpdateOutcome.Error);
        result.Error.Should().StartWith("the SimData cannot be read");
    }

    [Fact]
    public void ComparisonOverTheStepLimit_IsAnError()
    {
        var simData = OneColumn("Int32", "1");
        SimDataTuningCheck.TryReadTree(simData, keepElements: true, out var tree, out var binary, out _).Should().BeTrue();

        var result = SimDataTuningUpdate.Update([Tuning("<T n=\"c\">5</T>")], tree!, binary, "test", Key, null,
            TestContext.Current.CancellationToken, maxSteps: 1);

        result.Outcome.Should().Be(SimDataUpdateOutcome.Error);
        result.Error.Should().Contain("steps");
    }

    [Fact]
    public void Cancellation_Throws()
    {
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();

        var act = () => SimDataTuningUpdate.Update([Tuning("<T n=\"c\">5</T>")], OneColumn("Int32", "1"), "test", Key,
            cancellationToken: cancel.Token);

        act.Should().Throw<OperationCanceledException>();
    }

    // ---- inputs ----

    private static SimDataCheckInput.DataReader Bytes(byte[] data) => _ => ValueTask.FromResult<ReadOnlyMemory<byte>>(data);

    [Fact]
    public async Task Input_PairsAsTheCheckDoes_AndGivesTheTuningSource()
    {
        var input = new SimDataCheckInput();
        var tuning = Encoding.UTF8.GetBytes("""<I c="Buff" i="buff" m="buffs.buff" n="buff_x" s="74074"><T n="c">3</T></I>""");
        input.Add(new ResourceKey(0x6017E896, 0, 74074), "tuning.xml", tuning.Length, Bytes(tuning));
        input.Add(Key, "simdata", -1, Bytes(OneColumn("Int32", "1")));
        input.Add(new ResourceKey(0x545AC67A, BuffGroup, 5), "alone", -1, Bytes(OneColumn("Int32", "1")));
        input.Add(new ResourceKey(0x545AC67A, BuffGroup, 6), "empty", -1, Bytes([]));

        var results = new List<SimDataUpdateResult>();
        await foreach (var result in input.UpdateAsync(cancellationToken: TestContext.Current.CancellationToken))
            results.Add(result);

        results.Select(r => (r.SimDataSource, r.Outcome)).Should().Equal(
            ("simdata", SimDataUpdateOutcome.Updated), ("alone", SimDataUpdateOutcome.NoTuning), ("empty", SimDataUpdateOutcome.Empty));
        results[0].TuningSource.Should().Be("tuning.xml");
        results[0].NewData!.Should().Equal(OneColumn("Int32", "3"));

        // The check of the same input finds the same difference.
        var checks = new List<SimDataPairResult>();
        await foreach (var check in input.CheckAsync(cancellationToken: TestContext.Current.CancellationToken))
            checks.Add(check);
        checks[0].Findings.Should().Equal(results[0].Check!.Findings);
    }

    [Fact]
    public void RefusalCode_OfEachReason_IsPinned()
    {
        // The codes are a contract of `ts4tools simdata update` and of the review of the application: a rename of a
        // member must not change them, and a new member needs a code.
        var expected = new Dictionary<SimDataRefusalReason, string>
        {
            [SimDataRefusalReason.ItemCount] = "item-count",
            [SimDataRefusalReason.ItemOrder] = "item-order",
            [SimDataRefusalReason.VariantOption] = "variant-option",
            [SimDataRefusalReason.ResourceKey] = "resource-key",
            [SimDataRefusalReason.FloatVector] = "float-vector",
            [SimDataRefusalReason.MovedList] = "moved-list",
            [SimDataRefusalReason.UnsupportedValue] = "unsupported-value",
            [SimDataRefusalReason.UnreadableValue] = "unreadable-value",
            [SimDataRefusalReason.GameDoesNotRead] = "game-does-not-read",
            [SimDataRefusalReason.FormNotWritten] = "form-not-written",
            [SimDataRefusalReason.OutOfRange] = "out-of-range",
            [SimDataRefusalReason.InstanceName] = "instance-name",
            [SimDataRefusalReason.TwoDifferences] = "two-differences",
            [SimDataRefusalReason.XmlSizeLimit] = "xml-size-limit",
            [SimDataRefusalReason.NotExact] = "not-exact",
        };

        Enum.GetValues<SimDataRefusalReason>().Should().BeEquivalentTo(expected.Keys, "each member has a pinned code");
        foreach (var (reason, code) in expected)
            SimDataRefusal.Code(reason).Should().Be(code);
        var act = () => SimDataRefusal.Code((SimDataRefusalReason)999);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
