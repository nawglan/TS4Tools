// Source: legacy s4pi and s4pe have no counterpart: legacy does not compare a tuning with its SimData. The cases come
// from the evidence of GitHub issue 295, step 1 (game data of December 2026): the conversions of each cell type, the
// forms of resource keys, list order and the classes that the rule does not judge.

using AwesomeAssertions;
using TS4Tools.Wrappers.Hashing;
using Xunit;

namespace TS4Tools.Wrappers.Tests;

public class SimDataTuningCheckTests
{
    private const uint BuffGroup = 0x0017E8F6; // FNV-24 of "buff"

    private static readonly SimDataCheckOptions All = new() { KeepAll = true };

    // ---- helpers ----

    /// <summary>Builds binary SimData with one instance <c>buff_x</c> of schema <c>S</c>.</summary>
    private static byte[] SimData(string columns, string values, string extraSchemas = "", string name = "buff_x") =>
        SimDataXml.FromXml(Encoding.UTF8.GetBytes($"""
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
            """));

    private static string Column(string name, string type) => $"""<Column name="{name}" type="{type}" flags="0x00000000"/>""";

    /// <summary>A SimData with one column <c>c</c> of <paramref name="type"/> that holds <paramref name="value"/>.</summary>
    private static byte[] OneColumn(string type, string value) =>
        SimData(Column("c", type), $"<T name=\"c\">{value}</T>");

    private static TuningInstance Tuning(string members, string name = "buff_x") =>
        TuningXml.Read(Encoding.UTF8.GetBytes($"""<I c="Buff" i="buff" m="buffs.buff" n="{name}" s="74074">{members}</I>""")).Instances.Single();

    private static SimDataPairResult Check(string tuningMembers, byte[] simData, ResourceKey? key = null) =>
        SimDataTuningCheck.Compare([Tuning(tuningMembers)], simData, "test", key ?? new ResourceKey(0x545AC67A, BuffGroup, 74074), All);

    private static SimDataCellFinding Cell(SimDataPairResult result, string path) =>
        result.Findings.Single(f => f.Path == path);

    private static void ShouldAgree(SimDataPairResult result)
    {
        result.Outcome.Should().Be(SimDataPairOutcome.Compared, result.Error);
        result.Findings.Should().BeEmpty();
        result.Counts.Differ.Should().Be(0);
        result.Counts.Agree.Should().BeGreaterThan(1, "the name and at least one value were compared");
    }

    private static void ShouldDiffer(SimDataPairResult result, string path)
    {
        result.Outcome.Should().Be(SimDataPairOutcome.Compared, result.Error);
        result.Counts.Differ.Should().Be(1);
        Cell(result, path).Status.Should().Be(SimDataCellStatus.Differ);
    }

    private static void ShouldNotJudge(SimDataPairResult result, string path, SimDataNotJudgedReason reason)
    {
        result.Outcome.Should().Be(SimDataPairOutcome.Compared, result.Error);
        result.Counts.Differ.Should().Be(0);
        var cell = Cell(result, path);
        cell.Status.Should().Be(SimDataCellStatus.NotJudged);
        cell.Reason.Should().Be(reason);
        result.Counts.NotJudgedFor(reason).Should().BeGreaterThan(0);
    }

    // ---- scalar conversions ----

    [Theory]
    [InlineData("Boolean", "True", "1")]
    [InlineData("Boolean", "False", "0")]
    [InlineData("Int32", "3", "3")]
    [InlineData("Int32", "-5", "-5")]
    [InlineData("UInt32", "-1", "4294967295")]
    [InlineData("Int64", "-2", "-2")]
    [InlineData("UInt64", "18446744073709551615", "18446744073709551615")]
    [InlineData("Single", "0.1", "0.1")]
    [InlineData("Single", "3", "3")]
    [InlineData("Single", "1e-3", "0.001")]
    [InlineData("LocalizationKey", "0x2CBE83D", "0x02CBE83D")]
    [InlineData("LocalizationKey", "46917693", "0x02CBE83D")]
    [InlineData("String", "carryObject", "carryObject")]
    [InlineData("TableSetReference", "16705", "16705")]
    [InlineData("ResourceKey", "376840d7:00000000:0123456789abcdef", "376840D7-00000000-0123456789ABCDEF")]
    public void Scalar_SameValue_Agrees(string type, string tuning, string simData) =>
        ShouldAgree(Check($"<T n=\"c\">{tuning}</T>", OneColumn(type, simData)));

    [Theory]
    [InlineData("Boolean", "True", "0")]
    [InlineData("Int32", "3", "20")]
    [InlineData("UInt32", "7", "8")]
    [InlineData("Int64", "-2", "2")]
    [InlineData("UInt64", "5", "6")]
    [InlineData("Single", "0.15", "1")]
    [InlineData("LocalizationKey", "0x2CBE83D", "0x00000000")]
    [InlineData("String", "carryObject", "carry")]
    [InlineData("TableSetReference", "16705", "16706")]
    [InlineData("ResourceKey", "376840d7:00000000:0123456789abcdef", "376840D7-00000000-0123456789ABCDEE")]
    public void Scalar_OtherValue_Differs(string type, string tuning, string simData)
    {
        var result = Check($"<T n=\"c\">{tuning}</T>", OneColumn(type, simData));

        ShouldDiffer(result, "c");
        var cell = Cell(result, "c");
        cell.Type.Should().Be(type);
        cell.TuningValue.Should().StartWith(tuning);
        cell.SimDataValue.Should().Be(simData);
    }

    [Fact]
    public void Single_IsComparedAsA32BitFloat()
    {
        // 0.1 as a double and as the float the game stores differ in the ninth digit.
        ShouldAgree(Check("<T n=\"c\">0.100000001</T>", OneColumn("Single", "0.1")));
    }

    [Fact]
    public void Reference_WrittenAsAName_IsTheFnv64OfTheLowerCaseName()
    {
        ulong hash = SimDataTuningCheck.Fnv64Lower("slot_OvenCook");
        hash.Should().Be(FnvHash.Fnv64Lower("slot_OvenCook"));

        ShouldAgree(Check("<T n=\"c\">slot_OvenCook</T>", OneColumn("TableSetReference", hash.ToString(CultureInfo.InvariantCulture))));
        ShouldAgree(Check("<T n=\"c\">slot_OvenCook</T>",
            OneColumn("TableSetReference", (hash | (1UL << 63)).ToString(CultureInfo.InvariantCulture))));
        ShouldAgree(Check("<T n=\"c\">yfheadModifier_Brows_Arched</T>", OneColumn("UInt64", "16737098168913094811")));
        ShouldDiffer(Check("<T n=\"c\">slot_OvenCook</T>", OneColumn("TableSetReference", "12")), "c");
    }

    [Theory]
    [InlineData("Single", "1000000", "1000001")]
    [InlineData("Single", "9e-7", "0")]
    [InlineData("Int32", "4294967298", "2")]
    [InlineData("UInt8", "-200", "56")]
    [InlineData("LocalizationKey", "0x100000001", "0x00000001")]
    public void Scalar_OutsideTheRangeOrPrecisionOfTheColumn_Differs(string type, string tuning, string simData) =>
        ShouldDiffer(Check($"<T n=\"c\">{tuning}</T>", OneColumn(type, simData)), "c");

    [Theory]
    [InlineData("Int8", "255", "-1")]
    [InlineData("UInt8", "-1", "255")]
    [InlineData("Int64", "18446744073709551615", "-1")]
    [InlineData("LocalizationKey", "-1", "0xFFFFFFFF")]
    public void Scalar_SameBitsInTheRangeOfTheColumn_Agrees(string type, string tuning, string simData) =>
        ShouldAgree(Check($"<T n=\"c\">{tuning}</T>", OneColumn(type, simData)));

    [Fact]
    public void Hashes_AreInternalAndHashUtf8()
    {
        typeof(SimDataTuningCheck).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Select(m => m.Name).Should().NotContain(["Fnv24Lower", "Fnv32Lower", "Fnv64Lower"]);
        SimDataTuningCheck.Fnv32Lower("Caf\u00C9").Should().Be(FnvHash.Fnv32(Encoding.UTF8.GetBytes("caf\u00E9")));
        SimDataTuningCheck.Fnv32Lower("Globally").Should().Be(FnvHash.Fnv32Lower("Globally"), "ASCII names give the hash of FnvHash");
    }

    [Theory]
    [InlineData("Int64")]
    [InlineData("Int32")]
    [InlineData("UInt32")]
    public void Name_InAnIntegerColumnThatIsNoReference_IsAnEnum(string type) =>
        ShouldNotJudge(Check("<T n=\"c\">CHILD</T>", OneColumn(type, "4")), "c", SimDataNotJudgedReason.Enum);

    [Fact]
    public void EnumElement_IsNotJudged() =>
        ShouldNotJudge(Check("<E n=\"c\">CHILD</E>", OneColumn("Int64", "4")), "c", SimDataNotJudgedReason.Enum);

    [Fact]
    public void ColumnTheTuningDoesNotState_IsADefault()
    {
        var result = Check("<T n=\"a\">1</T>", SimData(Column("a", "Int32") + Column("b", "Int32"), "<T name=\"a\">1</T><T name=\"b\">7</T>"));

        ShouldNotJudge(result, "b", SimDataNotJudgedReason.Default);
        Cell(result, "b").SimDataValue.Should().Be("7");
        result.Counts.Agree.Should().Be(2, "the name and a");
    }

    [Fact]
    public void EmptyElement_MeansTheDefault() =>
        ShouldNotJudge(Check("<T n=\"c\" />", OneColumn("String", "_ctnm_XXX_")), "c", SimDataNotJudgedReason.EmptyElement);

    [Fact]
    public void TunableThatHasNoColumn_IsNotCounted()
    {
        var result = Check("<T n=\"c\">1</T><T n=\"not_exported\">5</T>", OneColumn("Int32", "1"));

        ShouldAgree(result);
        result.Counts.NotJudged.Should().Be(0);
    }

    [Fact]
    public void ValueThatCannotBeRead_IsNotJudgedAndNoDifference() =>
        ShouldNotJudge(Check("<T n=\"c\">maybe</T>", OneColumn("Boolean", "1")), "c", SimDataNotJudgedReason.ValueFormat);

    // ---- resource keys ----

    [Theory]
    [InlineData("2f7d0004:00000000:30f0846c783606f9", "00B2D882-00000000-30F0846C783606F9")]
    [InlineData("00b2d882:00000000:30f0846c783606f9", "2F7D0004-00000000-30F0846C783606F9")]
    [InlineData("39b2aa4a:00000000:30f0846c783606f9", "FD04E3BE-001407EC-30F0846C783606F9")]
    [InlineData("39b2aa4a:00000000:30f0846c783606f9", "FD04E3BE-00000000-30F0846C783606F9")]
    [InlineData("39b2aa4a:00000000:30f0846c783606f9", "39B2AA4A-00000000-30F0846C783606F9")]
    public void ResourceKey_KnownForm_Agrees(string tuning, string simData) =>
        ShouldAgree(Check($"<T n=\"c\">{tuning}</T>", OneColumn("ResourceKey", simData)));

    [Fact]
    public void ResourceKey_SameInstanceInAnotherForm_IsNotJudged() =>
        ShouldNotJudge(Check("<T n=\"c\">39b2aa4a:00000000:30f0846c783606f9</T>",
            OneColumn("ResourceKey", "00B2D882-00000000-30F0846C783606F9")), "c", SimDataNotJudgedReason.KeyForm);

    [Fact]
    public void ResourceKey_OtherInstance_Differs() =>
        ShouldDiffer(Check("<T n=\"c\">2f7d0004:00000000:30f0846c783606f9</T>",
            OneColumn("ResourceKey", "00B2D882-00000000-30F0846C783606F8")), "c");

    // ---- variants and optional values ----

    private static byte[] VariantColumn(string variant) => SimData(Column("v", "Variant"), variant, """
        <Schema name="Body" schema_hash="0x00000002">
          <Columns>
            <Column name="x" type="Int32" flags="0x00000000"/>
          </Columns>
        </Schema>
        """);

    [Fact]
    public void Variant_ChoiceIsTheFnv32OfTheLowerCaseOption()
    {
        uint choice = SimDataTuningCheck.Fnv32Lower("Globally");
        choice.Should().Be(FnvHash.Fnv32Lower("globally"));

        ShouldAgree(Check("<V n=\"v\" t=\"Globally\" />", VariantColumn($"<V name=\"v\" variant=\"0x{choice:X8}\"/>")));
        ShouldDiffer(Check("<V n=\"v\" t=\"locally\" />", VariantColumn($"<V name=\"v\" variant=\"0x{choice:X8}\"/>")), "v");
    }

    [Fact]
    public void Variant_Body_IsCompared()
    {
        uint choice = SimDataTuningCheck.Fnv32Lower("custom");
        var simData = VariantColumn($"<V name=\"v\" variant=\"0x{choice:X8}\" schema=\"Body\"><T name=\"x\">5</T></V>");

        ShouldAgree(Check("<V n=\"v\" t=\"custom\"><U n=\"custom\"><T n=\"x\">5</T></U></V>", simData));
        ShouldDiffer(Check("<V n=\"v\" t=\"custom\"><U n=\"custom\"><T n=\"x\">6</T></U></V>", simData), "v/custom.x");
        ShouldNotJudge(Check("<V n=\"v\" t=\"custom\" />", simData), "v/custom", SimDataNotJudgedReason.VariantBody);
    }

    [Fact]
    public void Optional_AsAVariant_ComparesEnabledAndDisabled()
    {
        var enabled = VariantColumn("<V name=\"v\" variant=\"0xF8CBBF4C\"><T type=\"LocalizationKey\">0xC66DA233</T></V>");

        ShouldAgree(Check("<V n=\"v\" t=\"enabled\"><T n=\"enabled\">0xC66DA233</T></V>", enabled));
        ShouldDiffer(Check("<V n=\"v\" t=\"disabled\" />", enabled), "v");
        ShouldDiffer(Check("<V n=\"v\" t=\"enabled\"><T n=\"enabled\">0x1</T></V>", enabled), "v/enabled");
    }

    [Fact]
    public void Optional_FlattenedIntoTheColumn_ComparesTheEnabledValue()
    {
        var simData = OneColumn("LocalizationKey", "0xC66DA233");

        ShouldAgree(Check("<V n=\"c\" t=\"enabled\"><T n=\"enabled\">0xC66DA233</T></V>", simData));
        ShouldDiffer(Check("<V n=\"c\" t=\"enabled\"><T n=\"enabled\">0x1</T></V>", simData), "c");
        ShouldNotJudge(Check("<V n=\"c\" t=\"disabled\" />", simData), "c", SimDataNotJudgedReason.Optional);
    }

    // ---- tuples, vectors of floats, shapes ----

    private const string ColorSchema = """
        <Schema name="TunableColorRGBA" schema_hash="0x4A938D09">
          <Columns>
            <Column name="a" type="Int32" flags="0x00000000"/>
            <Column name="r" type="Int32" flags="0x00000000"/>
          </Columns>
        </Schema>
        """;

    [Fact]
    public void Tuple_ColumnsAreComparedByName()
    {
        var simData = SimData(Column("color", "Object"),
            "<U name=\"color\" schema=\"TunableColorRGBA\"><T name=\"a\">255</T><T name=\"r\">10</T></U>", ColorSchema);

        ShouldAgree(Check("<U n=\"color\"><T n=\"r\">10</T><T n=\"a\">255</T></U>", simData));
        ShouldDiffer(Check("<U n=\"color\"><T n=\"r\">11</T></U>", simData), "color.r");
    }

