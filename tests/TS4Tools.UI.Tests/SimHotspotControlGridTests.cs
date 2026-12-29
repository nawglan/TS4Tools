using AwesomeAssertions;
using TS4Tools.UI.ViewModels.Editors;
using TS4Tools.UI.Views.Controls;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// The property grid of a sim hotspot control, which became writable when the wrapper got a writer that builds the
/// bytes from its properties. An edit reaches the written data, and a value that the version cannot hold is refused
/// with the text of the wrapper.
/// </summary>
/// <remarks>
/// The fixture follows the layout of the wrapper (see <see cref="SimHotspotControlResource"/>). Its values are those of
/// the game resource 8B18FF6E:00000000:0000000000001FFB, version 15, with a second item of the same form.
/// </remarks>
public sealed class SimHotspotControlGridTests
{
    private static readonly ResourceKey Key = new(SimHotspotControlResource.TypeId, 0, 0x1FFB);

    private static readonly SimHotspotControlItem Item = new(
        (HotspotViewAngles)7, 0, 0.8f, 1.2f, 0xB0B635672CC1D594, 0x814F11012B65B21C, 0xF66102D69C1B17AA, 0x11490900EC1C455D);

    private static SimHotspotControlResource Hotspot(uint version)
    {
        var hotspot = (SimHotspotControlResource)new SimHotspotControlResourceFactory().CreateEmpty(Key);
        hotspot.Version = version;
        hotspot.AgeGenderFlags = (AgeGenderFlags)0x2078;
        if (version >= 14)
            hotspot.Species = Species.Human;
        hotspot.ColorId = 100;
        hotspot.Cursor = HotspotCursor.HorizontalAndVerticalArrows;
        hotspot.Region = SimRegion.Chin;
        hotspot.CasHotSpotAtlasKey = 0xCA5002EA7F070803;
        hotspot.Unknown6 = 1;
        hotspot.AddItem(Item);
        hotspot.AddItem(Item with { ViewAngles = (HotspotViewAngles)24, Flip = 1 });
        return new SimHotspotControlResource(Key, hotspot.Data);
    }

    private static PropertyItem Row(PropertyGridViewModel grid, string name) => grid.Properties.Single(p => p.Name == name);

    [Fact]
    public void Grid_IsWritable_AndAnEditReachesTheData()
    {
        var hotspot = Hotspot(15);
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(hotspot);

        grid.IsReadOnly.Should().BeFalse();
        Row(grid, nameof(SimHotspotControlResource.Level)).Value = "TopLevel";
        Row(grid, nameof(SimHotspotControlResource.ColorId)).Value = "0x32";
        Row(grid, nameof(SimHotspotControlResource.OccultTypes)).Value = "Fairy";

        var reloaded = new SimHotspotControlResource(Key, hotspot.Data);
        reloaded.Level.Should().Be(HotspotLevel.TopLevel);
        reloaded.ColorId.Should().Be(0x32);
        reloaded.OccultTypes.Should().Be(OccultType.Fairy);
    }

    [Fact]
    public void Grid_AnEditOfAFieldOfAnItem_ReachesTheData()
    {
        var hotspot = Hotspot(14);
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(hotspot);
        var items = Row(grid, nameof(SimHotspotControlResource.Items));

        items.CanAddItem.Should().BeFalse("the list is resized through the methods of the wrapper only");
        var second = items.Children[1];
        second.Children.Single(c => c.Name == nameof(SimHotspotControlItem.Flip)).Value = "0x00";
        second.Children.Single(c => c.Name == nameof(SimHotspotControlItem.ModifierInstanceId2)).Value = "0x1234";

        hotspot.IsDirty.Should().BeFalse("the grid writes the list element in place, and the main window marks the edit");
        var reloaded = new SimHotspotControlResource(Key, hotspot.Data);
        reloaded.Items[1].Flip.Should().Be(0);
        reloaded.Items[1].ModifierInstanceId2.Should().Be(0x1234);
        reloaded.Items[0].Should().Be(Item);
    }

    [Fact]
    public void Grid_AnUnsupportedVersion_IsRefusedWithTheReason()
    {
        var hotspot = Hotspot(15);
        var stored = hotspot.Data.ToArray();
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(hotspot);

        Row(grid, nameof(SimHotspotControlResource.Version)).Value = "12";

        grid.StatusMessage.Should().StartWith("Not changed: Version:").And.Contain("only 11, 14 and 15");
        hotspot.Data.ToArray().Should().Equal(stored);
    }

    [Fact]
    public void Grid_AVersionChangeThatDropsAValue_IsRefusedWithTheReason()
    {
        var hotspot = Hotspot(15);
        hotspot.OccultTypes = OccultType.Werewolf;
        var stored = hotspot.Data.ToArray();
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(hotspot);

        Row(grid, nameof(SimHotspotControlResource.Version)).Value = "14";

        grid.StatusMessage.Should().StartWith("Not changed: Version:").And.Contain("OccultTypes");
        hotspot.Data.ToArray().Should().Equal(stored);
    }

    [Fact]
    public void Grid_AFieldThatTheVersionDoesNotHave_IsRefusedWithTheReason()
    {
        var hotspot = Hotspot(11);
        var stored = hotspot.Data.ToArray();
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(hotspot);

        Row(grid, nameof(SimHotspotControlResource.Species)).Value = "Human";

        grid.StatusMessage.Should().StartWith("Not changed: Species:").And.Contain("set Version to 14 or later first");
        hotspot.Species.Should().BeNull();
        hotspot.Data.ToArray().Should().Equal(stored);
    }

    [Fact]
    public void Grid_OfAnEmptyResource_RefusesAnEditUntilVersionIsSet()
    {
        var hotspot = (SimHotspotControlResource)new SimHotspotControlResourceFactory().CreateEmpty(Key);
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(hotspot);

        Row(grid, nameof(SimHotspotControlResource.Region)).Value = "Chin";
        grid.StatusMessage.Should().StartWith("Not changed: Region:").And.Contain("set Version first");
        hotspot.Data.Length.Should().Be(0);

        Row(grid, nameof(SimHotspotControlResource.Version)).Value = "15";
        Row(grid, nameof(SimHotspotControlResource.Region)).Value = "Chin";
        new SimHotspotControlResource(Key, hotspot.Data).Region.Should().Be(SimRegion.Chin);
    }
}
