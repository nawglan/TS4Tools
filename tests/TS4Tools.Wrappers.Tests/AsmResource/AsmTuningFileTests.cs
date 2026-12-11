using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.Privacy;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.Wrappers.Tests.AsmResource;

/// <summary>
/// Tests for AsmTuningFile. Legacy has no counterpart: it shows tuning and a state machine as text
/// (TextResources.txt line 4) and does not follow the references from one to the other. The tuning is the
/// hand-written fixture of the command line tests that rename with tuning (AsmCommandTests).
/// </summary>
public class AsmTuningFileTests
{
    private const ulong AsmInstance = 0x0123456789ABCDEF;

    private const string Tuning = """
        <?xml version="1.0" encoding="utf-8"?>
        <I c="AnimationElement" i="animation" m="animation.animation_element" n="Test:Wave" s="17">
          <T n="actor_name">x</T>
          <T n="asm_key">02D5DF13:00000000:0123456789ABCDEF</T>
          <L n="begin_states"><T>Wave<!--the only state--></T></L>
        </I>
        """;

    private static AsmTuningFile Read() => AsmTuningFile.TryRead("tuning.xml", null, Encoding.UTF8.GetBytes(Tuning))!;

    /// <summary>The tuning findings of one file for one state machine, as the list of a state machine shows them (with the source).</summary>
    private static List<AsmIssue> Check(AsmTuningFile file, AsmDocument document, ulong instance) =>
        [.. AsmValidator.TuningFindings(document, [file], instance).Select(f => f.WithSource())];

    [Fact]
    public void TryRead_FindsTheReferences_AndRefusesWhatIsNotTuning()
    {
        var file = Read();
        file.Source.Should().Be("tuning.xml");
        file.Key.Should().BeNull();
        file.IsModified.Should().BeFalse();
        file.References.Should().ContainSingle();
        file.ReferencesTo(AsmInstance).Should().ContainSingle();
        file.ReferencesTo(0x1).Should().BeEmpty();
        AsmTuningFile.TryRead("x", null, new byte[] { 1, 2, 3 }).Should().BeNull();
        AsmTuningFile.TryRead("big", null, new byte[AsmTuningFile.MaxSize + 1]).Should().BeNull();
    }

    [Fact]
    public void TryRead_RefusesTuningThatNamesNoStateMachine_AndDamagedXml()
    {
        AsmTuningFile.TryRead("none", null, Encoding.UTF8.GetBytes(Tuning.Replace("asm_key", "other_key", StringComparison.Ordinal)))
            .Should().BeNull();
        AsmTuningFile.TryRead("damaged", null, Encoding.UTF8.GetBytes(Tuning.Replace("</I>", "", StringComparison.Ordinal)))
            .Should().BeNull();
    }

    [Fact]
    public void ReferencesTo_SkipsAKeyOfAnotherResourceType()
    {
        var file = AsmTuningFile.TryRead("tuning.xml", null,
            Encoding.UTF8.GetBytes(Tuning.Replace("02D5DF13:", "EE17C6AD:", StringComparison.Ordinal)))!;
        file.References.Should().ContainSingle();
        file.ReferencesTo(AsmInstance).Should().BeEmpty();
    }

    [Fact]
    public void RenameState_ChangesTheValues_AndKeepsTheRestOfTheBytes()
    {
        var file = Read();
        file.RenameState(AsmInstance, "Wave", "Greet").Should().Be(1);
        file.IsModified.Should().BeTrue();
        Encoding.UTF8.GetString(file.ToBytes()).Should().Be(Tuning.Replace(">Wave<", ">Greet<", StringComparison.Ordinal));
        file.RenameState(AsmInstance, "Nope", "X").Should().Be(0);
    }

    [Fact]
    public void RenameState_OfAnotherStateMachine_ChangesNothing()
    {
        var file = Read();
        file.RenameState(0x1, "Wave", "Greet").Should().Be(0);
        file.IsModified.Should().BeFalse();
        file.ToBytes().Should().Equal(Encoding.UTF8.GetBytes(Tuning));
    }

    [Fact]
    public void RenameActor_ChangesTheValues_AndKeepsTheRestOfTheBytes()
    {
        var file = Read();
        file.RenameActor(AsmInstance, "x", "y").Should().Be(1);
        file.IsModified.Should().BeTrue();
        Encoding.UTF8.GetString(file.ToBytes()).Should().Be(Tuning.Replace(">x<", ">y<", StringComparison.Ordinal));
        file.RenameActor(AsmInstance, "nope", "z").Should().Be(0);
    }

