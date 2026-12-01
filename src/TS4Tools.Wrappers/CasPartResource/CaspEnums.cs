// Source: legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/CASPFlags.cs


namespace TS4Tools.Wrappers.CasPartResource;

/// <summary>
/// Pack icon visibility flag.
/// Source: CASPFlags.cs lines 26-29
/// </summary>
[Flags]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "Legacy name compatibility")]
public enum PackFlag : byte
{
    /// <summary>No flags set.</summary>
    None = 0,
    /// <summary>Hide the pack icon in CAS.</summary>
    HidePackIcon = 1
}

/// <summary>
/// CAS part visibility and behavior flags.
/// Source: CASPFlags.cs lines 31-40
/// </summary>
[Flags]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "Legacy name compatibility")]
public enum ParmFlag : byte
{
    /// <summary>No flags set.</summary>
    None = 0,
    /// <summary>Default part for body type.</summary>
    DefaultForBodyType = 1 << 0,
    /// <summary>Default thumbnail part.</summary>
    DefaultThumbnailPart = 1 << 1,
    /// <summary>Allow for random selection.</summary>
    AllowForRandom = 1 << 2,
    /// <summary>Show in UI.</summary>
    ShowInUI = 1 << 3,
    /// <summary>Show in Sim info demo.</summary>
    ShowInSimInfoDemo = 1 << 4,
    /// <summary>Show in CAS demo.</summary>
    ShowInCASDemo = 1 << 5
}

/// <summary>
/// Age and gender flags for CAS parts.
/// Source: CASPFlags.cs lines 42-54
/// </summary>
[Flags]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "Legacy name compatibility")]
public enum AgeGenderFlags : uint
{
    /// <summary>No flags set.</summary>
    None = 0,
    /// <summary>Baby age.</summary>
    Baby = 0x00000001,
    /// <summary>Toddler age.</summary>
    Toddler = 0x00000002,
    /// <summary>Child age.</summary>
    Child = 0x00000004,
    /// <summary>Teen age.</summary>
    Teen = 0x00000008,
    /// <summary>Young adult age.</summary>
    YoungAdult = 0x00000010,
    /// <summary>Adult age.</summary>
    Adult = 0x00000020,
    /// <summary>Elder age.</summary>
    Elder = 0x00000040,
    /// <summary>Infant age. Not in legacy CASPFlags.cs, which predates infants. The bit is the game's own
    /// (<c>Age.INFANT = 128</c> in sims/sim_info_types.pyc of Data/Simulation/Gameplay/simulation.zip), and
    /// Sims4Studio names it Infant in its exports of AgeGenderMapResource sets with the value 0x3080.</summary>
    Infant = 0x00000080,
    /// <summary>Male gender.</summary>
    Male = 0x00001000,
    /// <summary>Female gender.</summary>
    Female = 0x00002000
}

