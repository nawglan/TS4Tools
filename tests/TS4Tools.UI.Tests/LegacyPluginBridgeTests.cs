using AwesomeAssertions;
using TS4Tools.Compatibility;
using TS4Tools.Package;
using TS4Tools.Resources;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using TS4Tools.UI.ViewModels.Editors;
using TS4Tools.UI.Views.Controls;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// A legacy-style s4pi wrapper plugin (tests/TS4Tools.TestLegacyPlugin, recompiled against TS4Tools.Compatibility)
/// dropped into the Wrappers folder is used by the UI: Value view, property grid and commit.
/// </summary>
/// <remarks>
/// Legacy behaviour under test: legacy_references/Sims4Tools/s4pi/WrapperDealer/WrapperDealer.cs lines 87-129
/// (plugin handlers are found at start-up and used for their types) and legacy_references/Sims4Tools/s4pe/MainForm.cs
/// lines 2663-2669 (ResourceChanged marks the resource dirty), 2947-2955 (string Value field is the preview) and
/// 3060-3073 (Commit writes the wrapper's data back).
/// </remarks>
public sealed class LegacyPluginBridgeTests : IDisposable
{
    private const uint CounterType = 0x7E570001;
    private const uint StblType = 0x220557DA;
    private static readonly ResourceKey CounterKey = new(CounterType, 0, 0x42);

    private readonly string _pluginFolder = Path.Combine(Path.GetTempPath(), "ts4tools-legacy-plugin-" + Guid.NewGuid().ToString("N"));

