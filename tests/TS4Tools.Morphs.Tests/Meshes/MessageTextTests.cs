// Source: legacy has no counterpart (see src/TS4Tools.Morphs/Meshes/MessageText.cs): TS4 MorphMaker puts a text into a
// WinForms dialog with no bound.

using AwesomeAssertions;
using TS4Tools.Morphs.Meshes;
using Xunit;

namespace TS4Tools.Morphs.Tests.Meshes;

public class MessageTextTests
{
    [Fact]
    public void Quote_NullAndEmpty_GiveAnEmptyString()
    {
        MessageText.Quote(null).Should().BeEmpty();
        MessageText.Quote(string.Empty).Should().BeEmpty();
    }

    [Fact]
    public void Quote_TextOfTheLimit_IsKeptWhole()
    {
        MessageText.MaxQuotedLength.Should().Be(40);
        string text = string.Concat(Enumerable.Range(0, 40).Select(i => (char)('a' + (i % 26))));

        MessageText.Quote(text).Should().Be(text);
    }

    [Fact]
    public void Quote_TextOfOneOverTheLimit_KeepsTheHeadAndTheTail()
    {
        string text = "0123456789abcdefghij" + "X" + "ABCDEFGHIJKLMNOPQRST";

        MessageText.Quote(text).Should().Be("0123456789abcdefghij...DEFGHIJKLMNOPQRST");
        MessageText.Quote(text).Length.Should().Be(40);
    }

    [Fact]
    public void Quote_SurrogatePairAtTheHeadCut_IsNotSplit()
    {
        // The pair is at index 19 and 20: a head of 20 would keep only its high half.
        string text = new string('a', 19) + "\U0001F600" + new string('b', 30);

        string quote = MessageText.Quote(text);

        quote.Should().Be(new string('a', 19) + "..." + new string('b', 17));
        quote.Any(char.IsSurrogate).Should().BeFalse();
    }

    [Fact]
    public void Quote_SurrogatePairAtTheTailCut_IsNotSplit()
    {
        // The pair is at index length-18 and length-17: a tail of 17 would start with its low half.
        string text = new string('a', 30) + "\U0001F600" + new string('b', 16);

        string quote = MessageText.Quote(text);

        quote.Should().Be(new string('a', 20) + "..." + new string('b', 16));
        quote.Any(char.IsSurrogate).Should().BeFalse();
    }

    [Fact]
    public void Quote_SurrogatePairsInsideTheKeptParts_AreKept()
    {
        string text = "\U0001F600" + new string('a', 40) + "\U0001F601";

        MessageText.Quote(text).Should().Be("\U0001F600" + new string('a', 18) + "..." + new string('a', 15) + "\U0001F601");
    }

    [Fact]
    public void Group_GivesTheNumberAndTheQuotedName()
    {
        MessageText.Group(2, "TS4Head_lod1").Should().Be("group 2 ('TS4Head_lod1')");
    }

    [Fact]
    public async Task Quote_WithAFilter_FiltersTheWholeTextBeforeTheCut_UntilTheScopeEnds()
    {
        string folder = "/home/a-long-account-name";
        string text = folder + "/Mods/" + new string('a', 60);
        string cut = MessageText.Quote(text);
        cut.Should().StartWith("/home/a-long-account");

        using (MessageText.UseQuoteFilter(t => t.Replace(folder, "~", StringComparison.Ordinal)))
        {
            // The filter sees the folder as a whole. A filter after the cut does not find it in the 20 chars above.
            MessageText.Quote(text).Should().StartWith("~/Mods/aaaaaaaaaaaaa").And.HaveLength(MessageText.MaxQuotedLength);
            // The filter follows the run across an await, and a short text goes through it too.
            await Task.Yield();
            MessageText.Quote(folder).Should().Be("~");
            MessageText.Group(1, text).Should().StartWith("group 1 ('~/Mods/");
        }

        MessageText.Quote(text).Should().Be(cut);
    }

    [Fact]
    public async Task Quote_AFilterOfOneRun_IsNotSeenByAnotherRun()
    {
        using var ready = new SemaphoreSlim(0);
        using var done = new SemaphoreSlim(0);
        var first = Task.Run(async () =>
        {
            using var scope = MessageText.UseQuoteFilter(_ => "filtered");
            ready.Release();
            await done.WaitAsync(TestContext.Current.CancellationToken);
            return MessageText.Quote("name");
        }, TestContext.Current.CancellationToken);

        await ready.WaitAsync(TestContext.Current.CancellationToken);
        string other = await Task.Run(() => MessageText.Quote("name"), TestContext.Current.CancellationToken);
        done.Release();

        other.Should().Be("name");
        (await first).Should().Be("filtered");
    }
}
