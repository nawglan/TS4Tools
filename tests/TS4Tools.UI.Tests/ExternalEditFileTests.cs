using AwesomeAssertions;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// The names of the files of external edits (<see cref="ExternalEditFile"/>, issue #179).
/// </summary>
public class ExternalEditFileTests
{
    private static readonly ResourceKey Key = new(0x220557DA, 0x80000000, 0x1122334455667788);

    private const string Stem = "S4_220557DA_80000000_1122334455667788";

    private static ManualClock ClockAt(DateTimeOffset now) => new() { UtcNow = now };

    private static readonly DateTimeOffset Moment = new(2026, 12, 19, 23, 10, 11, 45, TimeSpan.FromHours(-5));

    [Theory]
    [InlineData("th-TH")]
    [InlineData("ar-SA")]
    [InlineData("fa-IR")]
    public void NewRunSuffix_UnderACultureWithAnotherCalendar_HasTheGregorianUtcTime(string cultureName)
    {
        // The Thai calendar has the year 2569 for 2026, and the Arabic and Persian ones differ too. A name with
        // such a year does not sort with the names of another run of the application.
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(cultureName);

            var suffix = ExternalEditFile.NewRunSuffix(ClockAt(Moment));

            suffix.Should().MatchRegex("^20261220-041011-045Z_[0-9a-f]{8}$", "the moment is 04:10:11.045 UTC on the next day");
            suffix.Should().MatchRegex($"^{ExternalEditFile.RunSuffixPattern}$");
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void NewRunSuffix_TwoCallsAtOneMoment_Differ()
    {
        var clock = ClockAt(Moment);

        ExternalEditFile.NewRunSuffix(clock).Should().NotBe(ExternalEditFile.NewRunSuffix(clock));
    }

    [Fact]
    public void NewName_HasTheKeyThenTheTimeThenTheNameThenTheExtension()
    {
        var clock = ClockAt(Moment);

        ExternalEditFile.NewName(Key, ".txt", clock: clock)
            .Should().MatchRegex($"^{Stem}_20261220-041011-045Z_[0-9a-f]{{8}}\\.txt$");
        ExternalEditFile.NewName(Key, ".stbl", "My Strings", clock)
            .Should().MatchRegex($"^{Stem}_20261220-041011-045Z_[0-9a-f]{{8}}_My Strings\\.stbl$");
        ExternalEditFile.NewName(Key, "", "", clock)
            .Should().MatchRegex($"^{Stem}_20261220-041011-045Z_[0-9a-f]{{8}}$");
    }

    [Fact]
    public void NewName_FilesOfOneResource_SortByNameInTimeOrder_WithAndWithoutAResourceName()
    {
        // Before the fix a helper file had the resource name before the time and an editor file had none, so the
        // two kinds did not come in time order.
        var clock = ClockAt(Moment);
        var names = new List<string>();
        (string Extension, string? Name)[] runs =
            [(".bin", null), (".stbl", "zz"), (".txt", null), (".stbl", "aa"), (".bin", "mm")];
        foreach (var (extension, name) in runs)
        {
            names.Add(ExternalEditFile.NewName(Key, extension, name, clock));
            clock.UtcNow += TimeSpan.FromMilliseconds(1);
        }

        names.Order(StringComparer.Ordinal).Should().Equal(names);
    }

    [Theory]
    [InlineData(".stbl", "My Strings")]
    [InlineData(".bin", "name_with_under_scores-and-hyphens")]
    [InlineData(".txt", null)]
    [InlineData(".xml", "20261220-041011-045Z_0123abcd")]
    [InlineData(".stbl", "Pack%41 50%AB")]
    [InlineData(".stbl", "a%%+b")]
    [InlineData(".stbl", "creator:tuning_name")]
    public void NewName_ReadAsAnImportFileName_GivesTheKeyAndNoResourceName(string extension, string? resourceName)
    {
        // A kept edit is a file that the user imports. The import takes the key from the file name (Tgin.Parse).
        // It takes no name: the time and the random part are no part of it, and the name in the file name can be
        // cut or have "_" for a character (":" on Windows), so it would put a wrong name into the name map.
        var name = ExternalEditFile.NewName(Key, extension, resourceName, ClockAt(Moment));

        var parsed = Tgin.Parse(Path.Combine(Path.GetTempPath(), name));

        parsed.Key.Should().Be(Key);
        parsed.ResourceName.Should().BeNull();
    }

    [Fact]
    public void Parse_AFileOf061WithNoResourceName_GivesTheKeyAndNoResourceName()
    {
        // 0.6.1 named an editor file, and a helper file for a resource with no name, with the local time, no
        // milliseconds and no "Z". Such a file can still be in the temporary folder of a user.
        var parsed = Tgin.Parse("S4_220557DA_80000000_1122334455667788_20261219-231011_0123abcd.txt");

        parsed.Key.Should().Be(Key);
        parsed.ResourceName.Should().BeNull();
    }

    [Fact]
    public void Parse_AHelperFileOf061ForAResourceWithAName_StillGivesTheNameWithTheTime()
    {
        // 0.6.1 put the time after the resource name and gave the file no extension. Such a name part can be the
        // name of an export, so it is read as one (CHANGELOG.md says so).
        var parsed = Tgin.Parse("S4_220557DA_80000000_1122334455667788_My Strings_20261219-231011_0123abcd");

        parsed.Key.Should().Be(Key);
        parsed.ResourceName.Should().Be("My Strings_20261219-231011_0123abcd");
    }

    [Fact]
    public void Parse_AnExportNameWhoseResourceNameOnlyLooksLikeATime_KeepsTheName()
    {
        // The run part is left out only in its exact form at the start of the name part.
        Tgin.Parse("S4_220557DA_80000000_1122334455667788_20261220 notes%%+STBL.stbl").ResourceName
            .Should().Be("20261220 notes");
        Tgin.Parse("S4_220557DA_80000000_1122334455667788_x_20261220-041011-045Z_0123abcd%%+STBL.stbl").ResourceName
            .Should().Be("x_20261220-041011-045Z_0123abcd");
    }

    [Fact]
    public void NewName_LongResourceName_IsCut_AndTheFileNameFitsAFileSystem()
    {
        // Issue #179: a name of about 190 bytes made the file name longer than 255 bytes, and the write failed.
        var name = ExternalEditFile.NewName(Key, ".stbl", new string('a', 300));

        Encoding.UTF8.GetByteCount(name).Should().BeLessThanOrEqualTo(255);
        name.Should().EndWith("_" + new string('a', ExternalEditFile.MaxNameBytes) + ".stbl");
    }

    [Fact]
    public void NewName_LongResourceNameOfWideCharacters_IsCutBetweenCharacters()
    {
        // Each of these characters has four UTF-8 bytes and two UTF-16 units. A cut inside one gives a name that
        // is not valid text.
        var wide = string.Concat(Enumerable.Repeat("\U0001F600", 80));

        var name = ExternalEditFile.NewName(Key, ".bin", wide);

        Encoding.UTF8.GetByteCount(name).Should().BeLessThanOrEqualTo(255);
        var part = name[(name.LastIndexOf('_') + 1)..^".bin".Length];
        part.Should().Be(string.Concat(Enumerable.Repeat("\U0001F600", ExternalEditFile.MaxNameBytes / 4)));
        new UTF8Encoding(false, throwOnInvalidBytes: true).GetBytes(name).Should().NotBeEmpty();
    }

    [Fact]
    public void NewName_LongExtension_LeavesLessRoomForTheName_AndStillFits()
    {
        var name = ExternalEditFile.NewName(Key, "." + new string('e', 150), new string('a', 300));

        Encoding.UTF8.GetByteCount(name).Should().BeLessThanOrEqualTo(255);
    }

    [Fact]
    public void NewName_CharactersThatAFileNameCannotHold_BecomeUnderscores()
    {
        var name = ExternalEditFile.NewName(Key, ".bin", "a/b");

        name.Should().EndWith("_a_b.bin");
    }
}