    [Fact]
    public void FloatVector_ComponentsAreComparedAsFloats()
    {
        var simData = OneColumn("Float3", "1,0.5,2");

        ShouldAgree(Check("<U n=\"c\"><T n=\"x\">1</T><T n=\"y\">0.5</T><T n=\"z\">2</T></U>", simData));
        ShouldDiffer(Check("<U n=\"c\"><T n=\"x\">1</T><T n=\"y\">0.25</T></U>", simData), "c.y");
        ShouldNotJudge(Check("<U n=\"c\"><T n=\"x\">1</T></U>", simData), "c.y", SimDataNotJudgedReason.Default);
    }

    [Fact]
    public void ShapeTheColumnDoesNotHave_IsNotJudged()
    {
        // An older schema: a number where the game now has an object (ui_visible_distress_threshold).
        ShouldNotJudge(Check("<U n=\"c\"><T n=\"value\">5</T></U>", OneColumn("Single", "5")), "c", SimDataNotJudgedReason.Shape);
        ShouldNotJudge(Check("<T n=\"color\">5</T>", SimData(Column("color", "Object"),
            "<U name=\"color\" schema=\"TunableColorRGBA\"><T name=\"a\">255</T><T name=\"r\">10</T></U>", ColorSchema)),
            "color", SimDataNotJudgedReason.Shape);
    }

    // ---- lists ----

    private static byte[] Numbers(params int[] values) =>
        SimData(Column("list", "Vector"), "<L name=\"list\">" + string.Concat(values.Select(v => $"<T type=\"Int32\">{v}</T>")) + "</L>");

    private static string TuningList(params int[] values) =>
        "<L n=\"list\">" + string.Concat(values.Select(v => $"<T>{v}</T>")) + "</L>";

    [Fact]
    public void List_SameOrder_Agrees()
    {
        var result = Check(TuningList(1, 2, 3), Numbers(1, 2, 3));

        ShouldAgree(result);
        result.Counts.Agree.Should().Be(5, "the name, the length and 3 items");
    }

    [Fact]
    public void List_AnotherOrder_IsOrderOnly()
    {
        var result = Check(TuningList(1, 2, 3), Numbers(3, 1, 2));

        result.Counts.Differ.Should().Be(0);
        result.Counts.OrderOnly.Should().Be(1);
        Cell(result, "list").Status.Should().Be(SimDataCellStatus.OrderOnly);
        result.Counts.Agree.Should().Be(5, "the items agree with the items that match them");
    }

    [Fact]
    public void List_AnotherItem_Differs()
    {
        var result = Check(TuningList(1, 2, 3), Numbers(1, 2, 4));

        ShouldDiffer(result, "list[2]");
        Cell(result, "list[2]").TuningValue.Should().Be("3");
        Cell(result, "list[2]").SimDataValue.Should().Be("4");
    }

    [Fact]
    public void List_AnotherItemAndAnotherOrder_ShowsTheItemThatDiffers()
    {
        var result = Check(TuningList(1, 2, 3), Numbers(3, 9, 1));

        ShouldDiffer(result, "list[1]");
        result.Counts.OrderOnly.Should().Be(0);
    }

    [Fact]
    public void List_OtherLength_Differs()
    {
        var result = Check(TuningList(1, 2), Numbers(1, 2, 3));

        ShouldDiffer(result, "list");
        Cell(result, "list").Type.Should().Be("Vector length");
    }

    [Fact]
    public void List_ItemThatStatesNothing_DoesNotTakeTheItemThatAnotherNeeds()
    {
        // Game data (CAS modifier tuning): an empty <U/> item agrees with any item, and stands in the place of the
        // item that a later tuning item names.
        const string schema = """
            <Schema name="Item" schema_hash="0x00000003">
              <Columns>
                <Column name="n" type="Int32" flags="0x00000000"/>
              </Columns>
            </Schema>
            """;
        static string Item(int n) => $"<U type=\"Object\" schema=\"Item\"><T name=\"n\">{n}</T></U>";
        var simData = SimData(Column("list", "Vector"), "<L name=\"list\">" + Item(1) + Item(2) + Item(0) + "</L>", schema);

        var result = Check("<L n=\"list\"><U><T n=\"n\">1</T></U><U /><U><T n=\"n\">2</T></U></L>", simData);

        result.Counts.Differ.Should().Be(0);
        result.Counts.OrderOnly.Should().Be(1);
    }

    [Fact]
    public void List_ItemsOfAnotherShape_AreNotJudged()
    {
        // Game data (test lists of two packs): numbers in the SimData where the tuning holds test variants.
        var result = Check("<L n=\"list\"><V t=\"sim_info\" /><V t=\"trait\" /></L>", Numbers(16, 32, 64));

        ShouldNotJudge(result, "list", SimDataNotJudgedReason.Shape);
    }

    [Fact]
    public void List_WithMoreItemsInAnotherPlaceThanTheLimit_IsNotJudged()
    {
        int n = SimDataTuningCheck.MaxMatchedItems + 2; // even: no item keeps its place
        var values = Enumerable.Range(0, n).ToArray();
        var reversed = values.Reverse().ToArray();

        var result = Check(TuningList(values), Numbers(reversed));

        ShouldNotJudge(result, "list", SimDataNotJudgedReason.ListTooLong);
    }

    private static SimDataValueTree Tree(byte[] simData) =>
        SimDataTuningCheck.TryReadTree(simData, out var tree, out var error) ? tree : throw new InvalidOperationException(error);

    [Fact(Timeout = 60_000)]
    public async Task List_LongWithManyItemsInAnotherPlace_EndsWithinTheStepLimit()
    {
        // Review of issue 295: 8192 items with 512 in another place took 34 s to 128 s in one pair, because a failed
        // search cleared its marks and the matching spent no steps.
        int n = SimDataTuningCheck.MaxMatchedListLength;
        var values = Enumerable.Range(0, n).ToArray();
        var moved = (int[])values.Clone();
        Array.Reverse(moved, n - SimDataTuningCheck.MaxMatchedItems, SimDataTuningCheck.MaxMatchedItems);
        var tree = Tree(Numbers(moved));
        var tuning = new[] { Tuning(TuningList(values)) };

        var result = await Task.Run(() => SimDataTuningCheck.Compare(tuning, tree, "test", null, All, cancellationToken: TestContext.Current.CancellationToken),
            TestContext.Current.CancellationToken);

        result.Outcome.Should().Be(SimDataPairOutcome.Compared, result.Error);
        result.Counts.OrderOnly.Should().Be(1);
        result.Steps.Should().BeLessThan(SimDataTuningCheck.MaxSteps);
    }

    [Fact]
    public void ListMatching_KeepsTheMarksOfAFailedSearch()
    {
        // 8192 items, the first 7680 in place. In the last 512 the tuning has 400 items 1 and 112 items 2, the SimData
        // 312 items 3 and 200 items 1. 200 searches for an item 1 fail, and each one reaches all 200 items 1 of the
        // SimData. With the marks of the first failed search kept, the others cost two turns for each item (with the
        // comparisons of the items, about 14.5 million steps in all). A matching that clears the marks walks the 200
        // items again each time: more than 600 million steps, so it stops at the limit.
        int n = SimDataTuningCheck.MaxMatchedListLength, tail = SimDataTuningCheck.MaxMatchedItems;
        var head = Enumerable.Range(100, n - tail);
        var tuning = new[] { Tuning(TuningList([.. head, .. Enumerable.Repeat(1, 400), .. Enumerable.Repeat(2, 112)])) };
        var tree = Tree(Numbers([.. head, .. Enumerable.Repeat(3, 312), .. Enumerable.Repeat(1, 200)]));

        var result = SimDataTuningCheck.Compare(tuning, tree, "test", null, All);

        result.Outcome.Should().Be(SimDataPairOutcome.Compared, result.Error);
        result.Counts.Differ.Should().BeGreaterThan(0);
        result.Steps.Should().BeLessThan(20_000_000);
    }

    [Fact]
    public void WideObject_WhoseColumnsTheTuningDoesNotState_SpendsAStepForEachColumn()
    {
        // 2000 columns and a tuning that states none of them: each column is a default, and each costs a step.
        var columns = string.Concat(Enumerable.Range(0, 2000).Select(i => Column($"c{i:D4}", "Int32")));
        var values = string.Concat(Enumerable.Range(0, 2000).Select(i => $"<T name=\"c{i:D4}\">{i}</T>"));
        var tree = Tree(SimData(columns, values));

        var result = SimDataTuningCheck.Compare([Tuning("<T n=\"other\">1</T>")], tree, "test", null, All, maxSteps: 1000);

        result.Outcome.Should().Be(SimDataPairOutcome.Error);
        result.Error.Should().Contain("1000 steps");
    }

    [Fact]
    public void WideTuning_LooksUpEachColumnInConstantSteps()
    {
        // 20,000 members in the tuning and 2000 columns: an index of the members costs 20,000 steps one time, and
        // each column then one step. A search of the members for each column would cost 40 million turns.
        var columns = string.Concat(Enumerable.Range(0, 2000).Select(i => Column($"c{i:D5}", "Int32")));
        var values = string.Concat(Enumerable.Range(0, 2000).Select(i => $"<T name=\"c{i:D5}\">{i}</T>"));
        var members = string.Concat(Enumerable.Range(0, 20_000).Select(i => $"<T n=\"c{i:D5}\">{i}</T>"));
        var tree = Tree(SimData(columns, values));

        var result = SimDataTuningCheck.Compare([Tuning(members)], tree, "test", null, All);

        result.Outcome.Should().Be(SimDataPairOutcome.Compared, result.Error);
        result.Counts.Agree.Should().Be(2001);
        result.Steps.Should().BeLessThan(30_000);
    }

    [Fact]
    public void LongText_IsChargedByItsLength()
    {
        // A name of 4 MB in a reference column is hashed: it costs one step for each 64 chars.
        string name = new('a', 4 << 20);

        var result = SimDataTuningCheck.Compare([Tuning($"<T n=\"c\">{name}</T>")], Tree(OneColumn("TableSetReference", "1")), "test", null, All,
            maxSteps: 10_000);

        result.Outcome.Should().Be(SimDataPairOutcome.Error);
    }

    [Fact]
    public void ListMatching_SpendsAStepForEachItemThatItLooksAt()
    {
        // 500 items, none of them agrees: the comparisons of the items take about 250,000 steps, the loops of the
        // matching as many again. With a limit of 400,000 only a matching that counts its loops stops.
        var tuning = new[] { Tuning(TuningList(Enumerable.Range(0, 500).ToArray())) };
        var tree = Tree(Numbers(Enumerable.Range(1000, 500).ToArray()));

        var result = SimDataTuningCheck.Compare(tuning, tree, "test", null, All, maxSteps: 400_000);

        result.Outcome.Should().Be(SimDataPairOutcome.Error);
        result.Error.Should().Contain("400000 steps");
        result.Findings.Should().BeEmpty();
        result.Counts.Compared.Should().Be(0);
    }

    [Fact]
    public void Compare_WhenCancelled_Throws()
    {
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();

        var act = () => SimDataTuningCheck.Compare([Tuning(TuningList(1, 2))], Numbers(2, 1), "test", null, All, cancel.Token);

        act.Should().Throw<OperationCanceledException>();
    }

    private const string AnimalSchema = """
        <Schema name="Animal" schema_hash="0x00000005">
          <Columns>
            <Column name="count" type="Int32" flags="0x00000000"/>
            <Column name="kind" type="Int64" flags="0x00000000"/>
          </Columns>
        </Schema>
        """;

    private static byte[] Animals(params (int Kind, int Count)[] items) =>
        SimData(Column("list", "Vector"), "<L name=\"list\">" + string.Concat(items.Select(i =>
            $"<U type=\"Object\" schema=\"Animal\"><T name=\"count\">{i.Count}</T><T name=\"kind\">{i.Kind}</T></U>")) + "</L>", AnimalSchema);

    private static string TuningAnimals(params (string Kind, int Count)[] items) =>
        "<L n=\"list\">" + string.Concat(items.Select(i => $"<U><E n=\"kind\">{i.Kind}</E><T n=\"count\">{i.Count}</T></U>")) + "</L>";

    [Fact]
    public void List_WhoseOrderOnlyAnEnumAllows_IsNotJudgedAndNotOrderOnly()
    {
        // Review of issue 295 (a real pair of EP14 with the names removed): sheep 3 / goat 5 in the tuning, sheep 5 /
        // goat 3 in the SimData. The counts match when the items swap, but only the unknown enum numbers allow it.
        var result = Check(TuningAnimals(("SHEEP", 3), ("GOAT", 5)), Animals((1, 5), (2, 3)));

        ShouldNotJudge(result, "list", SimDataNotJudgedReason.Enum);
        result.Counts.OrderOnly.Should().Be(0);
    }

    [Fact]
    public void List_ThatNoOrderMatchesAndThatAnEnumMovesPartly_Differs()
    {
        var result = Check(TuningAnimals(("SHEEP", 3), ("GOAT", 5), ("COW", 7)), Animals((1, 5), (2, 3), (3, 8)));

        ShouldDiffer(result, "list");
        Cell(result, "list").Type.Should().Be("Vector items");
    }

    [Fact]
    public void List_WhoseOrderOnlyAnEnumAllows_IsNotJudgedAlsoWithAReorderedListInEachItem()
    {
        // Review round 2: the inner list in another order ran a second strict comparison, whose end turned the strict
        // mode off for the rest of the outer item, so the swap of the counts was "order only" again.
        const string schemas = """
            <Schema name="Animal2" schema_hash="0x00000006">
              <Columns>
                <Column name="a_list" type="Vector" flags="0x00000000"/>
                <Column name="count" type="Int32" flags="0x00000000"/>
                <Column name="kind" type="Int64" flags="0x00000000"/>
              </Columns>
            </Schema>
            """;
        static string Item(int count, int kind) =>
            $"<U type=\"Object\" schema=\"Animal2\"><L name=\"a_list\"><T type=\"Int32\">2</T><T type=\"Int32\">1</T></L>" +
            $"<T name=\"count\">{count}</T><T name=\"kind\">{kind}</T></U>";
        var simData = SimData(Column("list", "Vector"), "<L name=\"list\">" + Item(5, 1) + Item(3, 2) + "</L>", schemas);
        const string tuning = "<L n=\"list\">" +
            "<U><L n=\"a_list\"><T>1</T><T>2</T></L><E n=\"kind\">SHEEP</E><T n=\"count\">3</T></U>" +
            "<U><L n=\"a_list\"><T>1</T><T>2</T></L><E n=\"kind\">GOAT</E><T n=\"count\">5</T></U></L>";

        var result = Check(tuning, simData);

        ShouldNotJudge(result, "list", SimDataNotJudgedReason.Enum);
        result.Counts.OrderOnly.Should().Be(0);
    }

    private const string OuterInnerSchemas = """
        <Schema name="Outer" schema_hash="0x00000008">
          <Columns>
            <Column name="a" type="Int32" flags="0x00000000"/>
            <Column name="w" type="Vector" flags="0x00000000"/>
          </Columns>
        </Schema>
        <Schema name="Inner" schema_hash="0x00000009">
          <Columns>
            <Column name="{0}" type="Int32" flags="0x00000000"/>
            <Column name="k" type="Int64" flags="0x00000000"/>
          </Columns>
        </Schema>
        """;

    private static string StoredOuter(int a, string column, params (int V, int K)[] inner) =>
        $"<U type=\"Object\" schema=\"Outer\"><T name=\"a\">{a}</T><L name=\"w\">" + string.Concat(inner.Select(i =>
            $"<U type=\"Object\" schema=\"Inner\"><T name=\"{column}\">{i.V}</T><T name=\"k\">{i.K}</T></U>")) + "</L></U>";

    private static string TunedOuter(int a, string column, params (int V, string K)[] inner) =>
        $"<U><T n=\"a\">{a}</T><L n=\"w\">" + string.Concat(inner.Select(i => $"<U><T n=\"{column}\">{i.V}</T><E n=\"k\">{i.K}</E></U>")) + "</L></U>";

