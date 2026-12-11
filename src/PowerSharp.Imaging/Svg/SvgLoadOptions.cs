// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Imaging.Svg;

/// <summary>
/// The options of <see cref="SvgDocument.Load(System.ReadOnlySpan{byte}, SvgLoadOptions, System.Threading.CancellationToken)"/> (spec 14
/// section 3.5, FR-IMG-500, IR-IMG-005). A value that is out of range is rejected when it is set, so an instance is always valid.
/// </summary>
/// <remarks>
/// Loading never reaches outside the bytes it is given: there is no resolver here, because external references are only followed when
/// an SVG is interpreted (<c>SvgInterpretOptions.Resolver</c>), and never by the XML parser.
/// </remarks>
public sealed record SvgLoadOptions
{
    private readonly ImageLimits _limits = ImageLimits.Default;

    /// <summary>
    /// Gets the limits of the load: <see cref="ImageLimits.MaxSvgElements"/>, <see cref="ImageLimits.MaxSvgDepth"/> and
    /// <see cref="ImageLimits.MaxEntityCharacters"/>, with <see cref="ImageLimits.Action"/> deciding whether an SVG above one of them
    /// is cut down (the default) or refused. The default is <see cref="ImageLimits.Default"/>.
    /// </summary>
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

    /// <summary>Gets the sink that receives the diagnostics of the load (PS1402, PS1410, PS1416 and the limit diagnostics), or <see langword="null"/> to discard them.</summary>
    public IDiagnosticsSink? Diagnostics { get; init; }
}
