// Source: legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/CASPartResource.cs lines 134-186 (highest version branch: 37),
// SkinToneResource.cs lines 85-92, SimOutfitResource.cs lines 66-123 and StyleLookResource.cs lines 61-82 (no version branches).
// Legacy has no equivalent exception: it parses newer versions with the newest layout it knows and silently
// misreads them. This port refuses instead, so a newer file is never rewritten corrupted. Wrappers that support
// versions newer than legacy (verified against game data) also refuse the unverified versions in between.

namespace TS4Tools.Wrappers;

/// <summary>
/// Thrown when a resource's format version has no known layout - it is newer than the highest version the
/// wrapper supports, or it is an unverified version below that - so it cannot be parsed (or rewritten) faithfully.
/// </summary>
public sealed class UnsupportedResourceVersionException : ResourceFormatException
{
    /// <summary>Creates the exception.</summary>
    /// <param name="resourceName">Wrapper name, e.g. "CASP".</param>
    /// <param name="version">The version read from the data.</param>
    /// <param name="maxSupportedVersion">The highest version this wrapper can parse.</param>
    public UnsupportedResourceVersionException(string resourceName, uint version, uint maxSupportedVersion)
        : base(DefaultMessage(resourceName, version, maxSupportedVersion))
    {
        ResourceName = resourceName;
        Version = version;
        MaxSupportedVersion = maxSupportedVersion;
    }

    /// <summary>Creates the exception with a custom message, e.g. for a version gap inside the supported range.</summary>
    /// <param name="resourceName">Wrapper name, e.g. "CSTR".</param>
    /// <param name="version">The version read from the data.</param>
    /// <param name="maxSupportedVersion">The highest version this wrapper can parse.</param>
    /// <param name="message">The exception message.</param>
    public UnsupportedResourceVersionException(string resourceName, uint version, uint maxSupportedVersion, string message)
        : base(message)
    {
        ResourceName = resourceName;
        Version = version;
        MaxSupportedVersion = maxSupportedVersion;
    }

    // A version at or below the maximum is refused only when it is an unverified gap, so "newer than" would be wrong.
    private static string DefaultMessage(string resourceName, uint version, uint maxSupportedVersion) =>
        version > maxSupportedVersion
            ? $"{resourceName} version 0x{version:X} is newer than the highest supported version (0x{maxSupportedVersion:X})"
            : $"{resourceName} version 0x{version:X} has no verified layout (not every version up to the highest supported 0x{maxSupportedVersion:X} is supported)";

    /// <summary>Wrapper name.</summary>
    public string ResourceName { get; }

    /// <summary>The version found in the data.</summary>
    public uint Version { get; }

    /// <summary>The highest version this wrapper parses.</summary>
    public uint MaxSupportedVersion { get; }
}