/// <summary>
/// Body type for CAS parts.
/// Source: CASPFlags.cs lines 56-117 (members 0 to 58); members 59 to 118 are the game's own
/// <c>BodyType</c> in sims/outfits/outfit_enums.pyc in Data/Simulation/Gameplay/simulation.zip. Where a legacy name
/// differs from the game's, the member keeps the legacy name and its note gives the game name.
/// </summary>
public enum BodyType : uint
{
    /// <summary>All body types.</summary>
    All = 0,
    /// <summary>Hat body type.</summary>
    Hat = 1,
    /// <summary>Hair body type.</summary>
    Hair = 2,
    /// <summary>Head body type.</summary>
    Head = 3,
    /// <summary>Face body type. The game names this body type <c>TEETH</c> (<c>BodyType.TEETH</c>).</summary>
    Face = 4,
    /// <summary>Body (full body) body type.</summary>
    Body = 5,
    /// <summary>Top (upper body) body type.</summary>
    Top = 6,
    /// <summary>Bottom (lower body) body type.</summary>
    Bottom = 7,
    /// <summary>Shoes body type.</summary>
    Shoes = 8,
    /// <summary>Accessories body type. The game names this body type <c>CUMMERBUND</c>.</summary>
    Accessories = 9,
    /// <summary>Earrings body type.</summary>
    Earrings = 0x0A,
    /// <summary>Glasses body type.</summary>
    Glasses = 0x0B,
    /// <summary>Necklace body type.</summary>
    Necklace = 0x0C,
    /// <summary>Gloves body type.</summary>
    Gloves = 0x0D,
    /// <summary>Left bracelet body type.</summary>
    BraceletLeft = 0x0E,
    /// <summary>Right bracelet body type.</summary>
    BraceletRight = 0x0F,
    /// <summary>Left lip ring body type.</summary>
    LipRingLeft = 0x10,
    /// <summary>Right lip ring body type.</summary>
    LipRingRight = 0x11,
    /// <summary>Left nose ring body type.</summary>
    NoseRingLeft = 0x12,
    /// <summary>Right nose ring body type.</summary>
    NoseRingRight = 0x13,
    /// <summary>Left brow ring body type.</summary>
    BrowRingLeft = 0x14,
    /// <summary>Right brow ring body type.</summary>
    BrowRingRight = 0x15,
    /// <summary>Left index finger ring body type.</summary>
    RingIndexLeft = 0x16,
    /// <summary>Right index finger ring body type.</summary>
    RingIndexRight = 0x17,
    /// <summary>Left third finger ring body type.</summary>
    RingThirdLeft = 0x18,
    /// <summary>Right third finger ring body type.</summary>
    RingThirdRight = 0x19,
    /// <summary>Left middle finger ring body type.</summary>
    RingMidLeft = 0x1A,
    /// <summary>Right middle finger ring body type.</summary>
    RingMidRight = 0x1B,
    /// <summary>Facial hair body type.</summary>
    FacialHair = 0x1C,
    /// <summary>Lipstick body type. The game names this body type <c>LIPS_TICK</c>.</summary>
    Lipstick = 0x1D,
    /// <summary>Eyeshadow body type.</summary>
    Eyeshadow = 0x1E,
    /// <summary>Eyeliner body type.</summary>
    Eyeliner = 0x1F,
    /// <summary>Blush body type.</summary>
    Blush = 0x20,
    /// <summary>Face paint body type.</summary>
    Facepaint = 0x21,
    /// <summary>Eyebrows body type.</summary>
    Eyebrows = 0x22,
    /// <summary>Eye color body type.</summary>
    Eyecolor = 0x23,
    /// <summary>Socks body type.</summary>
    Socks = 0x24,
    /// <summary>Mascara body type. The game names this body type <c>EYELASHES</c>.</summary>
    Mascara = 0x25,
    /// <summary>Forehead crease body type.</summary>
    ForeheadCrease = 0x26,
    /// <summary>Freckles body type.</summary>
    Freckles = 0x27,
    /// <summary>Left dimple body type.</summary>
    DimpleLeft = 0x28,
    /// <summary>Right dimple body type.</summary>
    DimpleRight = 0x29,
    /// <summary>Tights body type.</summary>
    Tights = 0x2A,
    /// <summary>Left lip mole body type.</summary>
    MoleLeftLip = 0x2B,
    /// <summary>Right lip mole body type.</summary>
    MoleRightLip = 0x2C,
    /// <summary>Lower left arm tattoo body type.</summary>
    TattooArmLowerLeft = 0x2D,
    /// <summary>Upper left arm tattoo body type.</summary>
    TattooArmUpperLeft = 0x2E,
    /// <summary>Lower right arm tattoo body type.</summary>
    TattooArmLowerRight = 0x2F,
    /// <summary>Upper right arm tattoo body type.</summary>
    TattooArmUpperRight = 0x30,
    /// <summary>Left leg tattoo body type.</summary>
    TattooLegLeft = 0x31,
    /// <summary>Right leg tattoo body type.</summary>
    TattooLegRight = 0x32,
    /// <summary>Lower back torso tattoo body type.</summary>
    TattooTorsoBackLower = 0x33,
    /// <summary>Upper back torso tattoo body type.</summary>
    TattooTorsoBackUpper = 0x34,
    /// <summary>Lower front torso tattoo body type.</summary>
    TattooTorsoFrontLower = 0x35,
    /// <summary>Upper front torso tattoo body type.</summary>
    TattooTorsoFrontUpper = 0x36,
    /// <summary>Left cheek mole body type.</summary>
    MoleLeftCheek = 0x37,
    /// <summary>Right cheek mole body type.</summary>
    MoleRightCheek = 0x38,
    /// <summary>Mouth crease body type.</summary>
    MouthCrease = 0x39,
    /// <summary>Skin overlay body type.</summary>
    SkinOverlay = 0x3A,
    /// <summary>Game <c>BodyType.FUR_BODY</c> (fur body).</summary>
    FurBody = 59,
    /// <summary>Game <c>BodyType.EARS</c> (ears).</summary>
    Ears = 60,
    /// <summary>Game <c>BodyType.TAIL</c> (tail).</summary>
    Tail = 61,
    /// <summary>Game <c>BodyType.SKINDETAIL_NOSE_COLOR</c> (skindetail nose color).</summary>
    SkinDetailNoseColor = 62,
    /// <summary>Game <c>BodyType.EYECOLOR_SECONDARY</c> (eyecolor secondary).</summary>
    EyeColorSecondary = 63,
    /// <summary>Game <c>BodyType.OCCULT_BROW</c> (occult brow).</summary>
    OccultBrow = 64,
    /// <summary>Game <c>BodyType.OCCULT_EYE_SOCKET</c> (occult eye socket).</summary>
    OccultEyeSocket = 65,
    /// <summary>Game <c>BodyType.OCCULT_EYE_LID</c> (occult eye lid).</summary>
    OccultEyeLid = 66,
    /// <summary>Game <c>BodyType.OCCULT_MOUTH</c> (occult mouth).</summary>
    OccultMouth = 67,
    /// <summary>Game <c>BodyType.OCCULT_LEFT_CHEEK</c> (occult left cheek).</summary>
    OccultLeftCheek = 68,
    /// <summary>Game <c>BodyType.OCCULT_RIGHT_CHEEK</c> (occult right cheek).</summary>
    OccultRightCheek = 69,
    /// <summary>Game <c>BodyType.OCCULT_NECK_SCAR</c> (occult neck scar).</summary>
    OccultNeckScar = 70,
    /// <summary>Game <c>BodyType.FOREARM_SCAR</c> (forearm scar).</summary>
    ForearmScar = 71,
    /// <summary>Game <c>BodyType.ACNE</c> (acne).</summary>
    Acne = 72,
    /// <summary>Game <c>BodyType.FINGERNAIL</c> (fingernail).</summary>
    Fingernail = 73,
    /// <summary>Game <c>BodyType.TOENAIL</c> (toenail).</summary>
    Toenail = 74,
    /// <summary>Game <c>BodyType.HAIRCOLOR_OVERRIDE</c> (haircolor override).</summary>
    HairColorOverride = 75,
    /// <summary>Game <c>BodyType.BITE</c> (bite).</summary>
    Bite = 76,
    /// <summary>Game <c>BodyType.BODYFRECKLES</c> (bodyfreckles).</summary>
    BodyFreckles = 77,
    /// <summary>Game <c>BodyType.BODYHAIR_ARM</c> (bodyhair arm).</summary>
    BodyHairArm = 78,
    /// <summary>Game <c>BodyType.BODYHAIR_LEG</c> (bodyhair leg).</summary>
    BodyHairLeg = 79,
    /// <summary>Game <c>BodyType.BODYHAIR_TORSOFRONT</c> (bodyhair torsofront).</summary>
    BodyHairTorsoFront = 80,
    /// <summary>Game <c>BodyType.BODYHAIR_TORSOBACK</c> (bodyhair torsoback).</summary>
    BodyHairTorsoBack = 81,
    /// <summary>Game <c>BodyType.BODYSCAR_ARMLEFT</c> (bodyscar armleft).</summary>
    BodyScarArmLeft = 82,
    /// <summary>Game <c>BodyType.BODYSCAR_ARMRIGHT</c> (bodyscar armright).</summary>
    BodyScarArmRight = 83,
    /// <summary>Game <c>BodyType.BODYSCAR_TORSOFRONT</c> (bodyscar torsofront).</summary>
    BodyScarTorsoFront = 84,
    /// <summary>Game <c>BodyType.BODYSCAR_TORSOBACK</c> (bodyscar torsoback).</summary>
    BodyScarTorsoBack = 85,
    /// <summary>Game <c>BodyType.BODYSCAR_LEGLEFT</c> (bodyscar legleft).</summary>
    BodyScarLegLeft = 86,
    /// <summary>Game <c>BodyType.BODYSCAR_LEGRIGHT</c> (bodyscar legright).</summary>
    BodyScarLegRight = 87,
    /// <summary>Game <c>BodyType.ATTACHMENT_BACK</c> (attachment back).</summary>
    AttachmentBack = 88,
    /// <summary>Game <c>BodyType.SKINDETAIL_ACNE_PUBERTY</c> (skindetail acne puberty).</summary>
    SkinDetailAcnePuberty = 89,
    /// <summary>Game <c>BodyType.SCARFACE</c> (scarface).</summary>
    ScarFace = 90,
    /// <summary>Game <c>BodyType.BIRTHMARKFACE</c> (birthmarkface).</summary>
    BirthmarkFace = 91,
    /// <summary>Game <c>BodyType.BIRTHMARKTORSOBACK</c> (birthmarktorsoback).</summary>
    BirthmarkTorsoBack = 92,
    /// <summary>Game <c>BodyType.BIRTHMARKTORSOFRONT</c> (birthmarktorsofront).</summary>
    BirthmarkTorsoFront = 93,
    /// <summary>Game <c>BodyType.BIRTHMARKARMS</c> (birthmarkarms).</summary>
    BirthmarkArms = 94,
    /// <summary>Game <c>BodyType.MOLEFACE</c> (moleface).</summary>
    MoleFace = 95,
    /// <summary>Game <c>BodyType.MOLECHESTUPPER</c> (molechestupper).</summary>
    MoleChestUpper = 96,
    /// <summary>Game <c>BodyType.MOLEBACKUPPER</c> (molebackupper).</summary>
    MoleBackUpper = 97,
    /// <summary>Game <c>BodyType.BIRTHMARKLEGS</c> (birthmarklegs).</summary>
    BirthmarkLegs = 98,
    /// <summary>Game <c>BodyType.STRETCHMARKS_FRONT</c> (stretchmarks front).</summary>
    StretchMarksFront = 99,
    /// <summary>Game <c>BodyType.STRETCHMARKS_BACK</c> (stretchmarks back).</summary>
    StretchMarksBack = 100,
    /// <summary>Game <c>BodyType.SADDLE</c> (saddle).</summary>
    Saddle = 101,
    /// <summary>Game <c>BodyType.BRIDLE</c> (bridle).</summary>
    Bridle = 102,
    /// <summary>Game <c>BodyType.REINS</c> (reins).</summary>
    Reins = 103,
    /// <summary>Game <c>BodyType.BLANKET</c> (blanket).</summary>
    Blanket = 104,
    /// <summary>Game <c>BodyType.SKINDETAIL_HOOF_COLOR</c> (skindetail hoof color).</summary>
    SkinDetailHoofColor = 105,
    /// <summary>Game <c>BodyType.HAIR_MANE</c> (hair mane).</summary>
    HairMane = 106,
    /// <summary>Game <c>BodyType.HAIR_TAIL</c> (hair tail).</summary>
    HairTail = 107,
    /// <summary>Game <c>BodyType.HAIR_FORELOCK</c> (hair forelock).</summary>
    HairForelock = 108,
    /// <summary>Game <c>BodyType.HAIR_FEATHERS</c> (hair feathers).</summary>
    HairFeathers = 109,
    /// <summary>Game <c>BodyType.HORN</c> (horn).</summary>
    Horn = 110,
    /// <summary>Game <c>BodyType.TAIL_BASE</c> (tail base).</summary>
    TailBase = 111,
    /// <summary>Game <c>BodyType.BIRTHMARKOCCULT</c> (birthmarkoccult).</summary>
    BirthmarkOccult = 112,
    /// <summary>Game <c>BodyType.TATTOO_HEAD</c> (tattoo head).</summary>
    TattooHead = 113,
    /// <summary>Game <c>BodyType.WINGS</c> (wings).</summary>
    Wings = 114,
    /// <summary>Game <c>BodyType.HEADDECO</c> (headdeco).</summary>
    HeadDeco = 115,
    /// <summary>Game <c>BodyType.SKINSPECULARITY</c> (skinspecularity).</summary>
    SkinSpecularity = 116,
    /// <summary>Game <c>BodyType.BASE_LAYER</c> (base layer).</summary>
    BaseLayer = 117,
    /// <summary>Game <c>BodyType.UNUSED</c> (unused).</summary>
    Unused = 118
}