    [Fact]
    public void Validate_ReportsAStateOrAnActorThatTheStateMachineDoesNotHave()
    {
        var file = Read();
        var document = AsmTestData.Parse(AsmTestData.Valid);
        Check(file, document, AsmInstance).Should().BeEmpty();
        document.RenameState("Wave", "Greet");
        Check(file, document, AsmInstance).Should().ContainSingle().Which.Should().BeEquivalentTo(new { Rule = "ASM071", Severity = AsmSeverity.Error });
        Check(file, document, AsmInstance).Single().Message.Should().StartWith("tuning.xml: ");
    }

    [Fact]
    public void Errors_OfTheValidator_HoldTheErrorsOfTheDocumentAndOfTheTuning_AsRuleAndMessage()
    {
        var file = Read();
        var document = AsmTestData.Parse(AsmTestData.Valid);
        AsmValidator.Errors(document, [file], AsmInstance).Should().BeEmpty();

        document.RenameState("Wave", "Greet");

        // The one rule of "an edit adds an error", for the command line and the editor: rule and message, no line.
        var errors = AsmValidator.Errors(document, [file], AsmInstance);
        errors.Should().ContainSingle().Which.Should().StartWith("ASM071: tuning.xml: ");
        AsmValidator.Validate(document, [file], AsmInstance).Should().Contain(i => i.Rule == "ASM071");
        // Tuning names a state machine by its instance. The instance is a parameter of its own, so a caller cannot
        // leave it out by accident: null (a state machine with no key) says that no tuning is checked.
        AsmValidator.Errors(document, [file], instance: null).Should().BeEmpty();
        AsmValidator.Errors(document, [], AsmInstance).Should().BeEmpty();
    }

    [Fact]
    public void Validate_ReportsAnActorThatTheStateMachineDoesNotHave()
    {
        var file = Read();
        var document = AsmTestData.Parse(AsmTestData.Valid);
        document.RenameActor("x", "sim");
        var issue = Check(file, document, AsmInstance).Should().ContainSingle().Which;
        issue.Should().BeEquivalentTo(new { Rule = "ASM072", Severity = AsmSeverity.Error });
        issue.Message.Should().StartWith("tuning.xml: ");
        Check(file, document, 0x1).Should().BeEmpty();
    }

    [Fact]
    public void Names_ShowTheNewNameAfterARename()
    {
        var file = Read();
        file.Names.Should().ContainSingle().Which.States.Single().Name.Should().Be("Wave");
        file.RenameState(AsmInstance, "Wave", "Greet").Should().Be(1);
        file.Names.Single().States.Single().Name.Should().Be("Greet");
        file.Names.Single().Actors.Single().Name.Should().Be("x");
        file.RenameActor(AsmInstance, "x", "y").Should().Be(1);
        file.Names.Single().Actors.Single().Should().BeEquivalentTo(new { Field = "actor_name", Name = "y" });
    }

    [Fact]
    public void CanBeTuning_IsFalseForAStateMachineAndAClip_AndForTooLargeData()
    {
        var other = new ResourceKey(0x03B33DDF, 0, 1);
        AsmTuningFile.CanBeTuning(other, 10).Should().BeTrue();
        AsmTuningFile.CanBeTuning(new ResourceKey(AsmDocument.TypeId, 0, 1), 10).Should().BeFalse();
        AsmTuningFile.CanBeTuning(new ResourceKey(AsmDocument.ClipTypeId, 0, 1), 10).Should().BeFalse();
        AsmTuningFile.CanBeTuning(other, AsmTuningFile.MaxSize).Should().BeTrue();
        AsmTuningFile.CanBeTuning(other, AsmTuningFile.MaxSize + 1L).Should().BeFalse();
    }

    private static IReadOnlyList<AsmTuningNames> NamesOf(ReadOnlyMemory<byte> data) =>
        AsmTuningFile.TryRead("x", null, data)?.Names ?? [];

    [Fact]
    public void Names_GiveTheNamesOfTuning_AndNothingForOtherData()
    {
        var names = NamesOf(Encoding.UTF8.GetBytes(Tuning));
        names.Should().ContainSingle().Which.States.Single().Name.Should().Be("Wave");
        NamesOf(new byte[] { 1, 2, 3 }).Should().BeEmpty();
        NamesOf(Encoding.UTF8.GetBytes(Tuning.Replace("asm_key", "other_key", StringComparison.Ordinal))).Should().BeEmpty();
        NamesOf(Encoding.UTF8.GetBytes(Tuning.Replace("</I>", "", StringComparison.Ordinal))).Should().BeEmpty();
        NamesOf(ReadOnlyMemory<byte>.Empty).Should().BeEmpty();
    }

