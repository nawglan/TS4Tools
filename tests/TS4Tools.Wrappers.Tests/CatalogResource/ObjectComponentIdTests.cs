using AwesomeAssertions;
using TS4Tools.Wrappers.CatalogResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.CatalogResource;

/// <summary>
/// Pins <see cref="ObjectComponentId"/> to the decimal <c>key=</c> arguments of the game's native component classes
/// (objects/components/*.pyc in Data/Simulation/Gameplay/simulation.zip).
/// </summary>
public class ObjectComponentIdTests
{
    [Theory]
    [InlineData(ObjectComponentId.Position, 1578750580u)]
    [InlineData(ObjectComponentId.Render, 573464449u)]
    [InlineData(ObjectComponentId.Animation, 3994535597u)]
    [InlineData(ObjectComponentId.Routing, 2561111181u)]
    [InlineData(ObjectComponentId.Sim, 577793786u)]
    [InlineData(ObjectComponentId.Audio, 1069811801u)]
    [InlineData(ObjectComponentId.Effects, 1942696649u)]
    [InlineData(ObjectComponentId.Gameplay, 89505537u)]
    [InlineData(ObjectComponentId.LiveDrag, 2125782609u)]
    [InlineData(ObjectComponentId.Slot, 787604481u)]
    [InlineData(ObjectComponentId.Video, 2982943478u)]
    [InlineData(ObjectComponentId.Footprint, 3355914538u)]
    public void Value_EqualsGameKey(ObjectComponentId id, uint key)
    {
        ((uint)id).Should().Be(key);
    }

    [Fact]
    public void Components_CanHoldTheEnumValues()
    {
        var resource = new ObjectDefinitionResource(new(ObjectDefinitionResource.TypeId, 0, 0), ReadOnlyMemory<byte>.Empty);
        resource.Components = [(uint)ObjectComponentId.Slot];

        resource.Components.Should().ContainSingle().Which.Should().Be(0x2EF1E401u);
    }
}