/// <summary>
/// Occult types that can be disabled for a CAS part. The bits are the game's <see cref="OccultType"/> flags, and each
/// member is defined from it; the enum keeps its legacy name.
/// Source: CASPFlags.cs lines 119-124; members Vampire to Fairy are the game's <c>OccultType</c> in
/// sims/occult/occult_enums.pyc in Data/Simulation/Gameplay/simulation.zip.
/// </summary>
[Flags]
public enum OccultTypesDisabled : uint
{
    /// <summary>No occult types disabled.</summary>
    None = OccultType.None,
    /// <summary>Human occult type.</summary>
    Human = OccultType.Human,
    /// <summary>Alien occult type.</summary>
    Alien = OccultType.Alien,
    /// <summary>Vampire occult type (game <c>OccultType.VAMPIRE</c>).</summary>
    Vampire = OccultType.Vampire,
    /// <summary>Mermaid occult type (game <c>OccultType.MERMAID</c>).</summary>
    Mermaid = OccultType.Mermaid,
    /// <summary>Witch occult type (game <c>OccultType.WITCH</c>).</summary>
    Witch = OccultType.Witch,
    /// <summary>Werewolf occult type (game <c>OccultType.WEREWOLF</c>).</summary>
    Werewolf = OccultType.Werewolf,
    /// <summary>Fairy occult type (game <c>OccultType.FAIRY</c>).</summary>
    Fairy = OccultType.Fairy
}

