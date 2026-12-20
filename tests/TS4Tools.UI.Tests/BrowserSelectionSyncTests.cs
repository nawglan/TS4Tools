using Avalonia.Controls;
using AwesomeAssertions;
using TS4Tools.UI.Views.Controls;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// The lookup of the internal DataGrid members that <see cref="BrowserSelectionSync"/> uses to keep the selection at a
/// reset of the list (issue #173).
/// </summary>
public sealed class BrowserSelectionSyncTests
{
    [Fact]
    public void InternalMembers_AreFoundOnThePinnedDataGrid()
    {
        BrowserSelectionSync.FindInternalMembers(typeof(DataGrid)).Should().NotBeNull(
            "Avalonia DataGrid internal member UpdateSelectionAndCurrency(int, int, DataGridSelectionAction, bool) / " +
            "CurrentSlot not found: BrowserSelectionSync falls back to the slow path; see the comment there");
    }

    [Fact]
    public void FindInternalMembers_OfAGridWithTheSameShape_FindsThem()
    {
        var members = BrowserSelectionSync.FindInternalMembers(typeof(SameShape));

        members.Should().NotBeNull();
        members!.NoSelectionAction.Should().Be(SameShape.DataGridSelectionAction.None);
    }

    [Fact]
    public void FindInternalMembers_OfAGridWithAnOverload_GivesNullAndDoesNotThrow()
    {
        // GetMethod by name alone threw AmbiguousMatchException in a static initializer: the window did not open.
        BrowserSelectionSync.FindInternalMembers(typeof(WithAnOverload)).Should().BeNull();
    }

    [Fact]
    public void FindInternalMembers_OfAGridWithAnotherParameterList_GivesNull()
    {
        BrowserSelectionSync.FindInternalMembers(typeof(OtherParameters)).Should().BeNull();
    }

#pragma warning disable CA1822, IDE0051, IDE0060 // The members are found by reflection only.
    private sealed class SameShape
    {
        internal enum DataGridSelectionAction
        {
            None,
            SelectCurrent,
        }

        internal int CurrentSlot => 0;

        internal bool UpdateSelectionAndCurrency(int columnIndex, int slot, DataGridSelectionAction action, bool scrollIntoView) => true;
    }

    private sealed class WithAnOverload
    {
        internal int CurrentSlot => 0;

        internal bool UpdateSelectionAndCurrency(int columnIndex, int slot, SameShape.DataGridSelectionAction action, bool scrollIntoView) => true;

        internal bool UpdateSelectionAndCurrency(int columnIndex, int slot, SameShape.DataGridSelectionAction action) => true;
    }

    private sealed class OtherParameters
    {
        internal int CurrentSlot => 0;

        internal bool UpdateSelectionAndCurrency(int columnIndex, int slot, SameShape.DataGridSelectionAction action, bool scrollIntoView, bool commit) => true;
    }
#pragma warning restore CA1822, IDE0051, IDE0060
}
