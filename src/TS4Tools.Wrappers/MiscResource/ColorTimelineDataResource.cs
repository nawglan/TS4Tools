using TS4Tools.Resources;
using TS4Tools.Wrappers.MiscResource;

namespace TS4Tools.Wrappers;

/// <summary>
/// Color timeline data (Sims4Studio <c>ColorTimelineDataResource</c>): a single version 16 color timeline, the lighting,
/// sky, cloud, fog and bloom curves of one day/night cycle.
/// Type ID: 0xFD57A8D7
/// </summary>
/// <remarks>
/// <para>Source: legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines
/// 94-277 (ColorTimeLine Parse/UnParse, versions 13 and 14) and lines 468-542 (ColorData). Legacy reads a
/// <c>ColorTimeLine</c> only inside the world color timeline list (0x19301120, which the game install no longer has),
/// and has no handler for 0xFD57A8D7.</para>
/// <para>The layout was verified against every resource of this type in the game install (14 resources, 14 distinct
/// contents, 2,589 to 3,769 bytes, all version 16). Each one is one legacy <c>ColorTimeLine</c> stored on its own,
/// followed by what versions 15 and 16 add:</para>
/// <code>
/// uint32 version (16),
/// 16 curves (ambient ... cloud shadow), uint32 pointOfInterestId, 2 curves (bloom),
/// float sunriseTime, float sunsetTime, 5 curves (dense fog, moon and sun radius),
/// float starsAppearTime, float starsDisappearTime, uint8 remapTimeline,
/// 1 curve (unknownList), float unknown1, float unknown2
/// curve = uint32 count, then count times: float r, float g, float b, float a, float time
/// </code>
/// <para>The names up to <see cref="RemapTimeline"/> are the legacy names, and the game values fit them: sunrise 6,
/// sunset 18, stars appear 18 and disappear 6, remap 1, point of interest 0 in every resource. The Sims4Studio exports of
/// 2 resources (<c>FD57A8D7:00000000:0FC8A34AFF6CD727</c> and <c>FD57A8D7:00000000:288A55F9A30BC07E</c>) show the same
/// names in the same order and the same values. They label the rest only <c>U1</c> (a curve), <c>F1</c> and <c>F2</c>
/// (two floats), so it has neutral names: <see cref="UnknownList"/> has 8 points with times 0 to 1 and color-like
/// values (for example 37, 38, 42, 1 or 128, 128, 128, 1), and <see cref="Unknown1"/> and <see cref="Unknown2"/> are 0
/// in every resource. Sims4Studio shows these two as floats, so they are read as floats (the wrapper read them as
/// uint32 before; the bytes are the same). Which of these version 15 added and which version 16 added is not
/// known.</para>
/// <para>Other versions have no verified layout and are refused. The original bytes are kept and written back
/// unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
// The writer returns the stored bytes (Serialize), so a property grid edit would never be saved.
[ReadOnly(true)]
public sealed class ColorTimelineDataResource : TypedResource
{
    /// <summary>Type ID for color timeline data.</summary>
    public const uint TypeId = 0xFD57A8D7;

    /// <summary>The highest (and only) version found in game data.</summary>
    public const uint MaxSupportedVersion = 16;

    /// <summary>
    /// The versions the wrapper reads, in ascending order. A version that is not in this list has no verified layout
    /// and is refused.
    /// </summary>
    public static IReadOnlyList<uint> SupportedVersions { get; } = [MaxSupportedVersion];

    private byte[] _raw = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>Format version (16); 0 when empty.</summary>
    public uint Version { get; private set; }

    /// <summary>Legacy <c>AmbientColors</c>.</summary>
    public IReadOnlyList<TimelineColorData> AmbientColors { get; private set; } = [];

    /// <summary>Legacy <c>DirectionalColors</c>.</summary>
    public IReadOnlyList<TimelineColorData> DirectionalColors { get; private set; } = [];

    /// <summary>Legacy <c>ShadowColors</c>.</summary>
    public IReadOnlyList<TimelineColorData> ShadowColors { get; private set; } = [];

    /// <summary>Legacy <c>SkyHorizonColors</c>.</summary>
    public IReadOnlyList<TimelineColorData> SkyHorizonColors { get; private set; } = [];

    /// <summary>Legacy <c>FogStartRange</c>.</summary>
    public IReadOnlyList<TimelineColorData> FogStartRange { get; private set; } = [];

