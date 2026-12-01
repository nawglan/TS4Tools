using AwesomeAssertions;
using TS4Tools.Wrappers.CatalogResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.CatalogResource;

/// <summary>
/// Pins <see cref="PlacementFlags"/> and <see cref="BuyCategory"/> to the game's <c>PlacementFlags</c> and
/// <c>BuyCategory</c> in simulation/build_buy.pyc (Data/Simulation/Gameplay/simulation.zip).
/// </summary>
public class BuildBuyEnumsTests
{
    [Theory]
    [InlineData(PlacementFlags.None, 0u)]
    [InlineData(PlacementFlags.CenterOnWall, 1u)]
    [InlineData(PlacementFlags.EdgeAgainstWall, 2u)]
    [InlineData(PlacementFlags.AdjustHeightOnWall, 4u)]
    [InlineData(PlacementFlags.Ceiling, 8u)]
    [InlineData(PlacementFlags.ImmovableByUser, 16u)]
    [InlineData(PlacementFlags.Diagonal, 32u)]
    [InlineData(PlacementFlags.Roof, 64u)]
    [InlineData(PlacementFlags.RequiresFence, 128u)]
    [InlineData(PlacementFlags.ShowObjIfWallDown, 256u)]
    [InlineData(PlacementFlags.SlottedToFence, 512u)]
    [InlineData(PlacementFlags.RequiresSlot, 1024u)]
    [InlineData(PlacementFlags.AllowedOnSlope, 2048u)]
    [InlineData(PlacementFlags.RepeatPlacement, 4096u)]
    [InlineData(PlacementFlags.NonDeleteable, 8192u)]
    [InlineData(PlacementFlags.NonInventoryable, 16384u)]
    [InlineData(PlacementFlags.NonAbandonable, 32768u)]
    [InlineData(PlacementFlags.RequiresTerrain, 65536u)]
    [InlineData(PlacementFlags.EncourageIndoor, 131072u)]
    [InlineData(PlacementFlags.EncourageOutdoor, 262144u)]
    [InlineData(PlacementFlags.NonDeletableByUser, 524288u)]
    [InlineData(PlacementFlags.NonInventoryableByUser, 1048576u)]
    [InlineData(PlacementFlags.RequiresWaterSurface, 2097152u)]
    [InlineData(PlacementFlags.AllowedInFountain, 4194304u)]
    [InlineData(PlacementFlags.GroundedAgainstWall, 8388608u)]
    [InlineData(PlacementFlags.NotBlueprintable, 16777216u)]
    [InlineData(PlacementFlags.IsHuman, 33554432u)]
    [InlineData(PlacementFlags.AllowedOnWaterSurface, 67108864u)]
    [InlineData(PlacementFlags.AllowedInPool, 134217728u)]
    [InlineData(PlacementFlags.OnWallTop, 268435456u)]
    [InlineData(PlacementFlags.ForceDesignable, 536870912u)]
    [InlineData(PlacementFlags.AlwaysBlueprintable, 1073741824u)]
    [InlineData(PlacementFlags.WallOptional, 2147483648u)]
    public void PlacementFlags_Value_EqualsGameValue(PlacementFlags flag, uint value)
    {
        ((uint)flag).Should().Be(value);
    }

    [Fact]
    public void PlacementFlags_NamesEveryBit()
    {
        var all = Enum.GetValues<PlacementFlags>().Aggregate(0u, (acc, f) => acc | (uint)f);

        all.Should().Be(uint.MaxValue);
        Enum.GetValues<PlacementFlags>().Should().HaveCount(33);
    }

    [Fact]
    public void PlacementFlags_ToString_PrintsSingleBits()
    {
        (PlacementFlags.CenterOnWall | PlacementFlags.EdgeAgainstWall).ToString()
            .Should().Be("CenterOnWall, EdgeAgainstWall");
    }

    [Theory]
    [InlineData(BuyCategory.None, 0u)]
    [InlineData(BuyCategory.Unused, 1u)]
    [InlineData(BuyCategory.Appliances, 2u)]
    [InlineData(BuyCategory.Electronics, 4u)]
    [InlineData(BuyCategory.Entertainment, 8u)]
    [InlineData(BuyCategory.Unused2, 16u)]
    [InlineData(BuyCategory.Lighting, 32u)]
    [InlineData(BuyCategory.Plumbing, 64u)]
    [InlineData(BuyCategory.Decor, 128u)]
    [InlineData(BuyCategory.Kids, 256u)]
    [InlineData(BuyCategory.Storage, 512u)]
    [InlineData(BuyCategory.Comfort, 2048u)]
    [InlineData(BuyCategory.Surface, 4096u)]
    [InlineData(BuyCategory.Vehicle, 8192u)]
    [InlineData(BuyCategory.Default, 2147483648u)]
    public void BuyCategory_Value_EqualsGameValue(BuyCategory category, uint value)
    {
        ((uint)category).Should().Be(value);
    }

    [Fact]
    public void BuyCategory_HasOnlyTheGameMembers()
    {
        Enum.GetValues<BuyCategory>().Should().HaveCount(15);
    }
}
