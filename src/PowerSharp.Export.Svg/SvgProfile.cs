// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Export.Svg;

/// <summary>The SVG dialect that the exporter writes (spec 29 section 3.3, FR-SVG-010).</summary>
public enum SvgProfile
{
    /// <summary>
    /// SVG 1.1 (Second Edition): the root carries <c>version="1.1"</c> and <c>xmlns:xlink</c>, references are written as <c>xlink:href</c>
    /// and the document language as <c>xml:lang</c>. This is the default, because consumers of SVG 1.1 far outnumber those of SVG 2.
    /// </summary>
    Svg11,

    /// <summary>
    /// SVG 2: no <c>version</c> attribute, no XLink namespace, references are written as <c>href</c> and the document language as <c>lang</c>.
    /// </summary>
    Svg2,
}
