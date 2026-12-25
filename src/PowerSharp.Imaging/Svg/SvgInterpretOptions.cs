// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Imaging.Svg;

/// <summary>The options of <see cref="SvgDocument.Interpret"/> (spec 14 section 3.5).</summary>
public sealed record SvgInterpretOptions
{
    private readonly ImageLimits _limits = ImageLimits.Default;

    /// <summary>Gets the fonts of text, or <see langword="null"/>: text is then not drawn.</summary>
    public IFontProvider? Fonts { get; init; }

    /// <summary>Gets the languages that <c>systemLanguage</c> is tested against (FR-IMG-519), or <see langword="null"/> for English.</summary>
    public IReadOnlyList<string>? SystemLanguages { get; init; }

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

    /// <summary>Gets the sink of the diagnostics (PS1410, PS1411, PS1412 and PS1416), or <see langword="null"/> to discard them.</summary>
    public IDiagnosticsSink? Diagnostics { get; init; }
}