    [Fact]
    public void Names_TwoReads_GiveTheSameListObject()
    {
        var file = Read();

        file.Names.Should().BeSameAs(file.Names);
    }

    [Fact]
    public void Names_AfterARenameThatChangesAValue_AreANewListWithTheNewName()
    {
        var file = Read();
        var before = file.Names;
        before.Single().States.Single().Name.Should().Be("Wave");

        file.RenameState(AsmInstance, "Wave", "Greet").Should().Be(1);

        var after = file.Names;
        after.Should().NotBeSameAs(before);
        after.Single().States.Single().Name.Should().Be("Greet");
        after.Should().BeSameAs(file.Names);

        file.RenameActor(AsmInstance, "x", "y").Should().Be(1);
        file.Names.Should().NotBeSameAs(after);
        file.Names.Single().Actors.Single().Name.Should().Be("y");
    }

    [Fact]
    public void Names_AfterARenameThatChangesNothing_AreTheSameList()
    {
        var file = Read();
        var before = file.Names;

        file.RenameState(AsmInstance, "Nope", "X").Should().Be(0);
        file.RenameState(0x1, "Wave", "Greet").Should().Be(0);
        file.RenameActor(AsmInstance, "Nope", "X").Should().Be(0);

        file.Names.Should().BeSameAs(before);
    }

    // ---- CanHoldTuning ----

    [Fact]
    public void CanHoldTuning_IsTrueForTuningXml()
    {
        AsmTuningFile.CanHoldTuning(Encoding.UTF8.GetBytes(Tuning)).Should().BeTrue();
        AsmTuningFile.TryRead("x", null, Encoding.UTF8.GetBytes(Tuning)).Should().NotBeNull();
    }

    [Fact]
    public void CanHoldTuning_IsFalseWhereTryReadGivesNull_ForTheCheapTests()
    {
        // XML with asm_key that is one byte over MaxSize (the padding is an XML comment inside the root).
        byte[] oneOver = Encoding.UTF8.GetBytes(Tuning.Replace("</I>",
            "<!--" + new string('a', AsmTuningFile.MaxSize - Tuning.Length - 7 + 1) + "--></I>", StringComparison.Ordinal));
        oneOver.Length.Should().Be(AsmTuningFile.MaxSize + 1);
        byte[] atLimit = Encoding.UTF8.GetBytes(Tuning.Replace("</I>",
            "<!--" + new string('a', AsmTuningFile.MaxSize - Tuning.Length - 7) + "--></I>", StringComparison.Ordinal));
        atLimit.Length.Should().Be(AsmTuningFile.MaxSize);

        var cases = new (string Name, byte[] Data)[]
        {
            ("no asm_key", Encoding.UTF8.GetBytes(Tuning.Replace("asm_key", "other_key", StringComparison.Ordinal))),
            ("not XML", [1, 2, 3, 4]),
            ("not XML but holds asm_key", Encoding.UTF8.GetBytes("plain text with asm_key in it")),
            ("empty", []),
            ("one byte over the limit", oneOver),
        };
        foreach (var (name, data) in cases)
        {
            AsmTuningFile.CanHoldTuning(data).Should().BeFalse(name);
            AsmTuningFile.TryRead("x", null, data).Should().BeNull(name);
        }

        // At the limit, the cheap tests pass.
        AsmTuningFile.CanHoldTuning(atLimit).Should().BeTrue("exactly MaxSize bytes is allowed");
        AsmTuningFile.TryRead("x", null, atLimit).Should().NotBeNull();
    }

    // ---- ReadDataAsync ----

    private static readonly ResourceKey TuningKey = new(0x03B33DDF, 0, 1);
    private static readonly ResourceKey DamagedKey = new(0x03B33DDF, 0, 2);