    private static byte[] OuterList(string column, params string[] items) =>
        SimData(Column("list", "Vector"), "<L name=\"list\">" + string.Concat(items) + "</L>", OuterInnerSchemas.Replace("{0}", column, StringComparison.Ordinal));

    [Fact]
    public void List_WhoseOrderRestsOnAnEnumInANestedListOffItsPlace_IsNotJudgedForTheEnum()
    {
        // Review round 4: the pairs in their place fail on a plain difference, the pairs off their place on an enum.
        // The reason came only from the pairs in their place, so the list was not judged for "shape".
        const string tuning = "<L n=\"list\">" + "<U><T n=\"a\">1</T><L n=\"w\"><U><T n=\"v\">1</T><E n=\"k\">A</E></U><U><T n=\"v\">2</T><E n=\"k\">B</E></U></L></U>" +
            "<U><T n=\"a\">2</T><L n=\"w\"><U><T n=\"v\">1</T><E n=\"k\">A</E></U></L></U></L>";
        var simData = OuterList("v", StoredOuter(2, "v", (1, 1)), StoredOuter(1, "v", (2, 1), (1, 2)));

        var result = Check(tuning, simData);

        ShouldNotJudge(result, "list", SimDataNotJudgedReason.Enum);
    }

    [Theory]
    [InlineData("a")]
    [InlineData("z")]
    public void SwappedItemsWithNestedListsInAnotherOrder_AreNotJudgedForTheEnumWhateverTheColumnOrder(string column)
    {
        // Review round 4: with the number column before the enum (a) the reason was "shape", after it (z) "enum".
        string tuning = "<L n=\"list\">" + TunedOuter(1, column, (1, "A"), (2, "B")) + TunedOuter(2, column, (3, "C"), (4, "D")) + "</L>";
        var simData = OuterList(column, StoredOuter(2, column, (4, 2), (3, 1)), StoredOuter(1, column, (2, 2), (1, 1)));

        var result = Check(tuning, simData);

        ShouldNotJudge(result, "list", SimDataNotJudgedReason.Enum);
    }

    [Fact]
    public void NestedLists_CostStepsInProportionToTheirSize()
    {
        // Review round 2: a list walked the items of a nested list two times in each test of equality, so the cost
        // doubled with each level (the step limit at 25 levels, in a file of 1 KB).
        const int depth = 25;
        const string nodeSchema = """
            <Schema name="N" schema_hash="0x00000007">
              <Columns>
                <Column name="l" type="Vector" flags="0x00000000"/>
                <Column name="v" type="Int32" flags="0x00000000"/>
              </Columns>
            </Schema>
            """;
        static string Stored(int d) => d == 0 ? "<L name=\"l\"/>" :
            "<L name=\"l\"><U type=\"Object\" schema=\"N\">" + Stored(d - 1) + "<T name=\"v\">0</T></U>" +
            "<U type=\"Object\" schema=\"N\"><L name=\"l\"/><T name=\"v\">1</T></U></L>";
        static string Tuned(int d) => d == 0 ? "<L n=\"l\"/>" :
            "<L n=\"l\"><U>" + Tuned(d - 1) + "<T n=\"v\">0</T></U><U><L n=\"l\"/><T n=\"v\">1</T></U></L>";
        var tree = Tree(SimData(Column("l", "Vector"), Stored(depth), nodeSchema));

        var result = SimDataTuningCheck.Compare([Tuning(Tuned(depth))], tree, "test", null, All);

        result.Outcome.Should().Be(SimDataPairOutcome.Compared, result.Error);
        result.Counts.Differ.Should().Be(0);
        result.Steps.Should().BeLessThan(5_000);
    }

    private const string NodeSchema = """
        <Schema name="N" schema_hash="0x00000007">
          <Columns>
            <Column name="k" type="Int64" flags="0x00000000"/>
            <Column name="l" type="Vector" flags="0x00000000"/>
            <Column name="v" type="Int32" flags="0x00000000"/>
          </Columns>
        </Schema>
        """;

    /// <summary>
    /// Lists nested <paramref name="depth"/> deep: each list has an item with the next list (v 0, kind 1) and an
    /// empty item (v 1, kind 2). <paramref name="swap"/> stores the two items in the other order, and
    /// <paramref name="deepest"/> is the v of the empty item of the deepest list.
    /// </summary>
    private static string StoredNest(int depth, bool swap, int deepest)
    {
        string Leaf(int v) => $"<U type=\"Object\" schema=\"N\"><T name=\"k\">2</T><L name=\"l\"/><T name=\"v\">{v}</T></U>";
        if (depth == 0)
            return "<L name=\"l\"/>";
        string nested = "<U type=\"Object\" schema=\"N\"><T name=\"k\">1</T>" + StoredNest(depth - 1, swap, deepest) + "<T name=\"v\">0</T></U>";
        string leaf = Leaf(depth == 1 ? deepest : 1);
        return "<L name=\"l\">" + (swap ? leaf + nested : nested + leaf) + "</L>";
    }

    /// <summary>The tuning of <see cref="StoredNest"/>, with the kind as an enum (<c>&lt;E&gt;</c>) when <paramref name="enumKind"/>.</summary>
    private static string TunedNest(int depth, bool enumKind)
    {
        string Kind(string name, int number) => enumKind ? $"<E n=\"k\">{name}</E>" : $"<T n=\"k\">{number}</T>";
        if (depth == 0)
            return "<L n=\"l\"/>";
        return "<L n=\"l\"><U>" + Kind("NEST", 1) + TunedNest(depth - 1, enumKind) + "<T n=\"v\">0</T></U><U>" + Kind("LEAF", 2) +
            "<L n=\"l\"/><T n=\"v\">1</T></U></L>";
    }

    private static SimDataPairResult CheckNest(int depth, bool swap, int deepest, bool enumKind) =>
        SimDataTuningCheck.Compare([Tuning(TunedNest(depth, enumKind))], Tree(SimData(Column("l", "Vector"), StoredNest(depth, swap, deepest), NodeSchema)),
            "test", null, All);

    [Fact]
    public void ListItemWithTwoChangedColumns_GivesOneDifferenceForEachColumn()
    {
        // The guide: an item that matches no SimData item is compared with a SimData item that is left over, and
        // each cell of it that differs is one difference.
        // The list has two items, so the first one finds its match at another place and the second one is compared
        // with the item that is left over. (A list of one item takes a shorter way with no matching.)
        const string tuned = "<L n=\"l\"><U><T n=\"k\">1</T><L n=\"l\"/><T n=\"v\">1</T></U>" +
            "<U><T n=\"k\">5</T><L n=\"l\"/><T n=\"v\">6</T></U></L>";
        const string stored = "<L name=\"l\"><U type=\"Object\" schema=\"N\"><T name=\"k\">2</T><L name=\"l\"/><T name=\"v\">3</T></U>" +
            "<U type=\"Object\" schema=\"N\"><T name=\"k\">1</T><L name=\"l\"/><T name=\"v\">1</T></U></L>";

        var result = SimDataTuningCheck.Compare([Tuning(tuned)], Tree(SimData(Column("l", "Vector"), stored, NodeSchema)), "test", null, All);

        result.Outcome.Should().Be(SimDataPairOutcome.Compared, result.Error);
        result.Findings.Where(f => f.Status == SimDataCellStatus.Differ).Select(f => f.Path)
            .Should().BeEquivalentTo(["l[1].k", "l[1].v"]);
    }

    [Fact]
    public void NestedLists_WithADifferenceAtTheDeepestLevel_ReportItInFewSteps()
    {
        // Review round 3: a difference deep down made each level compare its items again (the first pass was not in
        // the cache of the matching, and a failed test of equality walked its items once more), so 15 levels hit the
        // step limit.
        var result = CheckNest(25, swap: false, deepest: 9, enumKind: false);

        result.Outcome.Should().Be(SimDataPairOutcome.Compared, result.Error);
        result.Findings.Where(f => f.Status == SimDataCellStatus.Differ).Should().ContainSingle()
            .Which.Path.Should().EndWith("l[1].v");
        result.Steps.Should().BeLessThan(30_000);
    }

    [Fact]
    public void NestedLists_InAnotherOrderAtEachLevel_AreOrderOnlyInFewSteps()
    {
        var result = CheckNest(25, swap: true, deepest: 1, enumKind: false);

        result.Outcome.Should().Be(SimDataPairOutcome.Compared, result.Error);
        result.Counts.Differ.Should().Be(0);
        result.Counts.OrderOnly.Should().Be(25);
        result.Steps.Should().BeLessThan(30_000);
    }

    [Fact]
    public void NestedLists_InAnotherOrderThatEnumsAllow_AreNotJudgedInFewSteps()
    {
        var result = CheckNest(25, swap: true, deepest: 1, enumKind: true);

        result.Outcome.Should().Be(SimDataPairOutcome.Compared, result.Error);
        result.Counts.Differ.Should().Be(0);
        result.Counts.OrderOnly.Should().Be(0);
        Cell(result, "l").Reason.Should().Be(SimDataNotJudgedReason.Enum);
        result.Steps.Should().BeLessThan(30_000);
    }

    [Fact]
    public void LongOptionName_IsCutInThePathAndCharged()
    {
        // Review round 3: an option name of 1 MB was part of every path below it, with no step charged and no cut.
        string option = new('o', 1 << 20);
        const string body = """
            <Schema name="Body" schema_hash="0x00000002">
              <Columns>
                <Column name="list" type="Vector" flags="0x00000000"/>
              </Columns>
            </Schema>
            """;
        uint choice = SimDataTuningCheck.Fnv32Lower(option);
        var simData = SimData(Column("v", "Variant"),
            $"<V name=\"v\" variant=\"0x{choice:X8}\" schema=\"Body\"><L name=\"list\"><T type=\"Int32\">1</T><T type=\"Int32\">2</T><T type=\"Int32\">4</T></L></V>",
            body);
        var tuning = new[] { Tuning($"<V n=\"v\" t=\"{option}\"><U n=\"{option}\"><L n=\"list\"><T>1</T><T>2</T><T>3</T></L></U></V>") };

        var limited = SimDataTuningCheck.Compare(tuning, Tree(simData), "test", null, All, maxSteps: 10_000);
        var result = SimDataTuningCheck.Compare(tuning, Tree(simData), "test", null, All);

        limited.Outcome.Should().Be(SimDataPairOutcome.Error);
        result.Outcome.Should().Be(SimDataPairOutcome.Compared, result.Error);
        var differ = result.Findings.Single(f => f.Status == SimDataCellStatus.Differ);
        differ.Path.Should().StartWith("v/ooo").And.EndWith(".list[2]");
        differ.Path.Length.Should().BeLessThan(200);
    }

    [Fact]
    public void FloatVector_LongTuningText_IsCharged()
    {
        // Review round 2: the trim and the parse of the tuning text of a float part cost no step.
        string padded = new string(' ', 4 << 20) + "1";

        var result = SimDataTuningCheck.Compare([Tuning($"<U n=\"c\"><T n=\"x\">{padded}</T></U>")], Tree(OneColumn("Float3", "1,0.5,2")),
            "test", null, All, maxSteps: 10_000);

        result.Outcome.Should().Be(SimDataPairOutcome.Error);
    }

    [Fact]
    public void List_InAnotherOrderThatJudgedCellsDecide_IsOrderOnly()
    {
        // The kind is an enum, but each count tells the items apart and also the kinds agree in place of the count.
        var result = Check("<L n=\"list\"><U><T n=\"kind\">1</T><T n=\"count\">3</T></U><U><T n=\"kind\">2</T><T n=\"count\">5</T></U></L>",
            Animals((2, 5), (1, 3)));

        result.Counts.OrderOnly.Should().Be(1);
        result.Counts.Differ.Should().Be(0);
    }

    // ---- pairing ----

    [Fact]
    public void InstanceName_ThatIsNotTheTuningName_Differs()
    {
        var result = SimDataTuningCheck.Compare([Tuning("<T n=\"c\">1</T>", name: "buff_new")], OneColumn("Int32", "1"), "test",
            new ResourceKey(0x545AC67A, BuffGroup, 74074), All);

        ShouldDiffer(result, "(name)");
        Cell(result, "(name)").TuningValue.Should().Be("buff_new");
        Cell(result, "(name)").SimDataValue.Should().Be("buff_x");
    }

    [Fact]
    public void Group_ThatIsNotTheFnv24OfTheInstanceType_IsAWarning()
    {
        SimDataTuningCheck.Fnv24Lower("buff").Should().Be(BuffGroup);
        SimDataTuningCheck.Fnv24Lower("trait").Should().Be(0x005FDD0Cu);
        SimDataTuningCheck.Fnv24Lower("zone_modifier").Should().Be(0x001D87A5u);

        var result = Check("<T n=\"c\">1</T>", OneColumn("Int32", "1"), new ResourceKey(0x545AC67A, 0x12345, 74074));

        ShouldAgree(result);
        result.Warnings.Should().ContainSingle().Which.Should().Contain("0x00012345").And.Contain("buff");
    }

    [Fact]
    public void SimData_WithNoTuning_IsNoTuning()
    {
        var result = SimDataTuningCheck.Compare([], OneColumn("Int32", "1"), "test");

        result.Outcome.Should().Be(SimDataPairOutcome.NoTuning);
    }

    [Fact]
    public void Empty_SimData_IsSkipped() =>
        SimDataTuningCheck.Compare([Tuning("")], ReadOnlyMemory<byte>.Empty, "test").Outcome.Should().Be(SimDataPairOutcome.Empty);

    [Fact]
    public void Damaged_SimData_IsAnErrorAndNoException()
    {
        var data = OneColumn("Int32", "1");
        var damaged = data.AsSpan(0, data.Length / 2).ToArray();

        var result = SimDataTuningCheck.Compare([Tuning("<T n=\"c\">1</T>")], damaged, "test");

        result.Outcome.Should().Be(SimDataPairOutcome.Error);
        result.Error.Should().StartWith("the SimData cannot be read");
    }

    [Fact]
    public void SimData_InTheXmlForm_IsRead()
    {
        var xml = SimDataXml.ToXml(OneColumn("Int32", "1"));

        ShouldAgree(SimDataTuningCheck.Compare([Tuning("<T n=\"c\">1</T>")], xml, "test", null, All));
    }

    [Fact]
    public void ModuleSimData_PairsWithTheClassOfItsName()
    {
        var module = TuningXml.Read(Encoding.UTF8.GetBytes(
            "<M n=\"ui.ui_tuning\" s=\"1\"><C n=\"UiTuning\"><T n=\"c\">4</T><C n=\"Inner\"><T n=\"c\">5</T></C></C></M>"));
        module.ModuleName.Should().Be("ui.ui_tuning");
        module.Instances.Select(i => i.Name).Should().Equal("ui.ui_tuning.UiTuning", "ui.ui_tuning.UiTuning.Inner");

        var result = SimDataTuningCheck.Compare(module.Instances, SimData(Column("c", "Int32"), "<T name=\"c\">4</T>", name: "ui.ui_tuning.UiTuning"),
            "test", new ResourceKey(0x545AC67A, SimDataTuningCheck.ModuleGroup, 1), All);

        result.Outcome.Should().Be(SimDataPairOutcome.Compared);
        result.Counts.Agree.Should().Be(1, "a module class has no name cell, its name is the pairing");
        result.Warnings.Should().BeEmpty();
    }

    // ---- tuning XML ----

