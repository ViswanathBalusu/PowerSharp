// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Text.Fonts.Discovery;

/// <summary>
/// The operating-system defaults of font discovery (spec 12, FR-PLT-013). This is the one file of font discovery that may branch on the
/// operating system (<c>eng/source-policy.json</c>); everything here is a default that options can override.
/// </summary>
internal static class SystemFontFolders
{
    /// <summary>
    /// Gets the comparer for directory paths of the current file system: case-insensitive on Windows and macOS, whose default file systems
    /// ignore case, and ordinal elsewhere.
    /// </summary>
    internal static StringComparer PathComparer { get; } =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
}