/// <summary>
/// Body part exclusion flags (64-bit).
/// Used to specify which body types this part excludes.
/// Source: CASPFlags.cs lines 126-188 (bits 1 to 58); bits 59 to 63 follow the game's <c>make_body_type_flag</c>
/// in sims/outfits/outfit_enums.pyc in Data/Simulation/Gameplay/simulation.zip: bit n is <see cref="BodyType"/> n.
/// </summary>
[Flags]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "Legacy name compatibility")]
public enum ExcludePartFlag : ulong
{
    /// <summary>No parts excluded.</summary>
    None = 0,
    /// <summary>Exclude hat parts.</summary>
    Hat = 1ul << 1,
    /// <summary>Exclude hair parts.</summary>
    Hair = 1ul << 2,
    /// <summary>Exclude head parts.</summary>
    Head = 1ul << 3,
    /// <summary>Exclude face parts.</summary>
    Face = 1ul << 4,
    /// <summary>Exclude full body parts.</summary>
    FullBody = 1ul << 5,
    /// <summary>Exclude upper body parts.</summary>
    UpperBody = 1ul << 6,
    /// <summary>Exclude lower body parts.</summary>
    LowerBody = 1ul << 7,
    /// <summary>Exclude shoes parts.</summary>
    Shoes = 1ul << 8,
    /// <summary>Exclude accessories parts.</summary>
    Accessories = 1ul << 9,
    /// <summary>Exclude earrings parts.</summary>
    Earrings = 1ul << 10,
    /// <summary>Exclude glasses parts.</summary>
    Glasses = 1ul << 11,
    /// <summary>Exclude necklace parts.</summary>
    Necklace = 1ul << 12,
    /// <summary>Exclude gloves parts.</summary>
    Gloves = 1ul << 13,
    /// <summary>Exclude left wrist parts.</summary>
    WristLeft = 1ul << 14,
    /// <summary>Exclude right wrist parts.</summary>
    WristRight = 1ul << 15,
    /// <summary>Exclude left lip ring parts.</summary>
    LipRingLeft = 1ul << 16,
    /// <summary>Exclude right lip ring parts.</summary>
    LipRingRight = 1ul << 17,
    /// <summary>Exclude left nose ring parts.</summary>
    NoseRingLeft = 1ul << 18,
    /// <summary>Exclude right nose ring parts.</summary>
    NoseRingRight = 1ul << 19,
    /// <summary>Exclude left brow ring parts.</summary>
    BrowRingLeft = 1ul << 20,
    /// <summary>Exclude right brow ring parts.</summary>
    BrowRingRight = 1ul << 21,
    /// <summary>Exclude left index finger parts.</summary>
    IndexFingerLeft = 1ul << 22,
    /// <summary>Exclude right index finger parts.</summary>
    IndexFingerRight = 1ul << 23,
    /// <summary>Exclude left ring finger parts.</summary>
    RingFingerLeft = 1ul << 24,
    /// <summary>Exclude right ring finger parts.</summary>
    RingFingerRight = 1ul << 25,
    /// <summary>Exclude left middle finger parts.</summary>
    MiddleFingerLeft = 1ul << 26,
    /// <summary>Exclude right middle finger parts.</summary>
    MiddleFingerRight = 1ul << 27,
    /// <summary>Exclude facial hair parts.</summary>
    FacialHair = 1ul << 28,
    /// <summary>Exclude lipstick parts.</summary>
    Lipstick = 1ul << 29,
    /// <summary>Exclude eyeshadow parts.</summary>
    Eyeshadow = 1ul << 30,
    /// <summary>Exclude eyeliner parts.</summary>
    Eyeliner = 1ul << 31,
    /// <summary>Exclude blush parts.</summary>
    Blush = 1ul << 32,
    /// <summary>Exclude face paint parts.</summary>
    Facepaint = 1ul << 33,
    /// <summary>Exclude eyebrows parts.</summary>
    Eyebrows = 1ul << 34,
    /// <summary>Exclude eye color parts.</summary>
    Eyecolor = 1ul << 35,
    /// <summary>Exclude socks parts.</summary>
    Socks = 1ul << 36,
    /// <summary>Exclude mascara parts.</summary>
    Mascara = 1ul << 37,
    /// <summary>Exclude forehead crease parts.</summary>
    CreaseForehead = 1ul << 38,
    /// <summary>Exclude freckles parts.</summary>
    Freckles = 1ul << 39,
    /// <summary>Exclude left dimple parts.</summary>
    DimpleLeft = 1ul << 40,
    /// <summary>Exclude right dimple parts.</summary>
    DimpleRight = 1ul << 41,
    /// <summary>Exclude tights parts.</summary>
    Tights = 1ul << 42,
    /// <summary>Exclude left lip mole parts.</summary>
    MoleLipLeft = 1ul << 43,
    /// <summary>Exclude right lip mole parts.</summary>
    MoleLipRight = 1ul << 44,
    /// <summary>Exclude lower left arm tattoo parts.</summary>
    TattooArmLowerLeft = 1ul << 45,
    /// <summary>Exclude upper left arm tattoo parts.</summary>
    TattooArmUpperLeft = 1ul << 46,
    /// <summary>Exclude lower right arm tattoo parts.</summary>
    TattooArmLowerRight = 1ul << 47,
    /// <summary>Exclude upper right arm tattoo parts.</summary>
    TattooArmUpperRight = 1ul << 48,
    /// <summary>Exclude left leg tattoo parts.</summary>
    TattooLegLeft = 1ul << 49,
    /// <summary>Exclude right leg tattoo parts.</summary>
    TattooLegRight = 1ul << 50,
    /// <summary>Exclude lower back torso tattoo parts.</summary>
    TattooTorsoBackLower = 1ul << 51,
    /// <summary>Exclude upper back torso tattoo parts.</summary>
    TattooTorsoBackUpper = 1ul << 52,
    /// <summary>Exclude lower front torso tattoo parts.</summary>
    TattooTorsoFrontLower = 1ul << 53,
    /// <summary>Exclude upper front torso tattoo parts.</summary>
    TattooTorsoFrontUpper = 1ul << 54,
    /// <summary>Exclude left cheek mole parts.</summary>
    MoleCheekLeft = 1ul << 55,
    /// <summary>Exclude right cheek mole parts.</summary>
    MoleCheekRight = 1ul << 56,
    /// <summary>Exclude mouth crease parts.</summary>
    CreaseMouth = 1ul << 57,
    /// <summary>Exclude skin overlay parts.</summary>
    SkinOverlay = 1ul << 58,
    /// <summary>Exclude fur body parts (bit 59).</summary>
    FurBody = 1ul << 59,
    /// <summary>Exclude ears parts (bit 60).</summary>
    Ears = 1ul << 60,
    /// <summary>Exclude tail parts (bit 61).</summary>
    Tail = 1ul << 61,
    /// <summary>Exclude skindetail nose color parts (bit 62).</summary>
    SkinDetailNoseColor = 1ul << 62,
    /// <summary>Exclude eyecolor secondary parts (bit 63).</summary>
    EyeColorSecondary = 1ul << 63
}

