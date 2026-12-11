// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;

namespace PowerSharp.Primitives.IO;

/// <summary>
/// The operating-system-dependent defaults for temporary files: the single place, with the font-discovery
/// defaults and the parallelism policy, where library code may branch on the operating system (FR-PLT-013).
/// </summary>
internal static class TemporaryDirectoryDefaults
{
    /// <summary>
    /// Gets how temporary-file paths are compared: case-insensitively on Windows and macOS, whose default file
    /// systems ignore case, and ordinally elsewhere.
    /// </summary>
    internal static StringComparison PathComparison { get; } =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>
    /// Makes a file created with <paramref name="options"/> readable and writable by its owner only. On Windows
    /// the new file inherits the access rules of the temporary directory, because
    /// <see cref="FileStreamOptions.UnixCreateMode"/> is not supported there.
    /// </summary>
    /// <param name="options">The options of the file stream that creates the file.</param>
    internal static void RestrictToOwner(FileStreamOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }
    }
}