    [Fact]
    public void TuningXml_Malformed_Throws()
    {
        var act = () => TuningXml.Read("<I n=\"x\"><T n=\"a\">1</I>"u8.ToArray());

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData("<X n=\"x\" />")]
    [InlineData("<I n=\"x\"><Q n=\"a\">1</Q></I>")]
    [InlineData("<?xml version=\"1.0\"?><!DOCTYPE I [<!ENTITY e \"y\">]><I n=\"x\" />")]
    public void TuningXml_NotTuning_Throws(string xml)
    {
        var act = () => TuningXml.Read(Encoding.UTF8.GetBytes(xml));

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void TuningXml_DeepNesting_IsRefused()
    {
        var xml = "<I n=\"x\">" + string.Concat(Enumerable.Repeat("<U n=\"a\">", 10_000)) + string.Concat(Enumerable.Repeat("</U>", 10_000)) + "</I>";

        var act = () => TuningXml.Read(Encoding.UTF8.GetBytes(xml));

        act.Should().Throw<ResourceFormatException>().WithMessage("*nested more than*");
    }

    [Theory]
    [InlineData("<I n=\"x\" />", true)]
    [InlineData("<?xml version=\"1.0\"?>\n<!-- c --><M n=\"m\" s=\"1\">", true)]
    [InlineData("\uFEFF<I>", true)]
    [InlineData("<!-- c: 4 -> 5 --><M n=\"m\" s=\"1\">", true)]
    [InlineData("<?xml version=\"1.0\" note=\"a>b\"?><I n=\"x\" />", true)]
    [InlineData("<!-- <M n=\"m\"> --><Instances>", false)]
    [InlineData("<!-- no end <M n=\"m\">", false)]
    [InlineData("<Instances>", false)]
    [InlineData("DATA", false)]
    [InlineData("", false)]
    public void LooksLikeTuning_SeesTheRoot(string text, bool expected) =>
        TuningXml.LooksLikeTuning(Encoding.UTF8.GetBytes(text)).Should().Be(expected);

    /// <summary>The bytes of <paramref name="text"/> in an encoding by name, with or without its byte order mark.</summary>
    private static byte[] Encoded(string text, string encoding, bool mark = true)
    {
        Encoding e = encoding switch
        {
            "utf-8" => new UTF8Encoding(false),
            "utf-16le" => new UnicodeEncoding(bigEndian: false, byteOrderMark: true),
            "utf-16be" => new UnicodeEncoding(bigEndian: true, byteOrderMark: true),
            "utf-32le" => new UTF32Encoding(bigEndian: false, byteOrderMark: true),
            "utf-32be" => new UTF32Encoding(bigEndian: true, byteOrderMark: true),
            _ => throw new ArgumentOutOfRangeException(nameof(encoding)),
        };
        return mark ? [.. e.GetPreamble(), .. e.GetBytes(text)] : e.GetBytes(text);
    }

    // The same texts as LooksLikeTuning_SeesTheRoot, in UTF-16: the answer does not depend on the encoding (GitHub
    // issue 372). The scripts of the game read a tuning with ElementTree.parse, which takes UTF-16 with or without
    // a byte order mark.
    [Theory]
    [InlineData("<I n=\"x\" />", true)]
    [InlineData("<?xml version=\"1.0\"?>\n<!-- c --><M n=\"m\" s=\"1\">", true)]
    [InlineData("  \r\n\t<I>", true)]
    [InlineData("<!-- c: 4 -> 5 --><M n=\"m\" s=\"1\">", true)]
    [InlineData("<?xml version=\"1.0\" note=\"a>b\"?><I n=\"x\" />", true)]
    [InlineData("<!-- <M n=\"m\"> --><Instances>", false)]
    [InlineData("<!-- no end <M n=\"m\">", false)]
    [InlineData("<Instances>", false)]
    [InlineData("<I", false)]
    [InlineData("<Ix>", false)]
    [InlineData("<\u0149 n=\"x\" />", false)] // U+0149: its low byte is 'I'
    [InlineData("DATA", false)]
    [InlineData("", false)]
    public void LooksLikeTuning_Utf16_SeesTheRoot(string text, bool expected)
    {
        foreach (string encoding in (string[])["utf-16le", "utf-16be"])
        {
            TuningXml.LooksLikeTuning(Encoded(text, encoding)).Should().Be(expected, "{0} with a mark", encoding);
            // With no mark, UTF-16 is found by a zero byte in the first two bytes.
            TuningXml.LooksLikeTuning(Encoded(text, encoding, mark: false)).Should().Be(expected, "{0} with no mark", encoding);
        }
    }

    [Theory]
    [InlineData("utf-8")]
    [InlineData("utf-16le")]
    [InlineData("utf-16be")]
    public void LooksLikeTuning_TextOfAnyLengthBeforeTheFirstElement_IsRead(string encoding)
    {
        // Before GitHub issue 372 the test read the first 4 KiB only.
        string before = "<?xml version=\"1.0\"?>\n<!-- " + new string('c', 100_000) + " -->\n" + new string(' ', 100_000);

        TuningXml.LooksLikeTuning(Encoded(before + "<I n=\"x\" />", encoding)).Should().BeTrue();
        TuningXml.LooksLikeTuning(Encoded(before + "<Instances />", encoding)).Should().BeFalse();
        TuningXml.LooksLikeTuning(Encoded(before, encoding)).Should().BeFalse("the data ends before an element");
    }

    [Theory]
    // Little-endian: 2D 01 | 00 2D | 00 2D | 00 3E | 00 01 holds 2D 00 2D 00 3E 00, the bytes of "-->", one byte off.
    [InlineData("utf-16le", "\u012D\u2D00\u2D00\u3E00\u0100", new byte[] { 0x2D, 0x00, 0x2D, 0x00, 0x3E, 0x00 })]
    // Big-endian: 01 00 | 2D 00 | 2D 00 | 3E 00 holds 00 2D 00 2D 00 3E one byte off.
    [InlineData("utf-16be", "\u0100\u2D00\u2D00\u3E00", new byte[] { 0x00, 0x2D, 0x00, 0x2D, 0x00, 0x3E })]
    public void LooksLikeTuning_Utf16_AnEndOfACommentOneByteOff_IsNotItsEnd(string encoding, string trap, byte[] end)
    {
        // The bytes of other characters can hold the bytes of "-->" between the starts of characters. The comment
        // goes on to the real "-->", so the <I> inside it is not the first element.
        string comment = "<!-- " + trap + " <I> -->";
        byte[] data = Encoded(comment + "<Instances />", encoding, mark: false);
        int first = data.AsSpan().IndexOf(end);
        (first % 2).Should().Be(1, "the test needs the bytes of \"-->\" one byte off, before the real end");
        data.AsSpan(first + 1).IndexOf(end).Should().BeGreaterThan(0, "the real end comes after");

        TuningXml.LooksLikeTuning(Encoded(comment + "<Instances />", encoding)).Should().BeFalse();
        TuningXml.LooksLikeTuning(Encoded(comment + "<M n=\"m\">", encoding)).Should().BeTrue();
    }

    [Theory]
    [InlineData("utf-16le")]
    [InlineData("utf-16be")]
    public void Utf16_WithNoMark_ThatStartsWithWhiteSpace_IsRead(string encoding)
    {
        // The parser of the game finds UTF-16 with no mark by a zero byte in the first two bytes, so it reads data
        // that starts with white space. The XML reader of .NET finds it only by a first character '<', so the
        // reader of the library gives it the data after a mark.
        foreach (string start in new[] { "\r\n", " ", "\t\n  " })
        {
            byte[] data = Encoded(start + "<I c=\"Buff\" i=\"buff\" m=\"buffs.buff\" n=\"x\" s=\"5\" />", encoding, mark: false);

            TuningXml.LooksLikeTuning(data).Should().BeTrue();
            SimDataCheckInput.CanBeTuning(new ResourceKey(PlainTuningType, 0, 5), data).Should().BeTrue();
            TuningXml.Read(data).Instances.Should().ContainSingle().Which.Name.Should().Be("x");
            TuningXml.Utf16DeclaredEncoding(data, out bool bigEndian).Should().BeNull();
            bigEndian.Should().Be(encoding == "utf-16be");
        }
    }

    [Theory]
    [InlineData("utf-16le")]
    [InlineData("utf-16be")]
    public void Read_Utf16_WithNoMark_KeepsTheLineOfAnError(string encoding)
    {
        // The mark that the reader gets is no character of the text: an error names the same line.
        byte[] data = Encoded("\n\n<I c=\"Buff\" n=\"x\">\n<Z />\n</I>", encoding, mark: false);

        ((Action)(() => TuningXml.Read(data))).Should().Throw<ResourceFormatException>().WithMessage("*line 4*");
    }

    [Theory]
    [InlineData(new byte[] { 0x00, 0x00, 0x00, 0x3C, 0x00, 0x00, 0x00, 0x49 })] // UTF-32, big-endian, no mark
    [InlineData(new byte[] { 0x00, 0x00 })]
    [InlineData(new byte[] { 0x00 })]
    [InlineData(new byte[] { 0x20, 0x00 })]
    [InlineData(new byte[] { 0x00, 0x20 })]
    [InlineData(new byte[] { 0x20, 0x00, 0x3C })]
    [InlineData(new byte[] { 0x42, 0x00, 0x3C, 0x00, 0x49, 0x00, 0x20, 0x00 })] // a character that is no white space
    public void LooksLikeTuning_AZeroByteAtTheStart_ThatIsNoTuning_IsRefused(byte[] data)
    {
        TuningXml.LooksLikeTuning(data).Should().BeFalse();
        TuningXml.Utf16DeclaredEncoding(data, out _).Should().BeNull();
    }

    [Theory]
    [InlineData("utf-16le")]
    [InlineData("utf-16be")]
    public void LooksLikeTuning_Utf16_ManyStartsOfAnEndOfAComment_AreNotItsEnd(string encoding)
    {
        // 4 MiB of "-" after the start of a comment, with no end: each place is the start of "-->" and none is its
        // end. The test checks the answers only, not the time: a time limit would fail on a busy machine.
        byte[] data = Encoded("<!--" + new string('-', 2 * 1024 * 1024) + "<I>", encoding);

        TuningXml.LooksLikeTuning(data).Should().BeFalse();
        TuningXml.LooksLikeTuning([.. data, .. Encoded("--><I>", encoding, mark: false)]).Should().BeTrue();
    }

    // ---- UTF-16 data whose XML declaration names another encoding (GitHub issue 372) ----

    private static string DeclaredEncodingError(string declared) =>
        $"The tuning is in UTF-16, and its XML declaration names the encoding {declared}. The game does not read such a file. Change the declaration to encoding=\"utf-16\", or save the file as UTF-8.";

    [Theory]
    [InlineData("utf-16le", true, "utf-8")]
    [InlineData("utf-16le", false, "utf-8")]
    [InlineData("utf-16be", true, "utf-8")]
    [InlineData("utf-16be", false, "utf-8")]
    [InlineData("utf-16le", true, "UTF-8")]
    [InlineData("utf-16le", true, "iso-8859-1")]
    [InlineData("utf-16le", true, "utf-16be")] // the other byte order: the parser of the game refuses it
    [InlineData("utf-16be", true, "UTF-16LE")]
    // The XML reader of .NET reads UTF-16 data with these names, and the parser of the game does not know them.
    [InlineData("utf-16le", true, "ucs-2")]
    [InlineData("utf-16be", false, "ISO-10646-UCS-2")]
    [InlineData("utf-16le", true, "unicode")]
    [InlineData("utf-16be", true, "ucs-4")]
    [InlineData("utf-16be", true, "unicodeFFFE")]
    public void Read_Utf16WithADeclarationThatNamesAnotherEncoding_IsRefusedWithTheCause(string encoding, bool mark, string declared)
    {
        // An editor that saves a tuning as UTF-16 keeps encoding="utf-8". The parser of the game (expat 2.2.4)
        // refuses such data: "encoding specified in XML declaration is incorrect".
        byte[] data = Encoded($"<?xml version=\"1.0\" encoding=\"{declared}\"?><I c=\"Buff\" i=\"buff\" m=\"buffs.buff\" n=\"x\" s=\"5\" />", encoding, mark);

        TuningXml.LooksLikeTuning(data).Should().BeTrue("the quick test does not read the declaration");
        ((Action)(() => TuningXml.Read(data))).Should().Throw<ResourceFormatException>()
            .WithMessage(DeclaredEncodingError(declared));
    }

    [Theory]
    [InlineData("utf-16le", true, "<?xml version=\"1.0\" encoding=\"utf-16\"?>", "utf-16")]
    [InlineData("utf-16be", true, "<?xml version=\"1.0\" encoding=\"UTF-16\"?>", "UTF-16")]
    [InlineData("utf-16le", true, "<?xml version='1.0' encoding = 'utf-16' standalone='yes'?>", "utf-16")]
    [InlineData("utf-16le", true, "<?xml version=\"1.0\"?>", null)]
    [InlineData("utf-16le", true, "", null)]
    [InlineData("utf-16le", true, "<?xml version=\"1.0\" encoding=\"utf-16\"?><!-- encoding=\"utf-8\" -->", "utf-16")]
    // The name of the byte order of the data, as the parser of the game takes it.
    [InlineData("utf-16le", true, "<?xml version=\"1.0\" encoding=\"utf-16le\"?>", "utf-16le")]
    [InlineData("utf-16be", true, "<?xml version=\"1.0\" encoding=\"UTF-16BE\"?>", "UTF-16BE")]
    [InlineData("utf-16le", false, "<?xml version=\"1.0\" encoding=\"UTF-16LE\"?>", "UTF-16LE")]
    [InlineData("utf-16be", false, "<?xml version=\"1.0\" encoding=\"utf-16be\"?>", "utf-16be")]
    public void Read_Utf16WithADeclarationThatAgrees_OrWithNone_IsRead(string encoding, bool mark, string declaration, string? declared)
    {
        byte[] data = Encoded(declaration + "<I c=\"Buff\" i=\"buff\" m=\"buffs.buff\" n=\"x\" s=\"5\" />", encoding, mark);

        TuningXml.Utf16DeclaredEncoding(data, out _).Should().Be(declared);
        TuningXml.Read(data).Instances.Should().ContainSingle().Which.Name.Should().Be("x");
    }

    [Theory]
    [InlineData("<?xml version=\"1.0\" encoding=\"utf-8\"?><I />", "utf-8")]
    [InlineData("<?xml version='1.0' encoding = 'Shift_JIS' ?><I />", "Shift_JIS")]
    [InlineData("<?xml version=\"1.0\" myencoding=\"a\" encoding=\"b\"?><I />", "b")]
    [InlineData("<?xml version=\"1.0\" myencoding=\"a\"?><I />", null)]
    [InlineData("<?xml version=\"1.0\"?><I encoding=\"utf-8\" />", null)]
    [InlineData("<?xml version=\"1.0\" encoding=\"utf-8\"", null)] // no end
    [InlineData("<?xml version=\"1.0\" encoding=\"a b\"?><I />", null)] // no name of an encoding
    [InlineData("<?xml version=\"1.0\" encoding=\"\"?><I />", null)]
    [InlineData("<?xml version=\"1.0\" encoding=utf-8?><I />", null)]
    [InlineData("<?xmlx encoding=\"utf-8\"?><I />", null)]
    [InlineData("<I />", null)]
    [InlineData("<?xml", null)]
    [InlineData("", null)]
    public void Utf16DeclaredEncoding_ReadsTheNameOfTheDeclaration(string text, string? expected)
    {
        TuningXml.Utf16DeclaredEncoding(Encoded(text, "utf-16le"), out bool bigEndian).Should().Be(expected);
        bigEndian.Should().BeFalse();
        TuningXml.Utf16DeclaredEncoding(Encoded(text, "utf-16be"), out bigEndian).Should().Be(expected);
        if (expected is not null)
            bigEndian.Should().BeTrue();
        TuningXml.Utf16DeclaredEncoding(Encoded(text, "utf-8"), out _).Should().BeNull("the data is not UTF-16");
    }

    [Fact]
    public void Utf16DeclaredEncoding_ADeclarationLongerThanTheLimit_GivesNoName()
    {
        string text = "<?xml version=\"1.0\"" + new string(' ', 300) + "encoding=\"utf-8\"?><I />";

        TuningXml.Utf16DeclaredEncoding(Encoded(text, "utf-16le"), out _).Should().BeNull();
    }

    [Theory]
    [InlineData("<!--><I n=\"x\" />", false)] // "<!-->" does not end the comment that it starts
    [InlineData("<!----><I n=\"x\" />", true)]
    [InlineData("<!--> --><I n=\"x\" />", true)] // the comment goes on to its real end
    [InlineData("<?><I n=\"x\" />", false)]
    [InlineData("<??><I n=\"x\" />", true)]
    public void LooksLikeTuning_TheStartOfACommentOrADeclaration_IsNotItsEnd(string text, bool expected)
    {
        foreach (string encoding in (string[])["utf-8", "utf-16le", "utf-16be"])
            TuningXml.LooksLikeTuning(Encoded(text, encoding)).Should().Be(expected, encoding);
    }

    [Theory]
    [InlineData("utf-32le", true)]
    [InlineData("utf-32be", true)]
    [InlineData("utf-32le", false)]
    [InlineData("utf-32be", false)]
    public void LooksLikeTuning_Utf32_IsRefused(string encoding, bool mark)
    {
        // The parser of the game (expat) has no UTF-32, so the quick test leaves it out. The reader of the library
        // reads it: this is the difference between the two that stays (DECISIONS.md D-0019).
        byte[] data = Encoded("<I c=\"Buff\" i=\"buff\" m=\"buffs.buff\" n=\"x\" s=\"5\" />", encoding, mark);

        TuningXml.LooksLikeTuning(data).Should().BeFalse();
        TuningXml.Read(data).Instances.Should().ContainSingle().Which.Name.Should().Be("x");
    }

    [Fact]
    public void LooksLikeTuning_Utf16_HalfACharacterAtTheEnd_IsNoCharacter()
    {
        byte[] whole = Encoded("<I>", "utf-16le");

        TuningXml.LooksLikeTuning(whole).Should().BeTrue();
        TuningXml.LooksLikeTuning(whole.AsSpan(0, whole.Length - 1)).Should().BeFalse("the '>' is cut in half");
        TuningXml.LooksLikeTuning([.. whole, 0x20]).Should().BeTrue("a byte after the element is not read");
        TuningXml.LooksLikeTuning([0xFF, 0xFE]).Should().BeFalse();
        TuningXml.LooksLikeTuning([0xFF]).Should().BeFalse();
        TuningXml.LooksLikeTuning([(byte)'<', 0]).Should().BeFalse();
    }

    // ---- the rule "is this resource tuning" (GitHub issue 364) ----

    private const uint PlainTuningType = 0x6017E896;
    private const string BuffTuningText =
        "<?xml version=\"1.0\" encoding=\"utf-8\"?><I c=\"Buff\" i=\"buff\" m=\"buffs.buff\" n=\"buff.dotted\" s=\"5\"><T n=\"c\">7</T></I>";

    private static byte[] CanBeTuningData(string kind) => kind switch
    {
        "utf8" => Encoding.UTF8.GetBytes(BuffTuningText),
        "utf16" => Encoded(BuffTuningText.Replace("utf-8", "utf-16", StringComparison.Ordinal), "utf-16le"),
        "utf16be" => Encoded(BuffTuningText.Replace("utf-8", "utf-16", StringComparison.Ordinal), "utf-16be"),
        "utf16 no mark" => Encoded(BuffTuningText.Replace("utf-8", "utf-16", StringComparison.Ordinal), "utf-16le", mark: false),
        "utf32" => Encoded(BuffTuningText.Replace("utf-8", "utf-32", StringComparison.Ordinal), "utf-32le"),
        // As an editor saves it: UTF-16 with the declaration of the UTF-8 file.
        "utf16 declared utf8" => Encoded(BuffTuningText, "utf-16le"),
        "long comment" => Encoding.UTF8.GetBytes("<!-- " + new string('c', 5000) + " -->" + BuffTuningText["<?xml version=\"1.0\" encoding=\"utf-8\"?>".Length..]),
        "other root" => "<?xml version=\"1.0\"?><Instances />"u8.ToArray(),
        "garbage" => [0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07],
        "data" => "DATA\0\0\0\0"u8.ToArray(),
        "empty" => [],
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    [Theory]
    [InlineData(PlainTuningType, "utf8", true)]
    [InlineData(PlainTuningType, "garbage", false)]
    [InlineData(PlainTuningType, "utf16", true)]
    [InlineData(PlainTuningType, "utf16be", true)]
    [InlineData(PlainTuningType, "utf16 no mark", true)]
    [InlineData(PlainTuningType, "long comment", true)]
    [InlineData(PlainTuningType, "utf16 declared utf8", true)]
    [InlineData(PlainTuningType, "utf32", false)]
    [InlineData(PlainTuningType, "other root", false)]
    [InlineData(PlainTuningType, "data", false)]
    [InlineData(PlainTuningType, "empty", false)]
    [InlineData(SimDataCheckInput.ModuleTuningTypeId, "garbage", true)]
    [InlineData(SimDataCheckInput.ModuleTuningTypeId, "utf16", true)]
    [InlineData(SimDataCheckInput.ModuleTuningTypeId, "utf8", true)]
    [InlineData(SimDataCheckInput.ModuleTuningTypeId, "empty", false)]
    [InlineData(SimDataCheckInput.CombinedTuningTypeId, "garbage", true)]
    [InlineData(SimDataCheckInput.CombinedTuningTypeId, "data", true)]
    [InlineData(SimDataCheckInput.CombinedTuningTypeId, "empty", false)]
    [InlineData(SimDataTuningCheck.SimDataTypeId, "utf8", false)]
    [InlineData(SimDataTuningCheck.SimDataTypeId, "data", false)]
    [InlineData(SimDataTuningCheck.SimDataTypeId, "empty", false)]
    public void CanBeTuning_FollowsTheTypeAndTheStartOfTheData(uint type, string data, bool expected) =>
        SimDataCheckInput.CanBeTuning(new ResourceKey(type, 0, 5), CanBeTuningData(data)).Should().Be(expected);

    [Fact]
    public void CanBeTuning_SizeLimit_AppliesToAPlainTypeOnly()
    {
        // One buffer for all cases: tuning at the start, then spaces. The start is the same, so only the size differs.
        var buffer = new byte[TuningXml.MaxTuningFileSize + 1];
        Array.Fill(buffer, (byte)' ');
        Encoding.UTF8.GetBytes(BuffTuningText).CopyTo(buffer, 0);

        SimDataCheckInput.CanBeTuning(new ResourceKey(PlainTuningType, 0, 5), buffer.AsSpan(0, TuningXml.MaxTuningFileSize))
            .Should().BeTrue("a file at the limit is read");
        SimDataCheckInput.CanBeTuning(new ResourceKey(PlainTuningType, 0, 5), buffer)
            .Should().BeFalse("a file of another type over the limit is left out");
        SimDataCheckInput.CanBeTuning(new ResourceKey(SimDataCheckInput.ModuleTuningTypeId, 0, 5), buffer)
            .Should().BeTrue("a module tuning file over the limit is read, and its error is reported");
    }

    [Theory]
    [InlineData(PlainTuningType, "utf8", true, SimDataPairOutcome.Compared)]
    [InlineData(PlainTuningType, "garbage", false, SimDataPairOutcome.NoTuning)]
    [InlineData(PlainTuningType, "utf16", true, SimDataPairOutcome.Compared)]
    [InlineData(PlainTuningType, "utf16be", true, SimDataPairOutcome.Compared)]
    [InlineData(PlainTuningType, "utf16 no mark", true, SimDataPairOutcome.Compared)]
    [InlineData(PlainTuningType, "long comment", true, SimDataPairOutcome.Compared)]
    [InlineData(PlainTuningType, "utf16 declared utf8", true, SimDataPairOutcome.Error)]
    [InlineData(SimDataCheckInput.ModuleTuningTypeId, "utf16 declared utf8", true, SimDataPairOutcome.Error)]
    [InlineData(SimDataCheckInput.ModuleTuningTypeId, "utf32", true, SimDataPairOutcome.Compared)]
    [InlineData(PlainTuningType, "utf32", false, SimDataPairOutcome.NoTuning)]
    [InlineData(PlainTuningType, "other root", false, SimDataPairOutcome.NoTuning)]
    [InlineData(PlainTuningType, "data", false, SimDataPairOutcome.NoTuning)]
    [InlineData(SimDataCheckInput.ModuleTuningTypeId, "garbage", true, SimDataPairOutcome.Error)]
    [InlineData(SimDataCheckInput.ModuleTuningTypeId, "data", true, SimDataPairOutcome.Error)]
    public async Task Input_ReadsAResourceOfTheInstanceAsTuningExactlyWhenCanBeTuningSaysYes(
        uint type, string data, bool expectedRead, SimDataPairOutcome expected)
    {
        // The check must use the one rule: a resource of the instance that CanBeTuning refuses is no tuning and gives
        // no error, and one that it accepts is read (a pairing, or an error that names it).
        var key = new ResourceKey(type, 0, 5);
        var bytes = CanBeTuningData(data);
        SimDataCheckInput.CanBeTuning(key, bytes).Should().Be(expectedRead);
        var input = new SimDataCheckInput();
        input.Add(key, "resource", bytes.Length, Bytes(bytes));
        input.Add(new ResourceKey(0x545AC67A, SimDataTuningCheck.Fnv24Lower("buff"), 5), "sd", -1,
            Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">5</T>", name: "buff.dotted")));

        var results = await RunAsync(input);

        var result = results.Should().ContainSingle().Which;
        result.Outcome.Should().Be(expected);
        if (expectedRead && expected == SimDataPairOutcome.Error)
            result.Error.Should().Contain("resource", "the error names the resource that was read");
        else
            result.Error.Should().BeNull();
        if (data == "utf16 declared utf8")
            result.Error.Should().Be("the tuning resource cannot be read: " + DeclaredEncodingError("utf-8"));
        // The tuning states 7 and the SimData holds 5: a tuning that is read gives that difference, in each encoding.
        if (expected == SimDataPairOutcome.Compared)
            result.Counts.Differ.Should().Be(1);
    }