/// <summary>
/// CAS panel group type flags.
/// Source: CASPFlags.cs lines 190-212
/// </summary>
[Flags]
public enum CASPanelGroupType : uint
{
    /// <summary>Unknown value 0.</summary>
    Unknown0 = 0,
    /// <summary>Unknown value 1.</summary>
    Unknown1 = 1,
    /// <summary>Head and ears panel group.</summary>
    HeadAndEars = 2,
    /// <summary>Unknown value 3.</summary>
    Unknown3 = 4,
    /// <summary>Mouth panel group.</summary>
    Mouth = 8,
    /// <summary>Nose panel group.</summary>
    Nose = 16,
    /// <summary>Unknown value 6.</summary>
    Unknown6 = 32,
    /// <summary>Eyelash panel group.</summary>
    Eyelash = 64,
    /// <summary>Eyes panel group.</summary>
    Eyes = 128,
    /// <summary>Unknown value 9.</summary>
    Unknown9 = 256,
    /// <summary>Unknown value A.</summary>
    UnknownA = 512,
    /// <summary>Unknown value B.</summary>
    UnknownB = 1024,
    /// <summary>Unknown value C.</summary>
    UnknownC = 2048,
    /// <summary>Unknown value D.</summary>
    UnknownD = 4096,
    /// <summary>Unknown value E.</summary>
    UnknownE = 8192,
    /// <summary>Unknown value F.</summary>
    UnknownF = 16384
}