    private static async Task<T> WithFolderAsync<T>(Func<string, Task<T>> body)
    {
        string folder = Path.Combine(Path.GetTempPath(), "ts4tools-readdata-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            return await body(folder);
        }
        finally
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A temp folder that stays is not a failure of the test.
            }
        }
    }

    /// <summary>A package file with a tuning resource and a compressed resource whose stored zlib header is overwritten.</summary>
    private static async Task<string> WriteDamagedPackageAsync(string folder)
    {
        string path = Path.Combine(folder, "damaged.package");
        await using (var package = DbpfPackage.CreateNew())
        {
            package.AddResource(TuningKey, Encoding.UTF8.GetBytes(Tuning));
            package.SetCompression(package.AddResource(DamagedKey, Encoding.UTF8.GetBytes(new string('A', 4000)))!, 0x5A42);
            await package.SaveAsAsync(path);
        }
        uint offset;
        await using (var package = await DbpfPackage.OpenAsync(path))
        {
            var entry = package.Find(DamagedKey)!;
            entry.FileSize.Should().BeLessThan(entry.MemorySize, "the fixture must be stored compressed");
            offset = entry.ChunkOffset;
        }
        byte[] bytes = await File.ReadAllBytesAsync(path);
        bytes[offset] = 0x00;
        bytes[offset + 1] = 0x00;
        await File.WriteAllBytesAsync(path, bytes);
        return path;
    }

    [Fact]
    public async Task ReadDataAsync_GivesTheDataAndNoMessage_ForAReadableResource()
    {
        await WithFolderAsync(async folder =>
        {
            string path = await WriteDamagedPackageAsync(folder);
            await using var package = await DbpfPackage.OpenAsync(path);

            var read = await AsmTuningFile.ReadDataAsync(package, package.Find(TuningKey)!, PathRedactor.None,
                TestContext.Current.CancellationToken);

            read.IsUnreadable.Should().BeFalse();
            read.UnreadableMessage.Should().BeNull();
            read.Data.ToArray().Should().Equal(Encoding.UTF8.GetBytes(Tuning));
            return 0;
        });
    }

    [Fact]
    public async Task ReadDataAsync_GivesNoDataAndTheMessage_ForAResourceThatCannotBeDecompressed()
    {
        await WithFolderAsync(async folder =>
        {
            string path = await WriteDamagedPackageAsync(folder);
            await using var package = await DbpfPackage.OpenAsync(path);

            var read = await AsmTuningFile.ReadDataAsync(package, package.Find(DamagedKey)!, PathRedactor.None,
                TestContext.Current.CancellationToken);

            read.IsUnreadable.Should().BeTrue();
            read.Data.IsEmpty.Should().BeTrue();
            read.UnreadableMessage.Should().Contain("Unknown compression format");
            return 0;
        });
    }

    [Fact]
    public void AsmTuningData_Read_HoldsTheBytes_AndUnreadable_HoldsTheMessage()
    {
        var readable = AsmTuningData.Read(new byte[] { 1, 2, 3 });
        readable.IsUnreadable.Should().BeFalse();
        readable.UnreadableMessage.Should().BeNull();
        readable.Data.ToArray().Should().Equal(1, 2, 3);

        var unreadable = AsmTuningData.Unreadable("bad data");
        unreadable.IsUnreadable.Should().BeTrue();
        unreadable.UnreadableMessage.Should().Be("bad data");
        unreadable.Data.IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void AsmTuningData_Unreadable_ThrowsForANullMessage()
    {
        Action act = () => AsmTuningData.Unreadable(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void AsmTuningData_Default_IsAReadableEmptyResult()
    {
        var value = default(AsmTuningData);

        value.IsUnreadable.Should().BeFalse();
        value.UnreadableMessage.Should().BeNull();
        value.Data.IsEmpty.Should().BeTrue();
    }

    [Fact]
    public async Task ReadDataAsync_GivesTheMessageThroughTheRedactor()
    {
        await WithFolderAsync(async folder =>
        {
            string path = await WriteDamagedPackageAsync(folder);
            await using var package = await DbpfPackage.OpenAsync(path);
            var entry = package.Find(DamagedKey)!;

            // The message of this failure holds no path (the decompressor names the header bytes only), so a
            // redactor cannot change it here. The test shows that the text is the one that the redactor gives for
            // the exception of the read: the redactor is the only way to the message.
            var thrown = await Assert.ThrowsAnyAsync<Exception>(async () =>
                await package.GetResourceDataAsync(entry, TestContext.Current.CancellationToken));
            var redactor = new PathRedactor(folder, null, PathRules.Current);

            var read = await AsmTuningFile.ReadDataAsync(package, entry, redactor, TestContext.Current.CancellationToken);

            read.UnreadableMessage.Should().Be(redactor.RedactMessage(thrown));
            read.UnreadableMessage.Should().Contain("Unknown compression format");
            return 0;
        });
    }
}