    public LegacyPluginBridgeTests()
    {
        var built = Path.Combine(AppContext.BaseDirectory, "LegacyTestPlugin", "TS4Tools.TestLegacyPlugin.dll");
        File.Exists(built).Should().BeTrue("the test plugin is copied next to the tests by the build");
        Directory.CreateDirectory(_pluginFolder);
        File.Copy(built, Path.Combine(_pluginFolder, "TS4Tools.TestLegacyPlugin.dll"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_pluginFolder, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private ResourceHandlerRegistry CreateRegistry(out IReadOnlyList<WrapperLoadError> errors,
        out IReadOnlyDictionary<uint, Type> legacy, params string[] disabled) =>
        WrapperRegistryService.CreateRegistry(disabled, _pluginFolder, out errors, out _, out legacy);

    private static byte[] Counter(uint value) => BitConverter.GetBytes(value);

    [Fact]
    public void PluginFolder_LegacyHandler_IsRegisteredForItsType()
    {
        var registry = CreateRegistry(out var errors, out var legacy);

        var factory = registry.GetFactory(CounterType).Should().BeOfType<LegacyResourceFactory>().Subject;
        factory.WrapperType.FullName.Should().Be("LegacyTestPlugin.CounterResource");
        legacy.Should().ContainKey(CounterType).WhoseValue.Should().BeSameAs(factory.WrapperType);

        // The plugin's AResource is the host's type, so the wrapper really is an s4pi resource here.
        typeof(s4pi.Interfaces.AResource).IsAssignableFrom(factory.WrapperType).Should().BeTrue();

        // STBL stays with the built-in wrapper and "*" does not replace the default; both are reported.
        registry.GetFactory(StblType).Should().NotBeOfType<LegacyResourceFactory>();
        registry.DefaultFactory.Should().NotBeOfType<LegacyResourceFactory>();
        errors.Should().Contain(e => e.Message.Contains("0x220557DA", StringComparison.Ordinal));
        errors.Should().Contain(e => e.Message.Contains("\"*\"", StringComparison.Ordinal));
    }

    [Fact]
    public void LegacyWrapper_ShowsItsValueText()
    {
        var registry = CreateRegistry(out _, out _);

        var selection = ResourceViewerFactory.Create(CounterKey, Counter(0x1234), registry, new ResourceViewerOptions(false, true, false, false, PrettyPrintXml: true));

        selection.Kind.Should().Be(ResourceViewKind.Value);
        selection.Wrapper.Should().BeOfType<LegacyResourceAdapter>();
        var value = selection.EditorViewModel.Should().BeOfType<ValueViewerViewModel>().Subject;
        value.Text.Should().Contain("Counter: 0x00001234");
        value.Title.Should().Be("Value (CounterResource)");
    }

    [Fact]
    public void LegacyWrapper_CanBeDisabledLikeAnyWrapper()
    {
        var entry = ResourceHandlerRegistry.FormatDisabledWrapper(CounterType, typeof(LegacyResourceFactory));

        var registry = CreateRegistry(out _, out _, entry);

        registry.GetFactory(CounterType).Should().BeNull();
    }

    [Fact]
    public void ManageWrappers_ListsTheLegacyWrapperUnderItsOwnName()
    {
        var registry = CreateRegistry(out var errors, out var legacy);
        var service = new WrapperRegistryService(registry, legacy);

        var vm = new ManageWrappersViewModel(service);

        var row = vm.AllWrappers.Single(w => w.ResourceType == CounterType);
        row.WrapperName.Should().Be("CounterResource");
        row.FileName.Should().Be("TS4Tools.TestLegacyPlugin.dll");
        row.FactoryType.Should().Be<LegacyResourceFactory>();
        errors.Should().NotBeEmpty();
    }

    [Fact]
    public async Task MainWindow_PropertyGridEdit_OnLegacyWrapper_IsCommittedToThePackage()
    {
        var registry = CreateRegistry(out _, out _);
        var package = DbpfPackage.CreateNew();
        package.ResourceHandlers = registry;
        var entry = package.AddResource(CounterKey, Counter(1))!;

        var vm = new MainWindowViewModel(new MockFileSystemService(), new FakeDialogService(), _ => null)
        {
            ShellSettings = new AppSettings(),
            Storage = new FakeStorageService(),
            SaveSettingsAsync = () => Task.CompletedTask
        };
        await vm.AttachPackageAsync(package, "");
        vm.SelectedResource = vm.Resources.Single();
        await vm.PendingSelectionTask;

        vm.CurrentResourceWrapper.Should().BeOfType<LegacyResourceAdapter>();
        vm.CurrentEditorViewModel.Should().BeOfType<ValueViewerViewModel>();

        // The grid shows the legacy object's own fields; editing one makes the resource committable.
        vm.TogglePropertyGridCommand.Execute(null);
        vm.CurrentPropertyGrid!.TypeName.Should().Be("CounterResource");
        vm.CurrentPropertyGrid.Properties.Single(p => p.Name == "Counter").Value = "0x00000063";
        vm.IsResourceDirty.Should().BeTrue();

        vm.CommitCommand.Execute(null);

        var data = await package.GetResourceDataAsync(entry);
        data.ToArray().Should().Equal(Counter(99));
        vm.IsPackageDirty.Should().BeTrue();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task MainWindow_PropertyGrid_OnLegacyWrapper_FollowsAChangeOfTheLegacyObject()
    {
        // Issue #262 point 1: the grid shows the legacy object, and the adapter raises Changed when the legacy object
        // raises ResourceChanged. The grid must follow the adapter, as the legacy object is no TS4Tools IResource.
        var registry = CreateRegistry(out _, out _);
        var package = DbpfPackage.CreateNew();
        package.ResourceHandlers = registry;
        package.AddResource(CounterKey, Counter(1));

        var vm = new MainWindowViewModel(new MockFileSystemService(), new FakeDialogService(), _ => null)
        {
            ShellSettings = new AppSettings(),
            Storage = new FakeStorageService(),
            SaveSettingsAsync = () => Task.CompletedTask
        };
        try
        {
            await vm.AttachPackageAsync(package, "");
            vm.SelectedResource = vm.Resources.Single();
            await vm.PendingSelectionTask;
            vm.TogglePropertyGridCommand.Execute(null);
            var grid = vm.CurrentPropertyGrid!;
            var row = grid.Properties.Single(p => p.Name == "Counter");
            var raised = 0;
            var edits = 0;
            void OnRow(object? sender, PropertyChangedEventArgs e)
            {
                if (e.PropertyName == nameof(row.Value)) raised++;
            }
            void OnEdit(object? sender, EventArgs e) => edits++;
            row.PropertyChanged += OnRow;
            grid.PropertyValueChanged += OnEdit;
            try
            {
                // Another editor of the legacy object: a write that does not go through the grid.
                var legacy = ((LegacyResourceAdapter)vm.CurrentResourceWrapper!).LegacyResource;
                legacy.GetType().GetProperty("Counter")!.SetValue(legacy, 5u);

                raised.Should().Be(1, "the row shows the new value of the legacy object");
                row.Value.Should().Be("0x00000005");
                edits.Should().Be(0, "it is no edit of the grid");
                vm.IsResourceDirty.Should().BeTrue("the adapter reports the change to the main window");
            }
            finally
            {
                grid.PropertyValueChanged -= OnEdit;
                row.PropertyChanged -= OnRow;
            }
        }
        finally
        {
            await vm.DisposeAsync();
        }
    }

    /// <summary>
    /// A legacy-style object whose priorities give another order than its property names. It derives from the legacy
    /// base class, as every object of an s4pi plugin does: the grid orders the rows of such an object as s4pe does.
    /// <c>AB</c> and <c>Ab</c> have the same priority, so their order shows the comparison of names: ordinal puts
    /// <c>AB</c> first, a culture comparison puts <c>Ab</c> first.
    /// </summary>
    private sealed class Prioritized : s4pi.Interfaces.AApiVersionedFields
    {
        public override int RecommendedApiVersion => 1;

        public override List<string> ContentFields => GetContentFields(requestedApiVersion, GetType());

        public int Aardvark { get; set; }

        [s4pi.Interfaces.ElementPriority(2)]
        public int Alpha { get; set; }

        [s4pi.Interfaces.ElementPriority(1)]
        public int Beta { get; set; }

        [s4pi.Interfaces.ElementPriority(3)]
        public int Ab { get; set; }

        [s4pi.Interfaces.ElementPriority(3)]
        public int AB { get; set; }
    }

    /// <summary>A legacy-style object that holds legacy objects: one nested and in a list.</summary>
    private sealed class PrioritizedHolder : s4pi.Interfaces.AApiVersionedFields
    {
        public override int RecommendedApiVersion => 1;

        public override List<string> ContentFields => GetContentFields(requestedApiVersion, GetType());

        [s4pi.Interfaces.ElementPriority(1)]
        public Prioritized Inner { get; set; } = new();

        [s4pi.Interfaces.ElementPriority(2)]
        public List<Prioritized> Items { get; } = [new()];
    }

    private static readonly string[] PrioritizedOrder = ["Beta", "Alpha", "AB", "Ab", "Aardvark"];

    private static IEnumerable<string> PrioritizedNames(IEnumerable<PropertyItem> rows) =>
        rows.Select(r => r.Name).Where(PrioritizedOrder.Contains);

    // Source: legacy_references/Sims4Tools/s4pi/Interfaces/AApiVersionedFields.cs line 206 (GetContentFields sorts the
    // fields with PriorityComparer) and lines 243-262 (PriorityComparer: by ElementPriorityAttribute.GetPriority, then
    // by ordinal name); legacy_references/Sims4Tools/s4pe/s4pePropertyGrid/S4PIPropertyGrid.cs lines 158-178
    // (AApiVersionedFieldsCTD.GetProperties uses that list for each nested object), and NewGridForm.Designer.cs line 126
    // (PropertySort.NoSort: the grid keeps that order). A field with no attribute comes last.

    [Fact]
    public void PropertyGrid_OrdersTheRowsByTheLegacyElementPriority()
    {
        using var grid = new PropertyGridViewModel();

        grid.LoadResource(new Prioritized());

        PrioritizedNames(grid.Properties).Should().Equal(PrioritizedOrder);
    }

    [Fact]
    public void PropertyGrid_OrdersANestedLegacyObjectAndAListElement_ByTheLegacyElementPriority()
    {
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(new PrioritizedHolder());

        grid.Properties.Select(p => p.Name).Take(2).Should().Equal("Inner", "Items");
        var inner = grid.Properties.Single(p => p.Name == nameof(PrioritizedHolder.Inner));
        PrioritizedNames(inner.Children).Should().Equal(PrioritizedOrder);
        var element = grid.Properties.Single(p => p.Name == nameof(PrioritizedHolder.Items)).Children.Single();
        PrioritizedNames(element.Children).Should().Equal(PrioritizedOrder);
    }

    [Fact]
    public void PropertyGrid_KeepsTheOrderOfATS4ToolsWrapper_AtTheTopAndANestedLevel()
    {
        // The wrappers of TS4Tools carry no priority: the top-level rows keep "key properties first, then name", and
        // the rows of a nested object keep the order of the declaration. This test passed before the legacy order
        // was used for nested objects too.
        var cobj = new TS4Tools.Wrappers.CatalogResource.CobjResource(new ResourceKey(0x319E4F1D, 0, 1), ReadOnlyMemory<byte>.Empty);
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(cobj);

        grid.Properties.Select(p => p.Name).Should().Equal(TopLevelCobjRows);
        grid.Properties.Single(p => p.Name == "CommonBlock").Children.Select(p => p.Name).Should().Equal(CommonBlockRows);
    }

    private static readonly string[] TopLevelCobjRows =
    [
        "Version",
        "AmbienceFileInstanceId",
        "AuralAmbientObject",
        "AuralMaterials1",
        "AuralMaterials2",
        "AuralMaterials3",
        "AuralMaterialsVersion",
        "AuralPropertiesU1",
        "AuralPropertiesU2",
        "AuralPropertiesVersion",
        "AuralQuality",
        "BuyCategory",
        "CanItemDepreciate",
        "CatalogGroup",
        "Colors",
        "CommonBlock",
        "FallbackObjectKey",
        "FenceHeight",
        "IsDirty",
        "IsOverrideAmbience",
        "IsStackable",
        "Placement",
        "PlacementFlagsHigh",
        "PlacementFlagsLow",
        "ProxyObjectKey",
        "SlotDecoSize",
        "SlotTypeSet",
        "StateUsage",
        "Unused0",
        "Unused1",
        "Unused2",
    ];

    private static readonly string[] CommonBlockRows =
    [
        "CommonBlockVersion",
        "NameHash",
        "DescriptionHash",
        "Price",
        "ThumbnailHash",
        "DevCategoryFlags",
        "ProductStyles",
        "PackId",
        "PackOptions",
        "ReservedBytes",
        "Unused2",
        "Unused3",
        "Tags",
        "SellingPoints",
        "UnlockByHash",
        "UnlockedByHash",
        "SwatchColorsSortPriority",
        "VarientThumbImageHash",
    ];
}
