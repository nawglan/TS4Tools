namespace TS4Tools;

/// <summary>
/// Exception thrown when a package file has an invalid format.
/// </summary>
public class PackageFormatException : Exception
{
    /// <inheritdoc />
    public PackageFormatException() { }
    /// <inheritdoc />
    public PackageFormatException(string message) : base(message) { }
    /// <inheritdoc />
    public PackageFormatException(string message, Exception innerException) : base(message, innerException) { }
}

/// <summary>
/// Exception thrown when a resource has an invalid format.
/// </summary>
public class ResourceFormatException : Exception
{
    /// <inheritdoc />
    public ResourceFormatException() { }
    /// <inheritdoc />
    public ResourceFormatException(string message) : base(message) { }
    /// <inheritdoc />
    public ResourceFormatException(string message, Exception innerException) : base(message, innerException) { }
}

/// <summary>
/// Exception thrown when a resource is not found in a package.
/// </summary>
public class ResourceNotFoundException : Exception
{
    /// <summary>
    /// The key of the resource that was not found.
    /// </summary>
    public ResourceKey Key { get; }

    /// <summary>
    /// Initializes a new instance with the specified resource key.
    /// </summary>
    /// <param name="key">The key of the resource that was not found.</param>
    public ResourceNotFoundException(ResourceKey key)
        : base($"Resource not found: {key}")
    {
        Key = key;
    }

    /// <summary>
    /// Initializes a new instance with the specified resource key and message.
    /// </summary>
    /// <param name="key">The key of the resource that was not found.</param>
    /// <param name="message">The error message.</param>
    public ResourceNotFoundException(ResourceKey key, string message)
        : base(message)
    {
        Key = key;
    }

    /// <summary>
    /// Initializes a new instance with the specified resource key, message, and inner exception.
    /// </summary>
    /// <param name="key">The key of the resource that was not found.</param>
    /// <param name="message">The error message.</param>
    /// <param name="innerException">The inner exception.</param>
    public ResourceNotFoundException(ResourceKey key, string message, Exception innerException)
        : base(message, innerException)
    {
        Key = key;
    }
}

/// <summary>
/// Thrown when a save failed while it wrote over the package file, and by each later operation of that package that
/// would read from the file or save over it. The file may be damaged. <see cref="RecoveryPath"/> names the file that
/// holds the complete saved package.
/// </summary>
/// <remarks>
/// Legacy has no counterpart: s4pi copies the saved image over the file with no handling of a failure
/// (legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 62-84). It is an <see cref="IOException"/>, so code
/// that catches that type keeps working. <see cref="Exception.InnerException"/> is the failure of the write for the
/// save that failed, and null for a later operation that the package refuses.
/// </remarks>
public sealed class PackageSaveDamagedException : IOException
{
    /// <summary>The full path of the package file that may be damaged. The same value for the failed save and for each later operation.</summary>
    public string PackagePath { get; }

    /// <summary>The full path of the file that holds the complete saved package.</summary>
    public string RecoveryPath { get; }

    /// <summary>Initializes a new instance.</summary>
    /// <param name="message">The error message. It names both files.</param>
    /// <param name="packagePath">The full path of the package file that may be damaged. Not empty.</param>
    /// <param name="recoveryPath">The full path of the file that holds the complete saved package. Not empty.</param>
    /// <param name="innerException">The failure of the write, if this is the save that failed.</param>
    public PackageSaveDamagedException(
        string message, string packagePath, string recoveryPath, Exception? innerException = null)
        : base(message, innerException)
    {
        ArgumentException.ThrowIfNullOrEmpty(packagePath);
        ArgumentException.ThrowIfNullOrEmpty(recoveryPath);
        PackagePath = packagePath;
        RecoveryPath = recoveryPath;
    }
}
