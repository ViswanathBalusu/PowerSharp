// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Debug;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Graphics.Binary;

/// <summary>The settings of <see cref="PsdlReader.Read(System.ReadOnlySpan{byte}, PsdlReadOptions)"/> (docs/formats/psdl.md sections 5.12 and 9.4).</summary>
public sealed class PsdlReadOptions
{
    /// <summary>Gets the options that use every default: no font face resolver and the <see cref="ResourceLimits.Server"/> limits.</summary>
    public static PsdlReadOptions Default { get; } = new PsdlReadOptions();

    /// <summary>
    /// Gets the source of the font faces of the glyph runs, or <see langword="null"/> when the caller has none. The binary form names a face
    /// by its identity only (<c>RUN_INFO</c>); a file with glyph runs cannot be read without a resolver, and a face that the resolver does not
    /// know is an error. Each distinct identity is resolved once per call.
    /// </summary>
    public IFontFaceResolver? FontFaceResolver { get; init; }

    /// <summary>
    /// Gets the limits that the decoder applies before it allocates (<c>MaxInputBytes</c>, <c>MaxDisplayListCommands</c>,
    /// <c>MaxDisplayListPathPoints</c>, <c>MaxDisplayListResourcesPerKind</c>, <c>MaxSubListDepth</c>), or <see langword="null"/> for
    /// <see cref="ResourceLimits.Server"/>, the limits of the display-list builder.
    /// </summary>
    public ResourceLimits? Limits { get; init; }
}
