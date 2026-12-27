using AwesomeAssertions;
using TS4Tools.UI.ViewModels;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests for <see cref="BulkObservableCollection{T}"/>: each change of many items is one reset, and the hook
/// <c>OnResetting</c> runs before each reset, with the items that the collection will hold.
/// </summary>
/// <remarks>
/// No legacy counterpart (see the class). <see cref="BrowserRowCollection"/> raises its <c>Resetting</c> event from
/// the hook, and the browser grid needs that event before each reset (issue #173): a reset that comes without it
/// makes the grid select each row again, one at a time.
/// </remarks>
public sealed class BulkObservableCollectionTests
{
    /// <summary>Records the hook and the reset in the order in which they come.</summary>
    private sealed class Recording : BulkObservableCollection<string>
    {
        public List<string> Log { get; } = [];

        public Recording()
        {
            CollectionChanged += (_, e) => Log.Add($"{e.Action}:{string.Join(",", this)}");
        }

        protected override void OnResetting(IReadOnlyList<string> items) =>
            Log.Add($"Resetting:{string.Join(",", items)} (holds {string.Join(",", this)})");
    }

    [Fact]
    public void AddRange_AnnouncesAllItemsBeforeTheChange_ThenOneReset()
    {
        var rows = new Recording();
        rows.ReplaceAll(["a"]);
        rows.Log.Clear();

        rows.AddRange(["b", "c"]);

        rows.Should().Equal("a", "b", "c");
        rows.Log.Should().Equal("Resetting:a,b,c (holds a)", "Reset:a,b,c");
    }

    [Fact]
    public void AddRange_OfNoItem_ChangesNothing_AndAnnouncesNothing()
    {
        var rows = new Recording();
        rows.ReplaceAll(["a"]);
        rows.Log.Clear();

        rows.AddRange([]);

        rows.Should().Equal("a");
        rows.Log.Should().BeEmpty();
    }

    [Fact]
    public void ReplaceAll_AnnouncesTheNewItemsBeforeTheChange_ThenOneReset()
    {
        var rows = new Recording();
        rows.ReplaceAll(["a"]);
        rows.Log.Clear();

        rows.ReplaceAll(["x", "y"]);

        rows.Log.Should().Equal("Resetting:x,y (holds a)", "Reset:x,y");
    }

    [Fact]
    public void TheBrowserRows_RaiseResettingFromTheHook_BeforeTheReset()
    {
        // The browser rows take the hook as their Resetting event, so what the tests above show for the hook holds
        // for the event: it comes before each reset, also before the reset of AddRange.
        var rows = new BrowserRowCollection();
        var log = new List<string>();
        rows.Resetting += (_, items) => log.Add($"Resetting:{items.Count}");
        rows.CollectionChanged += (_, e) => log.Add(e.Action.ToString());

        rows.ReplaceAll([]);

        log.Should().Equal("Resetting:0", "Reset");

        // Clear is the reset of the base class: it comes without the event, as the doc of the event says.
        log.Clear();
        rows.Clear();
        log.Should().Equal("Reset");
    }
}
