// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Export.Svg.Effects;
using PowerSharp.Export.Svg.Images;
using PowerSharp.Export.Svg.Lint;
using PowerSharp.Export.Svg.Text;
using PowerSharp.Export.Svg.Writer;

namespace PowerSharp.Export.Svg;

/// <summary>
/// The writers that the emitters of a document share: the emitter of the page and those of its tiles, masks and shared sub-lists. A command whose writer is
/// absent throws <see cref="NotSupportedException"/>.
/// </summary>
internal sealed class SvgPageServices
{
    /// <summary>Gets the writer of glyph runs, or <see langword="null"/>.</summary>
    public SvgTextWriter? Text { get; init; }

    /// <summary>Gets the writer of images, or <see langword="null"/>.</summary>
    public SvgImageWriter? Images { get; init; }

    /// <summary>Gets the writer of raster islands, or <see langword="null"/>.</summary>
    public SvgRasterIslandWriter? Islands { get; init; }

    /// <summary>Gets the router of layer effects, or <see langword="null"/>.</summary>
    public SvgEffectRouter? Effects { get; init; }

    /// <summary>Gets the resolution at which EMF and WMF pictures are rendered, or <see langword="null"/> to write them as vectors (FR-SVG-056).</summary>
    public float? MetafileDpi { get; init; }

    /// <summary>Gets the callback for the group of a run, or <see langword="null"/> (FR-SVG-086).</summary>
    public Action<SvgShapeGroup>? OnTextSpan { get; init; }

    /// <summary>Gets the parts of the page that are groups of their own, or <see langword="null"/> (FR-WEB-161).</summary>
    public SvgLayerPlan? Layers { get; init; }

    /// <summary>Gets what notes the effects that are no filters, or <see langword="null"/>.</summary>
    public SvgWriteLog? Log { get; init; }
}
