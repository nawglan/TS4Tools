// Source: SimRegion in simulation/cas/cas_enums.pyc, Species and SpeciesExtended in simulation/sims/sim_info_types.pyc and
// OccultType in simulation/sims/occult/occult_enums.pyc, all in Data/Simulation/Gameplay/simulation.zip of the game install
// (no legacy s4pi equivalent: legacy keeps these values as plain numbers).

namespace TS4Tools.Wrappers.CasPartResource;

/// <summary>
/// The face or body region of a sim (game <c>SimRegion</c>, Sims4Studio <c>Region</c>). The game defines four aliases
/// (<c>MUZZLE</c>, <c>FRONTFEET</c>, <c>BACKFEET</c> and <c>WINGS</c>, for pets and fairies); they have the value of
/// another member, so a value prints as one of the two names.
/// </summary>
public enum SimRegion : uint
{
    /// <summary>Eyes.</summary>
    Eyes = 0,
    /// <summary>Nose.</summary>
    Nose = 1,
    /// <summary>Mouth.</summary>
    Mouth = 2,
    /// <summary>Alias of <see cref="Mouth"/> (game <c>MUZZLE</c>).</summary>
    Muzzle = Mouth,
    /// <summary>Cheeks.</summary>
    Cheeks = 3,
    /// <summary>Chin.</summary>
    Chin = 4,
    /// <summary>Jaw.</summary>
    Jaw = 5,
    /// <summary>Forehead.</summary>
    Forehead = 6,
    /// <summary>Brows.</summary>
    Brows = 8,
    /// <summary>Ears.</summary>
    Ears = 9,
    /// <summary>Head.</summary>
    Head = 10,
    /// <summary>Full face.</summary>
    FullFace = 12,
    /// <summary>Chest.</summary>
    Chest = 14,
    /// <summary>Upper chest.</summary>
    UpperChest = 15,
    /// <summary>Neck.</summary>
    Neck = 16,
    /// <summary>Shoulders.</summary>
    Shoulders = 17,
    /// <summary>Upper arm.</summary>
    UpperArm = 18,
    /// <summary>Lower arm.</summary>
    LowerArm = 19,
    /// <summary>Hands.</summary>
    Hands = 20,
    /// <summary>Alias of <see cref="Hands"/> (game <c>FRONTFEET</c>).</summary>
    FrontFeet = Hands,
    /// <summary>Waist.</summary>
    Waist = 21,
    /// <summary>Hips.</summary>
    Hips = 22,
    /// <summary>Belly.</summary>
    Belly = 23,
    /// <summary>Butt.</summary>
    Butt = 24,
    /// <summary>Thighs.</summary>
    Thighs = 25,
    /// <summary>Lower leg.</summary>
    LowerLeg = 26,
    /// <summary>Feet.</summary>
    Feet = 27,
    /// <summary>Alias of <see cref="Feet"/> (game <c>BACKFEET</c>).</summary>
    BackFeet = Feet,
    /// <summary>Body.</summary>
    Body = 28,
    /// <summary>Upper body.</summary>
    UpperBody = 29,
    /// <summary>Lower body.</summary>
    LowerBody = 30,
    /// <summary>Tail.</summary>
    Tail = 31,
    /// <summary>Fur.</summary>
    Fur = 32,
    /// <summary>Forelegs.</summary>
    ForeLegs = 33,
    /// <summary>Alias of <see cref="ForeLegs"/> (game <c>WINGS</c>).</summary>
    Wings = ForeLegs,
    /// <summary>Hind legs.</summary>
    HindLegs = 34,
    /// <summary>Invalid region.</summary>
    Invalid = 64
}

/// <summary>
/// The species of a sim (game <c>Species</c> and <c>SpeciesExtended</c>). Sims4Studio shows 2 as "LargeDog"; the game
/// calls it <c>DOG</c>.
/// </summary>
public enum Species : uint
{
    /// <summary>Invalid or not set (Sims4Studio shows "None").</summary>
    Invalid = 0,
    /// <summary>Human.</summary>
    Human = 1,
    /// <summary>Dog (Sims4Studio "LargeDog").</summary>
    Dog = 2,
    /// <summary>Cat.</summary>
    Cat = 3,
    /// <summary>Small dog (game <c>SpeciesExtended.SMALLDOG</c>).</summary>
    SmallDog = 4,
    /// <summary>Fox.</summary>
    Fox = 5,
    /// <summary>Horse.</summary>
    Horse = 6
}

/// <summary>The occult types of a sim, as flags (game <c>OccultType</c>).</summary>
[Flags]
public enum OccultType : uint
{
    /// <summary>No occult type.</summary>
    None = 0,
    /// <summary>Human.</summary>
    Human = 1,
    /// <summary>Alien.</summary>
    Alien = 1 << 1,
    /// <summary>Vampire.</summary>
    Vampire = 1 << 2,
    /// <summary>Mermaid.</summary>
    Mermaid = 1 << 3,
    /// <summary>Witch.</summary>
    Witch = 1 << 4,
    /// <summary>Werewolf.</summary>
    Werewolf = 1 << 5,
    /// <summary>Fairy.</summary>
    Fairy = 1 << 6
}