    [Theory]
    [InlineData("garbage", true)]
    [InlineData("data", true)]
    [InlineData("empty", false)]
    public async Task Input_ReadsACombinedTuningExactlyWhenCanBeTuningSaysYes(string data, bool expectedRead)
    {
        // The pairing reads a combined tuning in a loop of its own, and that loop must use the one rule too: data that
        // CanBeTuning refuses gives no error, and data that it accepts is read (here it cannot be read: an error that
        // has the key of the combined tuning).
        var combinedKey = new ResourceKey(SimDataCheckInput.CombinedTuningTypeId, 0, 1);
        var simDataKey = new ResourceKey(0x545AC67A, SimDataTuningCheck.Fnv24Lower("buff"), 5);
        var bytes = CanBeTuningData(data);
        SimDataCheckInput.CanBeTuning(combinedKey, bytes).Should().Be(expectedRead);
        var input = new SimDataCheckInput();
        input.Add(combinedKey, "combined", bytes.Length, Bytes(bytes));
        input.Add(simDataKey, "sd", -1, Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">5</T>", name: "buff.dotted")));

        var results = await RunAsync(input);

        results.Count(r => r.Outcome == SimDataPairOutcome.Error && r.SimDataKey == combinedKey).Should().Be(expectedRead ? 1 : 0);
        var own = results.Should().ContainSingle(r => r.SimDataKey == simDataKey).Which;
        if (!expectedRead)
        {
            own.Outcome.Should().Be(SimDataPairOutcome.NoTuning);
            own.Error.Should().BeNull();
        }
    }

    // ---- combined tuning ----

    private static CombinedTuningInstances Combined(string body, IReadOnlySet<ulong>? instances = null) =>
        TuningXml.ReadCombined(new CombinedTuningResource(new ResourceKey(0x62E94D38, 0, 1),
            Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\"?><combined>" + body + "</combined>")), instances);

    [Fact]
    public void Combined_ReferencesAreExpanded_AlsoToLaterAndNestedNodes()
    {
        var combined = Combined(
            "<g s=\"merged\"><U x=\"1\"><r n=\"a\" x=\"3\" /><T n=\"b\" x=\"2\">7</T></U><T x=\"3\">5</T></g>" +
            "<R n=\"buff\"><I c=\"Buff\" i=\"buff\" m=\"m\" n=\"buff_x\" s=\"74074\"><r n=\"t\" x=\"1\" /><r n=\"b\" x=\"2\" /></I></R>");

        var instance = combined.Instances[74074].Single();
        instance.Name.Should().Be("buff_x");
        instance.InstanceType.Should().Be("buff");
        instance.TryGetMember("t", out var t).Should().BeTrue();
        t!.TryGetMember("a", out var a).Should().BeTrue();
        a!.Text.Should().Be("5");
        instance.TryGetMember("b", out var b).Should().BeTrue();
        b!.Text.Should().Be("7");
    }

    [Fact]
    public void Combined_ReferenceCycle_IsRefused()
    {
        var act = () => Combined("<g s=\"merged\"><U x=\"1\"><r n=\"a\" x=\"2\" /></U><U x=\"2\"><r n=\"b\" x=\"1\" /></U></g>");

        act.Should().Throw<ResourceFormatException>().WithMessage("*cycle*");
    }

    [Fact]
    public void Combined_ReferenceToANodeItDoesNotHold_IsAnErrorOnlyWhereItIsCompared()
    {
        var combined = Combined(
            "<g s=\"merged\"><U x=\"1\"><r n=\"a\" x=\"99\" /></U></g>" +
            "<R n=\"buff\"><I c=\"Buff\" i=\"buff\" m=\"m\" n=\"buff_x\" s=\"74074\"><T n=\"c\">1</T><r n=\"other\" x=\"1\" /></I></R>");
        var tuning = combined.Instances[74074];

        ShouldAgree(SimDataTuningCheck.Compare(tuning, OneColumn("Int32", "1"), "test", null, All));

        var broken = SimData(Column("other", "Object"), "<U name=\"other\" schema=\"O\"><T name=\"a\">1</T></U>", """
            <Schema name="O" schema_hash="0x00000004"><Columns><Column name="a" type="Int32" flags="0x00000000"/></Columns></Schema>
            """);
        var result = SimDataTuningCheck.Compare(tuning, broken, "test", null, All);
        result.Outcome.Should().Be(SimDataPairOutcome.Error);
        result.Error.Should().Contain("99");
    }

    [Fact]
    public void Error_KeepsNoFindingsOrCountsFromBeforeIt()
    {
        var combined = Combined(
            "<g s=\"merged\"><U x=\"1\"><r n=\"a\" x=\"99\" /></U></g>" +
            "<R n=\"buff\"><I c=\"Buff\" i=\"buff\" m=\"m\" n=\"buff_x\" s=\"74074\"><T n=\"c\">2</T><r n=\"other\" x=\"1\" /></I></R>");
        var simData = SimData(Column("c", "Int32") + Column("other", "Object"),
            "<T name=\"c\">1</T><U name=\"other\" schema=\"O\"><T name=\"a\">1</T></U>", """
            <Schema name="O" schema_hash="0x00000004"><Columns><Column name="a" type="Int32" flags="0x00000000"/></Columns></Schema>
            """);

        var result = SimDataTuningCheck.Compare(combined.Instances[74074], simData, "test", null, All);

        result.Outcome.Should().Be(SimDataPairOutcome.Error);
        result.Findings.Should().BeEmpty("the difference of c was found before the error");
        result.Counts.Differ.Should().Be(0);
        result.Counts.Agree.Should().Be(0);
    }

    [Fact]
    public void Combined_InstancesOfOneId_AreKeptAndTheGroupChooses()
    {
        var combined = Combined(
            "<R n=\"simlighting\"><I c=\"A\" i=\"simlighting\" m=\"m\" n=\"default\" s=\"7\"><T n=\"c\">1</T></I></R>" +
            "<R n=\"buff\"><I c=\"B\" i=\"buff\" m=\"m\" n=\"default\" s=\"7\"><T n=\"c\">2</T></I></R>");

        combined.Instances[7].Select(i => i.InstanceType).Should().Equal("simlighting", "buff");
    }

    [Fact]
    public void Combined_OnlyTheRequestedInstancesAreRead()
    {
        var combined = Combined(
            "<R n=\"buff\"><I i=\"buff\" n=\"a\" s=\"1\" /><I i=\"buff\" n=\"b\" s=\"2\" /></R>" +
            "<R n=\"m\"><M n=\"mod\" s=\"3\"><C n=\"K\"><T n=\"c\">1</T></C></M><M n=\"empty\" s=\"4\" /></R>",
            new HashSet<ulong> { 2 });

        combined.Instances.Keys.Should().Equal(2UL);
        combined.ModuleClasses.Keys.Should().Equal("mod.K");
        combined.ModuleNames.Should().BeEquivalentTo(["mod", "empty"]);
    }

    [Fact]
    public void Combined_SharedClass_IsAModuleClass()
    {
        var combined = Combined(
            "<g s=\"merged\"><C x=\"1\"><L n=\"_elements\"><T ev=\"1\">LOW</T></L></C></g>" +
            "<R n=\"m\"><M n=\"enums\" s=\"3\"><r n=\"Level\" x=\"1\" /></M></R>");

        combined.ModuleClasses.Should().ContainKey("enums.Level");
    }

    // ---- inputs ----

    private static SimDataCheckInput.DataReader Bytes(byte[] data) => _ => ValueTask.FromResult<ReadOnlyMemory<byte>>(data);

    private static async Task<List<SimDataPairResult>> RunAsync(SimDataCheckInput input)
    {
        var results = new List<SimDataPairResult>();
        await foreach (var result in input.CheckAsync(All, TestContext.Current.CancellationToken))
            results.Add(result);
        return results;
    }

    [Fact]
    public async Task Input_ModuleTuning_PairsAClassByItsName_AndAClassThatTheModuleDoesNotStateWithDefaults()
    {
        // The SimData of module tuning pairs by the name of its instance (module.Class), not by its key.
        var input = new SimDataCheckInput();
        var module = "<M n=\"a.b\" s=\"7\"><C n=\"K\"><T n=\"c\">2</T></C></M>"u8.ToArray();
        input.Add(new ResourceKey(SimDataCheckInput.ModuleTuningTypeId, 0, 7), "module", module.Length, Bytes(module));
        input.Add(new ResourceKey(0x545AC67A, 1, 100), "stated", -1, Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">3</T>", name: "a.b.K")));
        input.Add(new ResourceKey(0x545AC67A, 1, 101), "not stated", -1, Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">3</T>", name: "a.b.Other")));
        input.Add(new ResourceKey(0x545AC67A, 1, 102), "other module", -1, Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">3</T>", name: "a.bb.K")));
        // A name of nearly the greatest length (4,096 bytes) with a dot after each letter. The tests of ModuleOf below
        // cover two parts of the cost of the search for its module: no string for a prefix, and one search for each
        // name. No test covers the third part, the limit by the longest module name, which only saves time.
        string dots = string.Join(".", Enumerable.Repeat("a", 2040));
        input.Add(new ResourceKey(0x545AC67A, 1, 103), "dots", -1, Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">3</T>", name: dots)));
        input.Add(new ResourceKey(0x545AC67A, 1, 104), "dots in the module", -1, Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">3</T>", name: "a.b." + dots)));

        var results = await RunAsync(input);

        results.Select(r => r.SimDataSource).Should().Equal("stated", "not stated", "other module", "dots", "dots in the module");
        results[0].Outcome.Should().Be(SimDataPairOutcome.Compared, results[0].Error);
        results[0].TuningSource.Should().Be("module");
        results[0].Findings.Should().ContainSingle(f => f.Status == SimDataCellStatus.Differ && f.Path == "c");
        results[1].Outcome.Should().Be(SimDataPairOutcome.Compared, results[1].Error);
        results[1].TuningSource.Should().Be("module");
        results[1].Findings.Should().NotContain(f => f.Status == SimDataCellStatus.Differ);
        results[2].Outcome.Should().Be(SimDataPairOutcome.NoTuning);
        results[3].Outcome.Should().Be(SimDataPairOutcome.NoTuning);
        results[4].Outcome.Should().Be(SimDataPairOutcome.Compared, results[4].Error);
        results[4].TuningSource.Should().Be("module");
    }

    [Fact]
    public async Task Input_ModuleName_PairsAClassThatIsNotStated_FromEachPlaceThatReadsAModule()
    {
        // A module name comes from three places: the combined tuning, the tuning file with the instance of the
        // SimData, and the module files that are read when a SimData needs one (the test above). Each place must
        // also raise the length of the longest module name, or the search for the module ends too early.
        var simData = Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">3</T>", name: "a.b.Other"));

        var fromCombined = new SimDataCheckInput();
        var combined = Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\"?><combined>" +
            "<R n=\"module\"><M n=\"a.b\" s=\"7\"><C n=\"K\"><T n=\"c\">2</T></C></M></R></combined>");
        fromCombined.Add(new ResourceKey(0x62E94D38, 0, 1), "combined", combined.Length, Bytes(combined));
        fromCombined.Add(new ResourceKey(0x545AC67A, 1, 100), "simdata", -1, simData);

        var fromSameInstance = new SimDataCheckInput();
        var module = "<M n=\"a.b\" s=\"7\"><C n=\"K\"><T n=\"c\">2</T></C></M>"u8.ToArray();
        fromSameInstance.Add(new ResourceKey(SimDataCheckInput.ModuleTuningTypeId, 0, 7), "module", module.Length, Bytes(module));
        fromSameInstance.Add(new ResourceKey(0x545AC67A, 1, 7), "simdata", -1, simData);

        var first = (await RunAsync(fromCombined)).Should().ContainSingle().Which;
        first.Outcome.Should().Be(SimDataPairOutcome.Compared, first.Error);
        first.TuningSource.Should().Be("combined");
        first.TuningFile.Should().Be("combined", "with no file the source is the file");
        first.TuningKey.Should().Be(new ResourceKey(0x62E94D38, 0, 1), "the key of the combined tuning");
        first.SimDataFile.Should().Be("simdata");
        var second = (await RunAsync(fromSameInstance)).Should().ContainSingle().Which;
        second.Outcome.Should().Be(SimDataPairOutcome.Compared, second.Error);
        second.TuningSource.Should().Be("module");
    }

    [Fact]
    public async Task Input_ResourceOfAPackage_GivesThePathOfTheFileAndTheKeys()
    {
        // A resource of a package: the source in messages holds the package and the key, the file is the package path.
        // The tuning is in another package than the SimData, and both packages hold other resources before it, so that
        // the key or the file of another entry fails the test.
        var simData = Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">3</T>", name: "x"));
        var tuning = "<I c=\"Buff\" i=\"buff\" m=\"buffs.buff\" n=\"x\" s=\"9\"><T n=\"c\">2</T></I>"u8.ToArray();
        var text = "not tuning"u8.ToArray();
        var input = new SimDataCheckInput();
        var tuningKey = new ResourceKey(0x6017E896, 0, 9);
        input.Add(new ResourceKey(0x220557DA, 0, 1), "p.package:stbl", "p.package", text.Length, Bytes(text));
        input.Add(new ResourceKey(0x220557DA, 0, 2), "t.package:stbl", "t.package", text.Length, Bytes(text));
        input.Add(tuningKey, "t.package:tuning", "t.package", tuning.Length, Bytes(tuning));
        input.Add(new ResourceKey(0x545AC67A, 0x0017E8F6, 9), "p.package:simdata", "p.package", -1, simData);

        var result = (await RunAsync(input)).Should().ContainSingle().Which;

        result.Outcome.Should().Be(SimDataPairOutcome.Compared, result.Error);
        result.SimDataSource.Should().Be("p.package:simdata");
        result.SimDataFile.Should().Be("p.package");
        result.TuningSource.Should().Be("t.package:tuning");
        result.TuningFile.Should().Be("t.package");
        result.TuningKey.Should().Be(tuningKey);

        var update = await SingleUpdateAsync(input);
        update.Outcome.Should().Be(SimDataUpdateOutcome.Updated);
        update.SimDataFile.Should().Be("p.package");
        update.TuningSource.Should().Be("t.package:tuning");
        update.TuningFile.Should().Be("t.package");
        update.TuningKey.Should().Be(tuningKey);
    }

    [Theory]
    [InlineData("instance")]
    [InlineData("module class")]
    [InlineData("module class that the module does not state")]
    public async Task Input_EntriesThatShareASource_GiveTheKeyOfTheTuningThatPairs(string kind)
    {
        // The public Add does not ask for a unique source. A string table with the same source and file as the tuning
        // comes first: the key of the result must be the key of the tuning, not the key of the first entry with that
        // source (review cycle 2, round 3).
        var text = "not tuning"u8.ToArray();
        var (tuningKey, tuning, simDataKey, name) = kind switch
        {
            "instance" => (new ResourceKey(0x6017E896, 0, 9),
                "<I c=\"Buff\" i=\"buff\" m=\"buffs.buff\" n=\"x\" s=\"9\"><T n=\"c\">2</T></I>"u8.ToArray(),
                new ResourceKey(0x545AC67A, 0x0017E8F6, 9), "x"),
            "module class" => (new ResourceKey(SimDataCheckInput.ModuleTuningTypeId, 0, 7),
                "<M n=\"a.b\" s=\"7\"><C n=\"K\"><T n=\"c\">2</T></C></M>"u8.ToArray(),
                new ResourceKey(0x545AC67A, 1, 100), "a.b.K"),
            _ => (new ResourceKey(SimDataCheckInput.ModuleTuningTypeId, 0, 7),
                "<M n=\"a.b\" s=\"7\"><C n=\"K\"><T n=\"c\">2</T></C></M>"u8.ToArray(),
                new ResourceKey(0x545AC67A, 1, 100), "a.b.Other"),
        };
        var input = new SimDataCheckInput();
        input.Add(new ResourceKey(0x220557DA, 0, 1), "mod.package", "mod.package", text.Length, Bytes(text));
        input.Add(tuningKey, "mod.package", "mod.package", tuning.Length, Bytes(tuning));
        input.Add(simDataKey, "mod.package", "mod.package", -1, Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">3</T>", name: name)));

        var result = (await RunAsync(input)).Should().ContainSingle().Which;

        result.Outcome.Should().Be(SimDataPairOutcome.Compared, result.Error);
        result.TuningSource.Should().Be("mod.package");
        result.TuningFile.Should().Be("mod.package");
        result.TuningKey.Should().Be(tuningKey);

        var update = await SingleUpdateAsync(input);
        update.TuningKey.Should().Be(tuningKey);
        update.TuningFile.Should().Be("mod.package");
    }

    [Fact]
    public async Task Input_CombinedTuningThatCannotBeRead_GivesAnErrorWithItsOwnKey()
    {
        // The error of a combined tuning that cannot be read names that combined tuning: SimDataKey is its key, as the
        // guide and the JSON "key" say (review cycle 2, round 4).
        var combinedKey = new ResourceKey(0x62E94D38, 0, 1);
        var input = new SimDataCheckInput();
        input.Add(combinedKey, "g.package:combined", "g.package", -1, _ => throw new InvalidDataException("damaged"));
        // The combined tuning is read only when the input has a SimData.
        input.Add(new ResourceKey(0x545AC67A, 0x0017E8F6, 9), "g.package:simdata", "g.package", -1,
            Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">3</T>", name: "x")));

        var result = (await RunAsync(input)).Should().ContainSingle(r => r.Outcome == SimDataPairOutcome.Error).Which;
        result.SimDataKey.Should().Be(combinedKey);
        result.SimDataSource.Should().Be("g.package:combined");
        result.SimDataFile.Should().Be("g.package");

        var updates = new List<SimDataUpdateResult>();
        await foreach (var one in input.UpdateAsync(cancellationToken: TestContext.Current.CancellationToken))
            updates.Add(one);
        updates.Should().ContainSingle(r => r.Outcome == SimDataUpdateOutcome.Error).Which.SimDataKey.Should().Be(combinedKey);
    }

    private static async Task<SimDataUpdateResult> SingleUpdateAsync(SimDataCheckInput input)
    {
        var results = new List<SimDataUpdateResult>();
        await foreach (var result in input.UpdateAsync(cancellationToken: TestContext.Current.CancellationToken))
            results.Add(result);
        return results.Should().ContainSingle().Which;
    }

    [Fact]
    public void ModuleOf_MakesNoStringForAPrefix()
    {
        // A name can have about 2,000 dots. One string for each prefix was 8 MB for one name (review round 6: 16 GB
        // for a 12 KB file with 2,000 rows). The module name is long, so the search tries every prefix.
        string name = string.Join(".", Enumerable.Repeat("a", 2040));
        var moduleNames = new Dictionary<string, string>(StringComparer.Ordinal) { [new string('z', 4000)] = "module" };
        var known = new Dictionary<string, string?>(StringComparer.Ordinal);
        known.EnsureCapacity(4);

        long before = GC.GetAllocatedBytesForCurrentThread();
        string? module = SimDataCheckInput.ModuleOf(name, moduleNames, 4000, known);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        module.Should().BeNull();
        allocated.Should().BeLessThan(64 * 1024);
    }

    [Fact]
    public void ModuleOf_KeepsTheAnswerOfAName()
    {
        // The rows of a table can share one long name, so the search runs one time for each name. The second call
        // does not search: it gives the kept answer, also after the module names changed.
        var moduleNames = new Dictionary<string, string>(StringComparer.Ordinal) { ["a.b"] = "module" };
        var known = new Dictionary<string, string?>(StringComparer.Ordinal);

        SimDataCheckInput.ModuleOf("a.b.K", moduleNames, 3, known).Should().Be("module");
        SimDataCheckInput.ModuleOf("x.K", moduleNames, 3, known).Should().BeNull();
        moduleNames.Clear();
        moduleNames.Add("x", "other");

        SimDataCheckInput.ModuleOf("a.b.K", moduleNames, 3, known).Should().Be("module");
        SimDataCheckInput.ModuleOf("x.K", moduleNames, 3, known).Should().BeNull();
        known.Should().HaveCount(2);
    }

    [Fact]
    public async Task Input_PairsByInstanceAndGoesOnAfterAnError()
    {
        var input = new SimDataCheckInput();
        var tuning = "<I c=\"Buff\" i=\"buff\" m=\"buffs.buff\" n=\"buff_x\" s=\"74074\"><T n=\"c\">2</T></I>"u8.ToArray();
        input.Add(new ResourceKey(0x6017E896, BuffGroup, 74074), "tuning", tuning.Length, Bytes(tuning));
        input.Add(new ResourceKey(0x545AC67A, BuffGroup, 74074), "simdata", -1, Bytes(OneColumn("Int32", "3")));
        input.Add(new ResourceKey(0x6017E896, BuffGroup, 5), "broken tuning", -1, Bytes("<I n=\"y\" s=\"5\"><T n=\"c\">1</I>"u8.ToArray()));
        input.Add(new ResourceKey(0x545AC67A, BuffGroup, 5), "simdata 2", -1, Bytes(OneColumn("Int32", "3")));
        input.Add(new ResourceKey(0x545AC67A, BuffGroup, 6), "alone", -1, Bytes(OneColumn("Int32", "3")));
        input.Add(new ResourceKey(0x545AC67A, BuffGroup, 8), "unreadable", -1, _ => throw new InvalidDataException("bad zlib"));
        input.Add(new ResourceKey(0x545AC67A, BuffGroup, 9), "deleted", 0, Bytes([]));

        var results = await RunAsync(input);

        results.Select(r => r.SimDataSource).Should().Equal("simdata", "simdata 2", "alone", "unreadable", "deleted");
        results[0].Outcome.Should().Be(SimDataPairOutcome.Compared);
        results[0].TuningSource.Should().Be("tuning");
        results[0].Findings.Should().ContainSingle(f => f.Status == SimDataCellStatus.Differ && f.Path == "c");
        results[1].Outcome.Should().Be(SimDataPairOutcome.Error);
        results[1].Error.Should().Contain("broken tuning");
        results[2].Outcome.Should().Be(SimDataPairOutcome.NoTuning);
        results[3].Outcome.Should().Be(SimDataPairOutcome.Error);
        results[3].Error.Should().Contain("bad zlib");
        results[4].Outcome.Should().Be(SimDataPairOutcome.Empty);
    }

    [Fact]
    public async Task Input_ReaderWithNoPermission_GivesAnErrorForThatResourceAndGoesOn()
    {
        var input = new SimDataCheckInput();
        var tuning = "<I c=\"Buff\" i=\"buff\" m=\"buffs.buff\" n=\"buff_x\" s=\"74074\"><T n=\"c\">3</T></I>"u8.ToArray();
        input.Add(new ResourceKey(0x6017E896, BuffGroup, 1), "locked tuning", -1, _ => throw new UnauthorizedAccessException("no permission"));
        input.Add(new ResourceKey(0x545AC67A, BuffGroup, 1), "sd 1", -1, Bytes(OneColumn("Int32", "3")));
        input.Add(new ResourceKey(0x545AC67A, BuffGroup, 2), "locked sd", -1, _ => throw new UnauthorizedAccessException("no permission"));
        input.Add(new ResourceKey(0x62E94D38, 0, 3), "locked combined", -1, _ => throw new UnauthorizedAccessException("no permission"));
        input.Add(new ResourceKey(0x6017E896, BuffGroup, 74074), "tuning", tuning.Length, Bytes(tuning));
        input.Add(new ResourceKey(0x545AC67A, BuffGroup, 74074), "sd", -1, Bytes(OneColumn("Int32", "3")));

        var results = await RunAsync(input);

        results.Select(r => (r.SimDataSource, r.Outcome)).Should().Equal(
            ("locked combined", SimDataPairOutcome.Error),
            ("sd 1", SimDataPairOutcome.Error),
            ("locked sd", SimDataPairOutcome.Error),
            ("sd", SimDataPairOutcome.Compared));
        results.Take(3).Should().AllSatisfy(r => r.Error.Should().Contain("no permission"));
    }

    [Fact]
    public async Task Input_GroupChoosesBetweenTuningsOfOneInstance()
    {
        var combined = Encoding.UTF8.GetBytes("<combined>" +
            "<R n=\"simlighting\"><I c=\"A\" i=\"simlighting\" m=\"m\" n=\"default\" s=\"7\"><T n=\"c\">1</T></I></R>" +
            "<R n=\"buff\"><I c=\"B\" i=\"buff\" m=\"m\" n=\"default\" s=\"7\"><T n=\"c\">2</T></I></R></combined>");
        var input = new SimDataCheckInput();
        input.Add(new ResourceKey(0x62E94D38, 0, 1), "combined", combined.Length, Bytes(combined));
        input.Add(new ResourceKey(0x545AC67A, BuffGroup, 7), "buff simdata", -1, Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">2</T>", name: "default")));
        input.Add(new ResourceKey(0x545AC67A, 0x00ABCDEF, 7), "other simdata", -1, Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">9</T>", name: "default")));

        var results = await RunAsync(input);

        results[0].Outcome.Should().Be(SimDataPairOutcome.Compared);
        results[0].Counts.Differ.Should().Be(0);
        results[1].Outcome.Should().Be(SimDataPairOutcome.NoTuning);
        results[1].Warnings.Should().ContainSingle().Which.Should().Contain("2 tunings");
    }

    [Fact]
    public async Task Input_ModuleSimData_FindsTheModuleFileByItsName()
    {
        var module = "<M n=\"ui.ui_tuning\" s=\"1\"><C n=\"UiTuning\"><T n=\"c\">4</T></C></M>"u8.ToArray();
        var empty = "<M n=\"objects.hovertip\" s=\"2\" />"u8.ToArray();
        var input = new SimDataCheckInput();
        input.Add(new ResourceKey(0x03B33DDF, 0, 1), "module", module.Length, Bytes(module));
        input.Add(new ResourceKey(0x03B33DDF, 0, 2), "empty module", empty.Length, Bytes(empty));
        input.Add(new ResourceKey(0x545AC67A, SimDataTuningCheck.ModuleGroup, SimDataTuningCheck.Fnv64Lower("ui.ui_tuning.UiTuning")), "sd", -1,
            Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">5</T>", name: "ui.ui_tuning.UiTuning")));
        input.Add(new ResourceKey(0x545AC67A, SimDataTuningCheck.ModuleGroup, 2), "sd empty", -1,
            Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">5</T>", name: "objects.hovertip.HovertipTuning")));

        var results = await RunAsync(input);

        results[0].Outcome.Should().Be(SimDataPairOutcome.Compared);
        results[0].TuningSource.Should().Be("module");
        results[0].Findings.Should().ContainSingle(f => f.Status == SimDataCellStatus.Differ && f.Path == "c");
        results[1].Outcome.Should().Be(SimDataPairOutcome.Compared);
        results[1].Counts.NotJudgedFor(SimDataNotJudgedReason.Default).Should().Be(1);
    }

    [Fact]
    public async Task Input_ModuleFileThatCannotBeRead_GivesAnErrorForTheSimDataOfAModuleClass_AndNoTuningForAnotherSimData()
    {
        // The class of the SimData can be in the module tuning file that cannot be read, so "no tuning" would say
        // more than the check knows (GitHub issue 355). A SimData whose name has no dot is no module class.
        var broken = "<M n=\"ui.ui_tuning\" s=\"1\"><C n=\"UiTuning\"><T n=\"c\">4</T></C>"u8.ToArray();
        var input = new SimDataCheckInput();
        input.Add(new ResourceKey(0x03B33DDF, 0, 1), "broken module", broken.Length, Bytes(broken));
        input.Add(new ResourceKey(0x545AC67A, SimDataTuningCheck.ModuleGroup, 5), "sd module", -1,
            Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">5</T>", name: "ui.ui_tuning.UiTuning")));
        input.Add(new ResourceKey(0x545AC67A, 0x1234, 6), "sd plain", -1,
            Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">5</T>", name: "buff_plain")));

        var results = await RunAsync(input);

        results[0].Outcome.Should().Be(SimDataPairOutcome.Error);
        results[0].Error.Should().StartWith("the module tuning broken module cannot be read, so its classes are not known: ");
        results[1].Outcome.Should().Be(SimDataPairOutcome.NoTuning);
    }

    [Fact]
    public async Task Input_ModuleFileThatCannotBeRead_AndACombinedTuningThatNamesTheModule_GivesAnError_AndAClassThatTheCombinedTuningStatesIsCompared()
    {
        // The combined tuning names the module and states the class Other, not the class UiTuning. Without the broken
        // file, UiTuning would be a class with defaults only. The broken file can state a value for it, so a
        // comparison with defaults would say more than the check knows.
        var broken = "<M n=\"ui.ui_tuning\" s=\"1\"><C n=\"UiTuning\"><T n=\"c\">4</T></C>"u8.ToArray();
        var combined = "<combined><R n=\"module\"><M n=\"ui.ui_tuning\" s=\"2\"><C n=\"Other\"><T n=\"c\">5</T></C></M></R></combined>"u8.ToArray();
        var input = new SimDataCheckInput();
        input.Add(new ResourceKey(SimDataCheckInput.CombinedTuningTypeId, 0, 9), "combined", combined.Length, Bytes(combined));
        input.Add(new ResourceKey(0x03B33DDF, 0, 1), "broken module", broken.Length, Bytes(broken));
        input.Add(new ResourceKey(0x545AC67A, SimDataTuningCheck.ModuleGroup, 5), "sd", -1,
            Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">5</T>", name: "ui.ui_tuning.UiTuning")));
        input.Add(new ResourceKey(0x545AC67A, SimDataTuningCheck.ModuleGroup, 6), "sd other", -1,
            Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">5</T>", name: "ui.ui_tuning.Other")));

        var results = await RunAsync(input);

        results[0].Outcome.Should().Be(SimDataPairOutcome.Error);
        results[0].Error.Should().StartWith("the module tuning broken module cannot be read, so its classes are not known: ");
        results[1].Outcome.Should().Be(SimDataPairOutcome.Compared);
        results[1].Findings.Should().NotContain(f => f.Status == SimDataCellStatus.Differ);
    }

    [Theory]
    [InlineData("x<M n=\"ui.ui_tuning\" s=\"1\"><C n=\"UiTuning\"><T n=\"c\">4</T></C></M>", true, "The tuning is not valid XML. ")]
    [InlineData("x<M n=\"ui.ui_tuning\" s=\"1\"><C n=\"UiTuning\"><T n=\"c\">4</T></C></M>", false, "The tuning is not valid XML. ")]
    [InlineData("<Module n=\"ui.ui_tuning\" />", true, "The root element <Module> is not <I> or <M>.")]
    [InlineData("<Module n=\"ui.ui_tuning\" />", false, "The root element <Module> is not <I> or <M>.")]
    [InlineData("not XML", false, "The tuning is not valid XML. ")]
    public async Task Input_ModuleFileWhoseDataIsNotTuningXml_GivesAnErrorForTheModuleSimData(string text, bool ownFirst, string reason)
    {
        // The start of the data does not look like tuning, but the type says that it is module tuning: its classes are
        // not known, as for a file with an XML error. The SimData of the instance of the file reads it as the tuning
        // of its instance, and the SimData of another instance through the read of the module files.
        var input = new SimDataCheckInput();
        input.Add(new ResourceKey(0x03B33DDF, 0, 1), "odd module", text.Length, Bytes(Encoding.UTF8.GetBytes(text)));
        void AddOwn() => input.Add(new ResourceKey(0x545AC67A, SimDataTuningCheck.ModuleGroup, 1), "sd own", -1,
            Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">5</T>", name: "ui.ui_tuning.UiTuning")));
        if (ownFirst) AddOwn();
        input.Add(new ResourceKey(0x545AC67A, SimDataTuningCheck.ModuleGroup, 5), "sd other", -1,
            Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">5</T>", name: "ui.ui_tuning.UiTuning")));
        if (!ownFirst) AddOwn();

        var results = await RunAsync(input);

        results.Should().HaveCount(2).And.OnlyContain(r => r.Outcome == SimDataPairOutcome.Error);
        results.Single(r => r.SimDataSource == "sd other").Error.Should()
            .StartWith("the module tuning odd module cannot be read, so its classes are not known: " + reason);
        results.Single(r => r.SimDataSource == "sd own").Error.Should().StartWith("the tuning odd module cannot be read: " + reason);
    }

    [Theory]
    [InlineData("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<!-- LONG -->\n", false)]
    [InlineData("<!-- LONG -->", false)]
    [InlineData("", true)]
    public async Task Input_ModuleFileInUtf16OrWithALongComment_IsRead(string before, bool utf16)
    {
        // A comment of more than 4 KiB before the root, and UTF-16: valid tuning for the XML reader. The module
        // SimData is compared, and gets no error. The type makes a module tuning file tuning, so this was so also
        // when the quick test refused such data (before GitHub issue 372).
        string text = before.Replace("LONG", new string('c', 5000), StringComparison.Ordinal)
            + "<M n=\"ui.ui_tuning\" s=\"1\"><C n=\"UiTuning\"><T n=\"c\">4</T></C></M>";
        byte[] module = utf16 ? [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(text)] : Encoding.UTF8.GetBytes(text);
        var input = new SimDataCheckInput();
        input.Add(new ResourceKey(0x03B33DDF, 0, 1), "module", module.Length, Bytes(module));
        input.Add(new ResourceKey(0x545AC67A, SimDataTuningCheck.ModuleGroup, 5), "sd", -1,
            Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">5</T>", name: "ui.ui_tuning.UiTuning")));

        var results = await RunAsync(input);

        results.Should().ContainSingle().Which.Outcome.Should().Be(SimDataPairOutcome.Compared);
        results[0].Findings.Should().ContainSingle(f => f.Status == SimDataCellStatus.Differ && f.Path == "c");
    }

    [Theory]
    [InlineData(new byte[] { 0x4C, 0x6F, 0xA7, 0x94, 0x93, 0x40 })]
    [InlineData(new byte[] { 0xEF, 0xBB, 0xBF, 0x80, 0x3C, 0x4D })]
    [InlineData(new byte[] { 0x00, 0x00, 0xFE, 0xFF, 0x00, 0x11, 0x00, 0x00 })]
    public async Task Input_ModuleFileWhoseFirstBytesStopTheXmlReader_GivesAnErrorForTheModuleSimData_AndTheCheckGoesOn(byte[] data)
    {
        // The XML reader throws for these bytes when it is made, before it reads an element: the mark of an encoding
        // that the system does not have, a byte that is not valid after a UTF-8 byte order mark, and a code unit above
        // U+10FFFF after a UTF-32 byte order mark. That must be the error of the pair, and the check of the other
        // SimData must go on.
        var tuning = "<I c=\"Buff\" i=\"buff\" m=\"buffs.buff\" n=\"buff_plain\" s=\"6\"><T n=\"c\">7</T></I>"u8.ToArray();
        var input = new SimDataCheckInput();
        input.Add(new ResourceKey(0x03B33DDF, 0, 1), "damaged module", data.Length, Bytes(data));
        input.Add(new ResourceKey(0x6017E896, 0, 6), "tuning", tuning.Length, Bytes(tuning));
        input.Add(new ResourceKey(0x545AC67A, SimDataTuningCheck.ModuleGroup, 5), "sd module", -1,
            Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">5</T>", name: "ui.ui_tuning.UiTuning")));
        input.Add(new ResourceKey(0x545AC67A, SimDataTuningCheck.Fnv24Lower("buff"), 6), "sd plain", -1,
            Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">5</T>", name: "buff_plain")));

        var results = await RunAsync(input);

        results.Should().HaveCount(2);
        results[0].Outcome.Should().Be(SimDataPairOutcome.Error);
        results[0].Error.Should().StartWith(
            "the module tuning damaged module cannot be read, so its classes are not known: The tuning is not valid XML. ");
        results[1].Outcome.Should().Be(SimDataPairOutcome.Compared);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Input_ModuleFileOverTheSizeLimit_GivesAnErrorForTheModuleSimData(bool sizeKnown)
    {
        // With a known size the data is not read. With no known size (-1) the data is read, and its length decides.
        long size = TuningXml.MaxTuningFileSize + 1L;
        var data = new byte[sizeKnown ? 4 : size];
        var input = new SimDataCheckInput();
        input.Add(new ResourceKey(0x03B33DDF, 0, 1), "large module", sizeKnown ? size : -1, Bytes(data));
        input.Add(new ResourceKey(0x545AC67A, SimDataTuningCheck.ModuleGroup, 5), "sd", -1,
            Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">5</T>", name: "ui.ui_tuning.UiTuning")));

        var results = await RunAsync(input);

        results.Should().ContainSingle().Which.Outcome.Should().Be(SimDataPairOutcome.Error);
        results[0].Error.Should().Be("the module tuning large module cannot be read, so its classes are not known: "
            + $"The tuning file has {size} bytes, more than the limit of {TuningXml.MaxTuningFileSize}.");
    }

    [Fact]
    public async Task Input_ModuleFileWithNoData_AndAResourceOfAnotherTypeThatIsNotTuning_GiveNoError()
    {
        // No data marks a deleted resource. A resource of another type with the instance of the SimData (an image,
        // for example) is no tuning file, and that is no error.
        var image = "not XML"u8.ToArray();
        var input = new SimDataCheckInput();
        input.Add(new ResourceKey(0x03B33DDF, 0, 1), "empty module", 0, Bytes([]));
        input.Add(new ResourceKey(0x00B2D882, 0, 5), "image", image.Length, Bytes(image));
        input.Add(new ResourceKey(0x545AC67A, SimDataTuningCheck.ModuleGroup, 5), "sd", -1,
            Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">5</T>", name: "ui.ui_tuning.UiTuning")));

        var results = await RunAsync(input);

        results.Should().ContainSingle().Which.Outcome.Should().Be(SimDataPairOutcome.NoTuning);
    }

    [Fact]
    public async Task Input_ModuleFileThatCannotBeRead_GivesNoErrorToASimDataThatPairsWithATuningOfItsInstance()
    {
        // The SimData has a name with a dot, and it pairs with the instance tuning of its instance. The broken module
        // file has nothing to do with it, so the pair is compared.
        var broken = "<M n=\"ui.ui_tuning\" s=\"1\"><C n=\"UiTuning\"><T n=\"c\">4</T></C>"u8.ToArray();
        var tuning = "<I c=\"Buff\" i=\"buff\" m=\"buffs.buff\" n=\"buff.dotted\" s=\"5\"><T n=\"c\">7</T></I>"u8.ToArray();
        var input = new SimDataCheckInput();
        input.Add(new ResourceKey(0x03B33DDF, 0, 1), "broken module", broken.Length, Bytes(broken));
        input.Add(new ResourceKey(0x6017E896, 0, 5), "tuning", tuning.Length, Bytes(tuning));

        // The module SimData comes first: it makes the check read the broken file, so the error is known when the
        // SimData with the instance tuning is paired.
        input.Add(new ResourceKey(0x545AC67A, SimDataTuningCheck.ModuleGroup, 7), "sd module", -1,
            Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">5</T>", name: "ui.ui_tuning.UiTuning")));
        input.Add(new ResourceKey(0x545AC67A, SimDataTuningCheck.Fnv24Lower("buff"), 5), "sd", -1,
            Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">5</T>", name: "buff.dotted")));

        var results = await RunAsync(input);

        results.Should().HaveCount(2);
        results[0].Outcome.Should().Be(SimDataPairOutcome.Error, "the module file error is known from here on");
        results[1].Outcome.Should().Be(SimDataPairOutcome.Compared);
        results[1].Findings.Should().ContainSingle(f => f.Status == SimDataCellStatus.Differ && f.Path == "c");
    }

    [Fact]
    public async Task Input_ModuleFileThatCannotBeRead_KeepsThePairingWarningOfASimDataWithTwoTuningsOfItsInstance()
    {
        // Two instance tunings have the instance, and the group of the SimData chooses none: that result with its
        // warning stays, and the broken module file adds no error.
        var broken = "<M n=\"ui.ui_tuning\" s=\"1\"><C n=\"UiTuning\"><T n=\"c\">4</T></C>"u8.ToArray();
        var first = "<I c=\"Buff\" i=\"buff\" m=\"buffs.buff\" n=\"buff.dotted\" s=\"5\"><T n=\"c\">7</T></I>"u8.ToArray();
        var second = "<I c=\"Trait\" i=\"trait\" m=\"traits.traits\" n=\"trait.dotted\" s=\"5\"><T n=\"c\">7</T></I>"u8.ToArray();
        var input = new SimDataCheckInput();
        input.Add(new ResourceKey(0x03B33DDF, 0, 1), "broken module", broken.Length, Bytes(broken));
        input.Add(new ResourceKey(0x6017E896, 0, 5), "first", first.Length, Bytes(first));
        input.Add(new ResourceKey(0xCB5FDDC7, 0, 5), "second", second.Length, Bytes(second));
        input.Add(new ResourceKey(0x545AC67A, SimDataTuningCheck.ModuleGroup, 7), "sd module", -1,
            Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">5</T>", name: "ui.ui_tuning.UiTuning")));
        input.Add(new ResourceKey(0x545AC67A, 0x00123456, 5), "sd", -1,
            Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">5</T>", name: "buff.dotted")));

        var results = await RunAsync(input);

        results.Should().HaveCount(2);
        results[0].Outcome.Should().Be(SimDataPairOutcome.Error, "the module file error is known from here on");
        results[1].Outcome.Should().NotBe(SimDataPairOutcome.Error);
        results[1].Error.Should().BeNull();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Input_ModuleFileThatCannotBeRead_WithASimDataOfItsInstance_GivesAnErrorForAModuleSimDataOfAnotherInstance(bool ownFirst)
    {
        // The SimData of instance 1 reads the file as the tuning of its instance. A module SimData of another instance
        // must get the error of that file too, before and after that SimData in the input.
        var broken = "<M n=\"ui.ui_tuning\" s=\"1\"><C n=\"UiTuning\"><T n=\"c\">4</T></C>"u8.ToArray();
        var input = new SimDataCheckInput();
        input.Add(new ResourceKey(0x03B33DDF, 0, 1), "broken module", broken.Length, Bytes(broken));
        void AddOwn() => input.Add(new ResourceKey(0x545AC67A, SimDataTuningCheck.ModuleGroup, 1), "sd own", -1,
            Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">5</T>", name: "ui.ui_tuning.Other")));
        if (ownFirst) AddOwn();
        input.Add(new ResourceKey(0x545AC67A, SimDataTuningCheck.ModuleGroup, 5), "sd other", -1,
            Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">5</T>", name: "ui.ui_tuning.UiTuning")));
        if (!ownFirst) AddOwn();

        var results = await RunAsync(input);

        results.Should().HaveCount(2).And.OnlyContain(r => r.Outcome == SimDataPairOutcome.Error);
        results.Single(r => r.SimDataSource == "sd other").Error.Should()
            .StartWith("the module tuning broken module cannot be read, so its classes are not known: ");
    }

    [Fact]
    public async Task Input_ModuleFileThatCannotBeRead_GivesTheFileAndTheReasonAsData_ToEachSimDataThatHasItsError()
    {
        // GitHub issue 365: a caller gives the reason one time for many SimData, so each such result holds the file
        // and the reason as data. The results of one call hold the same list with the same objects. Another call
        // (UpdateAsync here) makes new objects with the same parts. Another error has no file.
        var broken = "<M n=\"ui.ui_tuning\" s=\"1\"><C n=\"UiTuning\"><T n=\"c\">4</T></C>"u8.ToArray();
        var moduleKey = new ResourceKey(0x03B33DDF, 0, 1);
        var input = new SimDataCheckInput();
        input.Add(moduleKey, "p.package:broken", "p.package", broken.Length, Bytes(broken));
        for (ulong i = 0; i < 3; i++)
        {
            input.Add(new ResourceKey(0x545AC67A, SimDataTuningCheck.ModuleGroup, 5 + i), $"sd {i}", -1,
                Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">5</T>", name: $"ui.ui_tuning.Class{i}")));
        }

        input.Add(new ResourceKey(0x545AC67A, 0x1234, 9), "sd damaged", -1, Bytes("DATA\x01\x01"u8.ToArray()));

        var results = await RunAsync(input);
        var updates = new List<SimDataUpdateResult>();
        await foreach (var update in input.UpdateAsync(cancellationToken: TestContext.Current.CancellationToken))
            updates.Add(update);

        var files = results[0].UnreadModuleTuning;
        var file = files.Should().ContainSingle().Subject;
        file.Source.Should().Be("p.package:broken");
        file.File.Should().Be("p.package");
        file.Key.Should().Be(moduleKey);
        file.Reason.Should().StartWith("The tuning is not valid XML. ");
        string error = "the module tuning p.package:broken cannot be read, so its classes are not known: " + file.Reason;
        SimDataUnreadModuleTuning.ErrorOf(files).Should().Be(error);
        SimDataUnreadModuleTuning.ShortErrorOf(files).Should().Be("the module tuning p.package:broken cannot be read");
        results.Take(3).Should().OnlyContain(r => r.Error == error && r.UnreadModuleTuning.SequenceEqual(files));
        results[3].Outcome.Should().Be(SimDataPairOutcome.Error);
        results[3].UnreadModuleTuning.Should().BeEmpty("the SimData itself cannot be read");
        results[3].Error.Should().StartWith("the SimData cannot be read");
        // Another call reads the files again and makes new objects: each one is equal only to itself.
        var updateFiles = updates[0].UnreadModuleTuning;
        updateFiles.Should().ContainSingle().Which.Should().NotBeSameAs(file);
        (updateFiles[0].Source, updateFiles[0].File, updateFiles[0].Key, updateFiles[0].Reason).Should()
            .Be((file.Source, file.File, file.Key, file.Reason));
        updates.Take(3).Should().OnlyContain(u => u.Outcome == SimDataUpdateOutcome.Error && u.Error == error
            && ReferenceEquals(u.UnreadModuleTuning, updateFiles));
        updates[3].UnreadModuleTuning.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Input_SeveralModuleFilesThatCannotBeRead_GiveEachFileOneTime_ToEachSimDataThatHasTheirError(bool ownFirst)
    {
        // The class of a module SimData can be in each module tuning file that cannot be read, so each such result
        // names them all, also the first one. The file "own" has the instance of a SimData: that SimData reads it as
        // the tuning of its instance, before or after the read of every module file, and the list has it one time.
        var broken = "<M n=\"ui.ui_tuning\" s=\"1\"><C n=\"UiTuning\"><T n=\"c\">4</T></C>"u8.ToArray();
        var notXml = "x<M n=\"a.b\" s=\"2\"></M>"u8.ToArray();
        var input = new SimDataCheckInput();
        input.Add(new ResourceKey(0x03B33DDF, 0, 1), "own", broken.Length, Bytes(broken));
        input.Add(new ResourceKey(0x03B33DDF, 0, 2), "second", notXml.Length, Bytes(notXml));
        input.Add(new ResourceKey(0x03B33DDF, 0, 3), "large", TuningXml.MaxTuningFileSize + 1L, Bytes(broken));
        void AddOwn() => input.Add(new ResourceKey(0x545AC67A, SimDataTuningCheck.ModuleGroup, 1), "sd own", -1,
            Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">5</T>", name: "ui.ui_tuning.Other")));
        if (ownFirst) AddOwn();
        for (ulong i = 0; i < 2; i++)
        {
            input.Add(new ResourceKey(0x545AC67A, SimDataTuningCheck.ModuleGroup, 5 + i), $"sd {i}", -1,
                Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">5</T>", name: $"ui.ui_tuning.Class{i}")));
        }

        if (!ownFirst) AddOwn();

        var results = await RunAsync(input);

        results.Should().HaveCount(3).And.OnlyContain(r => r.Outcome == SimDataPairOutcome.Error);
        var ofModule = results.Where(r => r.SimDataSource != "sd own").ToList();
        var files = ofModule[0].UnreadModuleTuning;
        files.Select(f => f.Source).Should().Equal("own", "second", "large");
        files[2].Reason.Should().StartWith("The tuning file has ");
        ofModule.Should().HaveCount(2).And.OnlyContain(r => r.UnreadModuleTuning.SequenceEqual(files), "each such result has every file");
        ofModule[0].Error.Should().StartWith("3 module tuning files cannot be read, so their classes are not known. The first is own: The tuning is not valid XML. ");
        // The SimData with the instance of a file has the error of the tuning of its instance, with the reason of
        // that one file, and no list.
        var own = results.Single(r => r.SimDataSource == "sd own");
        own.Error.Should().StartWith("the tuning own cannot be read: The tuning is not valid XML. ");
        own.UnreadModuleTuning.Should().BeEmpty();
        SimDataUnreadModuleTuning.ShortErrorOf(files).Should().Be("3 module tuning files cannot be read (the first is own)");
    }

    [Fact]
    public void UnreadModuleTuningSet_GivesEachFileOneTime_AndDoesNotLookIntoAListASecondTime()
    {
        var a = new SimDataUnreadModuleTuning("a", "p", new ResourceKey(0x03B33DDF, 0, 1), "ra");
        var b = new SimDataUnreadModuleTuning("b", "p", new ResourceKey(0x03B33DDF, 0, 2), "rb");
        var c = new SimDataUnreadModuleTuning("c", "p", new ResourceKey(0x03B33DDF, 0, 3), "rc");
        var first = new List<SimDataUnreadModuleTuning> { a, b };
        var set = new SimDataUnreadModuleTuningSet();

        set.AddNew([]).Should().BeEmpty();
        set.AddNew(first).Should().Equal(a, b);
        set.AddNew(first).Should().BeEmpty("the set saw this list");
        // Another list with a file that the set holds gives only the new one. The set knows a file by its object: an
        // object with the same parts is another resource with the same key and the same reason, and it is new.
        var twin = new SimDataUnreadModuleTuning(b.Source, b.File, b.Key, b.Reason);
        var added = set.AddNew([b, c, twin]);
        added.Should().HaveCount(2);
        ReferenceEquals(added[0], c).Should().BeTrue();
        ReferenceEquals(added[1], twin).Should().BeTrue();
        // The set knows a list by its object, so that many results with one list cost one loop over it.
        first.Add(new SimDataUnreadModuleTuning("d", "p", c.Key, "rd"));
        set.AddNew(first).Should().BeEmpty();
    }

    [Fact]
    public async Task Input_ManyModuleFilesThatCannotBeRead_GiveOneListObjectToEachResult()
    {
        // The results share one list, so the size of the results does not grow with the number of files times the
        // number of SimData, and a caller knows a list that it saw by its object (SimDataUnreadModuleTuningSet).
        var broken = "<M n=\"ui.ui_tuning\" s=\"1\">"u8.ToArray();
        var input = new SimDataCheckInput();
        for (ulong i = 0; i < 50; i++)
            input.Add(new ResourceKey(0x03B33DDF, 0, 1000 + i), $"module {i}", broken.Length, Bytes(broken));
        for (ulong i = 0; i < 40; i++)
        {
            input.Add(new ResourceKey(0x545AC67A, SimDataTuningCheck.ModuleGroup, 5 + i), $"sd {i}", -1,
                Bytes(SimData(Column("c", "Int32"), "<T name=\"c\">5</T>", name: $"ui.ui_tuning.Class{i}")));
        }

        var results = await RunAsync(input);

        results.Should().HaveCount(40);
        results[0].UnreadModuleTuning.Should().HaveCount(50);
        results.Should().OnlyContain(r => ReferenceEquals(r.UnreadModuleTuning, results[0].UnreadModuleTuning));
        var set = new SimDataUnreadModuleTuningSet();
        results.Sum(r => set.AddNew(r.UnreadModuleTuning).Count).Should().Be(50);
    }

    [Fact]
    public async Task Input_SimDataWithTwoInstances_PairsEachByName()
    {
        var module = "<M n=\"cas.cas_tuning\" s=\"1\"><C n=\"A\"><T n=\"c\">1</T></C><C n=\"B\"><T n=\"c\">2</T></C></M>"u8.ToArray();
        var simData = SimDataXml.FromXml(Encoding.UTF8.GetBytes("""
            <SimData version="0x00000101" u="0x00000000">
              <Instances>
                <I name="cas.cas_tuning.A" schema="A" type="Object"><T name="c">1</T></I>
                <I name="cas.cas_tuning.B" schema="B" type="Object"><T name="c">3</T></I>
              </Instances>
              <Schemas>
                <Schema name="A" schema_hash="0x00000001"><Columns><Column name="c" type="Int32" flags="0x00000000"/></Columns></Schema>
                <Schema name="B" schema_hash="0x00000002"><Columns><Column name="c" type="Int32" flags="0x00000000"/></Columns></Schema>
              </Schemas>
            </SimData>
            """));
        var input = new SimDataCheckInput();
        input.Add(new ResourceKey(0x03B33DDF, 0, 1), "module", module.Length, Bytes(module));
        input.Add(new ResourceKey(0x545AC67A, SimDataTuningCheck.ModuleGroup, 1), "sd", -1, Bytes(simData));

        var results = await RunAsync(input);

        var differ = results.Single().Findings.Single(f => f.Status == SimDataCellStatus.Differ);
        differ.InstanceName.Should().Be("cas.cas_tuning.B");
        differ.TuningName.Should().Be("cas.cas_tuning.B");
        results.Single().Counts.Agree.Should().Be(1);
    }
}
