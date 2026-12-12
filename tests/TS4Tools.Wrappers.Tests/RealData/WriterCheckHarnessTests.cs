// Source: no legacy counterpart: the writer step of the real-data harness (issue #264) checks a writer that legacy
// never ran on an unchanged resource.

using AwesomeAssertions;
using Xunit;

namespace TS4Tools.Wrappers.Tests.RealData;

public class WriterCheckHarnessTests
{
    private static readonly ResourceKey TextKey = new(0x03B33DDF, 0, 1);

    [Fact]
    public void Check_Utf8Text_IsIdentical()
    {
        var (outcome, failure) = RealDataHarness.Check(TextKey, "<I n=\"a\"/>"u8.ToArray(), new TextResourceFactory(), "t");
        outcome.Should().Be(Outcome.Identical, failure);
    }

    [Fact]
    public void Check_Utf16Text_IsAMismatchOfTheWriter()
    {
        var (outcome, failure) = RealDataHarness.Check(TextKey, [0xFF, 0xFE, 0x61, 0x00, 0x62, 0x00], new TextResourceFactory(), "t");
        outcome.Should().Be(Outcome.Mismatch);
        failure.Should().Contain("TryWriteFromState");
    }
}
