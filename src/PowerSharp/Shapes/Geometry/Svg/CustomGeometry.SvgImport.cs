// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Shapes.Geometry;

// The import of SVG path data as custom geometry (spec 09 section 3.5, FR-SHP-165); the reading is in SvgPathParser and the conversion in SvgToCustomGeometry.
public sealed partial record CustomGeometry
{
    /// <summary>
    /// Imports SVG path data (the <c>d</c> attribute of a <c>path</c> element) as custom geometry: every command, absolute and relative, with implicit
    /// repetition; elliptical arcs converted to cubic Béziers by SVG 1.1 Appendix F.6; and the coordinates scaled from the <c>viewBox</c> of the options to
    /// the shape size, in a path whose <c>w</c> and <c>h</c> are that size, so that the geometry follows a resize (FR-SHP-165). See
    /// <see cref="SvgImportOptions"/> for the scaling and <see cref="SvgPathWriter"/> for the opposite direction.
    /// </summary>
    /// <param name="pathData">The path data. Over 1 MiB, or with more than 100,000 commands, it is refused (FR-SHP-306).</param>
    /// <param name="options">The view box, the shape size and the unit, or <see langword="null"/> for <see cref="SvgImportOptions.Default"/>.</param>
    /// <param name="diagnostics">The reporter that receives the diagnostic of a failure, or <see langword="null"/>.</param>
    /// <returns>The geometry: one path with all the subpaths of the data; no path for empty data.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pathData"/> is <see langword="null"/>.</exception>
    /// <exception cref="SvgPathException">The data is not valid path data, is over a limit, or has a coordinate beyond what the geometry holds after scaling (<c>PSA0916</c>, with the character offset).</exception>
    /// <exception cref="ArgumentException">The shape size that follows from the options is more than 2^40 EMU, or the view box of the options is the default value.</exception>
    public static CustomGeometry FromSvgPathData(string pathData, SvgImportOptions? options = null, DiagnosticsReporter? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(pathData);
        SvgPath path = SvgPathParser.Parse(pathData, diagnostics);
        return SvgToCustomGeometry.Convert(path, options ?? SvgImportOptions.Default, pathData, diagnostics);
    }
}