    /// <summary>Legacy <c>FogEndRange</c>.</summary>
    public IReadOnlyList<TimelineColorData> FogEndRange { get; private set; } = [];

    /// <summary>Legacy <c>SkyHorizonDarkColors</c>.</summary>
    public IReadOnlyList<TimelineColorData> SkyHorizonDarkColors { get; private set; } = [];

    /// <summary>Legacy <c>SkyLightColors</c>.</summary>
    public IReadOnlyList<TimelineColorData> SkyLightColors { get; private set; } = [];

    /// <summary>Legacy <c>SkyDarkColors</c>.</summary>
    public IReadOnlyList<TimelineColorData> SkyDarkColors { get; private set; } = [];

    /// <summary>Legacy <c>SunColors</c>.</summary>
    public IReadOnlyList<TimelineColorData> SunColors { get; private set; } = [];

    /// <summary>Legacy <c>HaloColors</c>.</summary>
    public IReadOnlyList<TimelineColorData> HaloColors { get; private set; } = [];

    /// <summary>Legacy <c>SunDarkCloudColors</c>.</summary>
    public IReadOnlyList<TimelineColorData> SunDarkCloudColors { get; private set; } = [];

    /// <summary>Legacy <c>SunLightCloudColors</c>.</summary>
    public IReadOnlyList<TimelineColorData> SunLightCloudColors { get; private set; } = [];

    /// <summary>Legacy <c>HorizonDarkCloudColors</c>.</summary>
    public IReadOnlyList<TimelineColorData> HorizonDarkCloudColors { get; private set; } = [];

    /// <summary>Legacy <c>HorizonLightCloudColors</c>.</summary>
    public IReadOnlyList<TimelineColorData> HorizonLightCloudColors { get; private set; } = [];

    /// <summary>Legacy <c>CloudShadowCloudColors</c>.</summary>
    public IReadOnlyList<TimelineColorData> CloudShadowCloudColors { get; private set; } = [];

    /// <summary>Legacy <c>PointOfInterestId</c> (0 in all game data).</summary>
    public uint PointOfInterestId { get; private set; }

    /// <summary>Legacy <c>BloomThresholds</c>.</summary>
    public IReadOnlyList<TimelineColorData> BloomThresholds { get; private set; } = [];

    /// <summary>Legacy <c>BloomIntensities</c>.</summary>
    public IReadOnlyList<TimelineColorData> BloomIntensities { get; private set; } = [];

    /// <summary>Legacy <c>SunriseTime</c> (6 in all game data).</summary>
    public float SunriseTime { get; private set; }

    /// <summary>Legacy <c>SunsetTime</c> (18 in all game data).</summary>
    public float SunsetTime { get; private set; }

    /// <summary>Legacy <c>DenseFogColors</c>.</summary>
    public IReadOnlyList<TimelineColorData> DenseFogColors { get; private set; } = [];

    /// <summary>Legacy <c>DenseFogStartRange</c>.</summary>
    public IReadOnlyList<TimelineColorData> DenseFogStartRange { get; private set; } = [];

    /// <summary>Legacy <c>DenseFogEndRange</c>.</summary>
    public IReadOnlyList<TimelineColorData> DenseFogEndRange { get; private set; } = [];

    /// <summary>Legacy <c>MoonRadiusMultipliers</c>.</summary>
    public IReadOnlyList<TimelineColorData> MoonRadiusMultipliers { get; private set; } = [];

    /// <summary>Legacy <c>SunRadiusMultipliers</c>.</summary>
    public IReadOnlyList<TimelineColorData> SunRadiusMultipliers { get; private set; } = [];

    /// <summary>Legacy <c>StarsAppearTime</c> (18 in all game data).</summary>
    public float StarsAppearTime { get; private set; }

    /// <summary>Legacy <c>StarsDisappearTime</c> (6 in all game data).</summary>
    public float StarsDisappearTime { get; private set; }

    /// <summary>Legacy <c>RemapTimeline</c> (version 14 and later; true in all game data).</summary>
    public bool RemapTimeline { get; private set; }

    /// <summary>
    /// Sims4Studio <c>U1</c>: a curve that legacy does not know (8 points in all game data; meaning not established).
    /// </summary>
    public IReadOnlyList<TimelineColorData> UnknownList { get; private set; } = [];

