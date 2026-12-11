// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Vba;

/// <summary>
/// The version of a VBA project: the <c>VersionMajor</c> and <c>VersionMinor</c> of its <c>PROJECTVERSION</c>
/// record ([MS-OVBA] 2.3.4.2.1.11). The value is read from a loaded project and preserved.
/// </summary>
public sealed class VbaProjectVersion
{
    /// <summary>Initializes a new instance of the <see cref="VbaProjectVersion"/> class.</summary>
    /// <param name="major">The major version (<c>VersionMajor</c>, 32 bits).</param>
    /// <param name="minor">The minor version (<c>VersionMinor</c>, 16 bits).</param>
    public VbaProjectVersion(uint major, ushort minor)
    {
        Major = major;
        Minor = minor;
    }

    /// <summary>Gets the major version.</summary>
    public uint Major { get; }

    /// <summary>Gets the minor version.</summary>
    public ushort Minor { get; }
}
