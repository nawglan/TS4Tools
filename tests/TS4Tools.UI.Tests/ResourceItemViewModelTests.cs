using AwesomeAssertions;
using TS4Tools.UI.ViewModels;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests for <see cref="ResourceItemViewModel"/>.
/// </summary>
public class ResourceItemViewModelTests
{
    [Fact]
    public void Constructor_SetsProperties()
    {
        // Arrange
        var key = new ResourceKey(0x220557DA, 0x12345678, 0xABCDEF0123456789);
        const uint fileSize = 1024;

        // Act
        var vm = new ResourceItemViewModel(key, fileSize);

        // Assert
        vm.Key.Should().Be(key);
        vm.FileSize.Should().Be(fileSize);
    }

    [Fact]
    public void TypeName_KnownType_ReturnsName()
    {
        // Arrange - STBL type
        var key = new ResourceKey(0x220557DA, 0, 0);
        var vm = new ResourceItemViewModel(key, 100);

        // Act & Assert
        vm.TypeName.Should().Be("String Table (STBL)");
    }

    [Fact]
    public void TypeName_NameMap_ReturnsName()
    {
        // Arrange
        var key = new ResourceKey(0x0166038C, 0, 0);
        var vm = new ResourceItemViewModel(key, 100);

        // Act & Assert
        vm.TypeName.Should().Be("Name Map");
    }

    [Fact]
    public void TypeName_SimData_ReturnsName()
    {
        // Arrange
        var key = new ResourceKey(0x545AC67A, 0, 0);
        var vm = new ResourceItemViewModel(key, 100);

        // Act & Assert
        vm.TypeName.Should().Be("SimData (DATA)");
    }

    [Fact]
    public void TypeName_DDS_ReturnsName()
    {
        // Arrange
        var key = new ResourceKey(0x00B2D882, 0, 0);
        var vm = new ResourceItemViewModel(key, 100);

        // Act & Assert
        vm.TypeName.Should().Be("Image (DDS/DST)");
    }

    [Fact]
    public void TypeName_NonLegacyPngType_IsNotGivenAFriendlyName()
    {
        // 0x00B00000 is not a type legacy s4pe knows (no Extensions.txt entry, no wrapper), so the
        // browser must not invent an "Image (PNG)" label for it.
        var key = new ResourceKey(0x00B00000, 0, 0);
        var vm = new ResourceItemViewModel(key, 100);

        vm.TypeName.Should().NotContain("PNG");
        vm.TypeName.Should().Contain("0x00B00000");
    }

    [Fact]
    public void TypeName_TuningXML_ReturnsName()
    {
        // Arrange
        var key = new ResourceKey(0x03B33DDF, 0, 0);
        var vm = new ResourceItemViewModel(key, 100);

        // Act & Assert
        vm.TypeName.Should().Be("Tuning (XML)");
    }

    [Fact]
    public void TypeName_UnknownType_ReturnsHexString()
    {
        // Arrange
        var key = new ResourceKey(0xDEADBEEF, 0, 0);
        var vm = new ResourceItemViewModel(key, 100);

        // Act & Assert
        vm.TypeName.Should().Be("Unknown (0xDEADBEEF)");
        vm.Tag.Should().Be("UNKN");
    }

    [Theory]
    [InlineData(0x01661233u, "MODL (0x01661233)", "MODL")]
    [InlineData(0x6B20C4F3u, "CLIP (0x6B20C4F3)", "CLIP")]
    public void TypeName_LegacyExtensionType_ReturnsLegacyTag(uint type, string expectedName, string expectedTag)
    {
        var vm = new ResourceItemViewModel(new ResourceKey(type, 0, 0), 100);

        vm.TypeName.Should().Be(expectedName);
        vm.Tag.Should().Be(expectedTag);
    }

    [Fact]
    public void TypeName_Mlod_IsNotMislabelledAsRig()
    {
        var vm = new ResourceItemViewModel(new ResourceKey(0x01D10F34, 0, 0), 100);

        vm.TypeName.Should().Be("Model LOD (MLOD)");
    }

    [Fact]
    public void DisplayKey_WithoutInstanceName_FormatsCorrectly()
    {
        // Arrange
        var key = new ResourceKey(0x12345678, 0xABCDEF01, 0xFEDCBA9876543210);
        var vm = new ResourceItemViewModel(key, 100);

        // Act & Assert
        vm.DisplayKey.Should().Be("G: 0xABCDEF01 | I: 0xFEDCBA9876543210");
    }

    [Fact]
    public void DisplayKey_WithZeros_FormatsWithLeadingZeros()
    {
        // Arrange
        var key = new ResourceKey(0x00000001, 0x00000002, 0x0000000000000003);
        var vm = new ResourceItemViewModel(key, 100);

        // Act & Assert
        vm.DisplayKey.Should().Be("G: 0x00000002 | I: 0x0000000000000003");
    }

    [Fact]
    public void InstanceName_WhenProvided_IsSet()
    {
        // Arrange
        var key = new ResourceKey(0x220557DA, 0, 0x123456789ABCDEF0);
        const string instanceName = "trait_Genius";

        // Act
        var vm = new ResourceItemViewModel(key, 100, instanceName);

        // Assert
        vm.InstanceName.Should().Be(instanceName);
        vm.HasInstanceName.Should().BeTrue();
    }

    [Fact]
    public void InstanceName_WhenNull_HasInstanceNameIsFalse()
    {
        // Arrange
        var key = new ResourceKey(0x220557DA, 0, 0x123456789ABCDEF0);

        // Act
        var vm = new ResourceItemViewModel(key, 100);

        // Assert
        vm.InstanceName.Should().BeNull();
        vm.HasInstanceName.Should().BeFalse();
    }

    [Fact]
    public void InstanceDisplay_WithName_ShowsName()
    {
        // Arrange
        var key = new ResourceKey(0x220557DA, 0, 0x123456789ABCDEF0);
        const string instanceName = "trait_Genius";

        // Act
        var vm = new ResourceItemViewModel(key, 100, instanceName);

        // Assert
        vm.InstanceDisplay.Should().Be("trait_Genius");
    }

    [Fact]
    public void InstanceDisplay_WithoutName_ShowsHex()
    {
        // Arrange
        var key = new ResourceKey(0x220557DA, 0, 0x123456789ABCDEF0);

        // Act
        var vm = new ResourceItemViewModel(key, 100);

        // Assert
        vm.InstanceDisplay.Should().Be("0x123456789ABCDEF0");
    }

    [Fact]
    public void DisplayKey_WithInstanceName_ShowsNameAndHex()
    {
        // Arrange
        var key = new ResourceKey(0x220557DA, 0x12345678, 0xABCDEF0123456789);
        const string instanceName = "simlish_strings";

        // Act
        var vm = new ResourceItemViewModel(key, 100, instanceName);

        // Assert
        vm.DisplayKey.Should().Be("G: 0x12345678 | simlish_strings (0xABCDEF0123456789)");
    }
}
