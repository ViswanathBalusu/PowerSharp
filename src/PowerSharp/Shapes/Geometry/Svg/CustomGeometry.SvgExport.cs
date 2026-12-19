// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;

namespace PowerSharp.Shapes.Geometry;

// The export of custom geometry as SVG path data (spec 09 section 3.5, FR-SHP-166); the writing is in SvgPathWriter.
public sealed partial record CustomGeometry
{
    /// <summary>
    /// Evaluates the geometry for a shape size and writes its paths as SVG path data, in the unit and precision of the options (FR-SHP-166).
    /// See <see cref="SvgPathWriter"/> for the format.
    /// </summary>
    /// <param name="width">The width of the shape.</param>
    /// <param name="height">The height of the shape.</param>
    /// <param name="options">The unit and precision, or <see langword="null"/> for points with three fractional digits.</param>
    /// <returns>The path data; empty when the geometry has no segment.</returns>
    public string ToSvgPathData(Length width, Length height, SvgPathExportOptions? options = null)
    {
        return SvgPathWriter.ToSvgPathData(this, width, height, options);
    }
}
