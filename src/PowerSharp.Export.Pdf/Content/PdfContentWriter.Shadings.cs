// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Paths;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Content;

// Fills painted with a shading (T27.06.02, spec 27 FR-PDF-110, FR-PDF-111, section 6.5 step 1; ISO 32000-2 section 8.7.4.2): the fill path
// becomes the clip, the paint transform maps the shading space to the space of the fill, and sh paints the shading over the clip. Everything
// sits in a q and Q of its own, so neither the clip nor the transform outlives the fill.
internal sealed partial class PdfContentWriter
{
    /// <summary>
    /// Fills a path with a shading: <c>q path W n cm /Shn sh Q</c> (spec 27 section 6.5 step 1). The <c>cm</c> is the paint transform, from the
    /// space of the shading's <c>/Coords</c> to the current user space, and is left out when it is the identity. The fill opacity in effect is
    /// set back to 1 inside the <c>q</c> when the writer applies opacities, because the color of a shading is opaque. An empty path draws
    /// nothing, and so does a transform that cannot be inverted once it is rounded to 1/10,000 (FR-DLS-037).
    /// </summary>
    /// <param name="path">The path in the current user space.</param>
    /// <param name="fillRule">The fill rule, which becomes the clip rule.</param>
    /// <param name="transform">The paint transform, from the space of the shading to the current user space.</param>
    /// <param name="shading">The resource name of the shading, such as <c>Sh1</c>, which the caller listed in the resources.</param>
    /// <returns><see langword="false"/>, with nothing written, when the <c>q</c> would exceed the depth limit.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="shading"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="shading"/> is not a valid PDF name.</exception>
    public bool TryFillPathWithShading(Path path, FillRule fillRule, Matrix3x2 transform, string shading)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(shading);
        Span<byte> name = stackalloc byte[PdfName.MaxLength];
        name = name[..PdfName.Encode(shading, name)];
        if (path.IsEmpty)
        {
            return true;
        }

        var matrix = PdfMatrix.From(transform);
        Span<long> units = stackalloc long[6];
        QuantizeMatrix(matrix, units);
        if (((Int128)units[0] * units[3]) - ((Int128)units[1] * units[2]) == 0)
        {
            return true;
        }

        if (!TrySaveState())
        {
            return false;
        }

        EnsureOpaque(stroke: false);
        EmitClip(path, fillRule);
        if (!IsIdentity(units))
        {
            EmitConcatenate(matrix, units);
        }

        EmitName(name);
        EmitOperator("sh"u8);
        RestoreState();
        return true;
    }
}