    /// <summary>Sims4Studio <c>F1</c>: first float after <see cref="UnknownList"/> (0 in all game data; meaning not established).</summary>
    public float Unknown1 { get; private set; }

    /// <summary>Sims4Studio <c>F2</c>: last float of the resource (0 in all game data; meaning not established).</summary>
    public float Unknown2 { get; private set; }

    /// <inheritdoc/>
    public ColorTimelineDataResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Source: WorldColorTimelineResource.cs lines 203-239 (field order up to remapTimeline); the rest is from game
        // data (see class remarks).
        var reader = new BoundedSpanReader(data, "Color timeline data");
        uint version = reader.ReadUInt32();
        if (!SupportedVersions.Contains(version))
            throw new UnsupportedResourceVersionException("Color timeline data", version, MaxSupportedVersion);

        var ambient = ReadCurve(ref reader);
        var directional = ReadCurve(ref reader);
        var shadow = ReadCurve(ref reader);
        var skyHorizon = ReadCurve(ref reader);
        var fogStart = ReadCurve(ref reader);
        var fogEnd = ReadCurve(ref reader);
        var skyHorizonDark = ReadCurve(ref reader);
        var skyLight = ReadCurve(ref reader);
        var skyDark = ReadCurve(ref reader);
        var sun = ReadCurve(ref reader);
        var halo = ReadCurve(ref reader);
        var sunDarkCloud = ReadCurve(ref reader);
        var sunLightCloud = ReadCurve(ref reader);
        var horizonDarkCloud = ReadCurve(ref reader);
        var horizonLightCloud = ReadCurve(ref reader);
        var cloudShadow = ReadCurve(ref reader);
        uint poiId = reader.ReadUInt32();
        var bloomThresholds = ReadCurve(ref reader);
        var bloomIntensities = ReadCurve(ref reader);
        float sunrise = reader.ReadSingle();
        float sunset = reader.ReadSingle();
        var denseFog = ReadCurve(ref reader);
        var denseFogStart = ReadCurve(ref reader);
        var denseFogEnd = ReadCurve(ref reader);
        var moonRadius = ReadCurve(ref reader);
        var sunRadius = ReadCurve(ref reader);
        float starsAppear = reader.ReadSingle();
        float starsDisappear = reader.ReadSingle();
        bool remap = reader.ReadByte() != 0;
        var unknownList = ReadCurve(ref reader);
        float unknown1 = reader.ReadSingle();
        float unknown2 = reader.ReadSingle();
        reader.ExpectEnd();

        _raw = data.ToArray();
        Version = version;
        AmbientColors = ambient;
        DirectionalColors = directional;
        ShadowColors = shadow;
        SkyHorizonColors = skyHorizon;
        FogStartRange = fogStart;
        FogEndRange = fogEnd;
        SkyHorizonDarkColors = skyHorizonDark;
        SkyLightColors = skyLight;
        SkyDarkColors = skyDark;
        SunColors = sun;
        HaloColors = halo;
        SunDarkCloudColors = sunDarkCloud;
        SunLightCloudColors = sunLightCloud;
        HorizonDarkCloudColors = horizonDarkCloud;
        HorizonLightCloudColors = horizonLightCloud;
        CloudShadowCloudColors = cloudShadow;
        PointOfInterestId = poiId;
        BloomThresholds = bloomThresholds;
        BloomIntensities = bloomIntensities;
        SunriseTime = sunrise;
        SunsetTime = sunset;
        DenseFogColors = denseFog;
        DenseFogStartRange = denseFogStart;
        DenseFogEndRange = denseFogEnd;
        MoonRadiusMultipliers = moonRadius;
        SunRadiusMultipliers = sunRadius;
        StarsAppearTime = starsAppear;
        StarsDisappearTime = starsDisappear;
        RemapTimeline = remap;
        UnknownList = unknownList;
        Unknown1 = unknown1;
        Unknown2 = unknown2;
    }

    // Source: WorldColorTimelineResource.cs lines 418-421 (ColorDataList) and 501-509 (ColorData r, g, b, a, time).
    private static TimelineColorData[] ReadCurve(ref BoundedSpanReader reader)
    {
        int count = reader.CheckCount(reader.ReadUInt32(), TimelineColorData.SerializedSize, "curve points");
        var points = new TimelineColorData[count];
        for (int i = 0; i < count; i++)
            points[i] = new TimelineColorData(
                reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        return points;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
