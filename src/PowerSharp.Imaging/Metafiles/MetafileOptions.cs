// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Imaging.Metafiles;

/// <summary>The options of <see cref="MetafileInterpreter.Interpret"/> (spec 14 section 3.5).</summary>
public sealed record MetafileOptions
{
    private readonly ImageLimits _limits = ImageLimits.Default;

    /// <summary>Gets the fonts of text, or <see langword="null"/>: text is then not drawn.</summary>
    public IFontProvider? Fonts { get; init; }

    /// <summary>
    /// Gets the store that receives the bitmaps of the metafile as PNG files, which the display list names by identity, or
    /// <see langword="null"/>: bitmaps are then not drawn (PS1409).
    /// </summary>
    public BlobStore? Blobs { get; init; }

    /// <summary>Gets the limits of the interpretation. The default is <see cref="ImageLimits.Default"/>.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public ImageLimits Limits
    {
        get => _limits;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _limits = value;
        }
    }

    /// <summary>Gets the sink of the diagnostics (PS1408, PS1409, PS1416 and PS1418), or <see langword="null"/> to discard them.</summary>
    public IDiagnosticsSink? Diagnostics { get; init; }

    /// <summary>Gets which records are drawn when the file has both kinds.</summary>
    public MetafileRecordPreference Preference { get; init; }
}