/// <summary>
/// CAS panel sort type flags.
/// Source: CASPFlags.cs lines 214-236
/// </summary>
[Flags]
public enum CASPanelSortType : uint
{
    /// <summary>Unknown value 0.</summary>
    Unknown0 = 0,
    /// <summary>Unknown value 1.</summary>
    Unknown1 = 1,
    /// <summary>Unknown value 2.</summary>
    Unknown2 = 2,
    /// <summary>Unknown value 3.</summary>
    Unknown3 = 4,
    /// <summary>Unknown value 4.</summary>
    Unknown4 = 8,
    /// <summary>Unknown value 5.</summary>
    Unknown5 = 16,
    /// <summary>Unknown value 6.</summary>
    Unknown6 = 32,
    /// <summary>Unknown value 7.</summary>
    Unknown7 = 64,
    /// <summary>Unknown value 8.</summary>
    Unknown8 = 128,
    /// <summary>Unknown value 9.</summary>
    Unknown9 = 256,
    /// <summary>Unknown value A.</summary>
    UnknownA = 512,
    /// <summary>Unknown value B.</summary>
    UnknownB = 1024,
    /// <summary>Unknown value C.</summary>
    UnknownC = 2048,
    /// <summary>Unknown value D.</summary>
    UnknownD = 4096,
    /// <summary>Unknown value E.</summary>
    UnknownE = 8192,
    /// <summary>Unknown value F.</summary>
    UnknownF = 16384
}

