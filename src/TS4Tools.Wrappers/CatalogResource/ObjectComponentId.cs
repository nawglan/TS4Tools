// Source: ObjectDefinitionResource.cs line 48 (PropertyID.Components, a list of uint32); the names and values come from the
// game's Python: the key= argument of each native component class in objects/components/types.pyc,
// slot_component.pyc, video.pyc, live_drag_component.pyc and footprint_component.pyc (all in
// Data/Simulation/Gameplay/simulation.zip).

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// The native object components that the game names with a numeric <c>key</c>; the values in
/// <see cref="ObjectDefinitionResource.Components"/> are these keys. Source: the <c>key=</c> argument of each component
/// class: <c>objects/components/types.pyc</c> (Position, Render, Animation, Routing, Sim, Audio, Effects and Gameplay),
/// <c>slot_component.pyc</c>, <c>video.pyc</c>, <c>live_drag_component.pyc</c> and <c>footprint_component.pyc</c> in the
/// same folder, all in <c>Data/Simulation/Gameplay/simulation.zip</c>. Components that have no <c>key</c> are
/// script-only and are not listed in an object definition.
/// </summary>
public enum ObjectComponentId : uint
{
    /// <summary>The game's <c>PositionComponent</c> (1578750580).</summary>
    Position = 0x5E19D274,

    /// <summary>The game's <c>RenderComponent</c> (573464449).</summary>
    Render = 0x222E5F81,

    /// <summary>The game's <c>AnimationComponent</c> (3994535597).</summary>
    Animation = 0xEE17C6AD,

    /// <summary>The game's <c>RoutingComponent</c> (2561111181).</summary>
    Routing = 0x98A7748D,

    /// <summary>The game's <c>SimComponent</c> (577793786).</summary>
    Sim = 0x22706EFA,

    /// <summary>The game's <c>AudioComponent</c> (1069811801).</summary>
    Audio = 0x3FC40859,

    /// <summary>The game's <c>EffectsComponent</c> (1942696649).</summary>
    Effects = 0x73CB32C9,

    /// <summary>The game's <c>GameplayComponent</c> (89505537).</summary>
    Gameplay = 0x0555BF01,

    /// <summary>The game's <c>LiveDragComponent</c> (2125782609).</summary>
    LiveDrag = 0x7EB4DE51,

    /// <summary>The game's <c>SlotComponent</c> (787604481).</summary>
    Slot = 0x2EF1E401,

    /// <summary>The game's <c>VideoComponent</c> (2982943478).</summary>
    Video = 0xB1CC1AF6,

    /// <summary>The game's <c>FootprintComponent</c> (3355914538).</summary>
    Footprint = 0xC807312A,
}