/// <summary>
/// CAS part region enum used in RegionMap / GEOMListResource.
/// Source: CASPFlags.cs lines 238-264
/// </summary>
public enum CASPartRegion : uint
{
    /// <summary>
    /// "Base" sub-part by definition does not compete with any other subparts.
    /// </summary>
    Base = 0,
    /// <summary>Ankle region.</summary>
    Ankle,
    /// <summary>Calf region.</summary>
    Calf,
    /// <summary>Knee region.</summary>
    Knee,
    /// <summary>Left hand region.</summary>
    HandLeft,
    /// <summary>Left wrist region.</summary>
    WristLeft,
    /// <summary>Left bicep region.</summary>
    BicepLeft,
    /// <summary>Low belt region.</summary>
    BeltLow,
    /// <summary>High belt region.</summary>
    BeltHigh,
    /// <summary>Hair/hat region A.</summary>
    HairHatA,
    /// <summary>Hair/hat region B.</summary>
    HairHatB,
    /// <summary>Hair/hat region C.</summary>
    HairHatC,
    /// <summary>Hair/hat region D.</summary>
    HairHatD,
    /// <summary>Neck region.</summary>
    Neck,
    /// <summary>Chest region.</summary>
    Chest,
    /// <summary>Stomach region.</summary>
    Stomach,
    /// <summary>Right hand region.</summary>
    HandRight,
    /// <summary>Right wrist region.</summary>
    WristRight,
    /// <summary>Right bicep region.</summary>
    BicepRight,
    /// <summary>Necklace shadow region.</summary>
    NecklaceShadow,
    /// <summary>Maximum region value.</summary>
    Max
}
