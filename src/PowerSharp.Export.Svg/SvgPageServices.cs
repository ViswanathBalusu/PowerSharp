// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Export.Svg.Text;

namespace PowerSharp.Export.Svg;

/// <summary>
/// The writers that the emitters of a document share: the emitter of the page and those of its tiles, masks and shared sub-lists. A command whose writer is
/// absent throws <see cref="NotSupportedException"/>.
/// </summary>
internal sealed class SvgPageServices
{
    /// <summary>Gets the writer of glyph runs, or <see langword="null"/>.</summary>
    public SvgTextWriter? Text { get; init; }

    /// <summary>Gets the callback for the group of a run, or <see langword="null"/> (FR-SVG-086).</summary>
    public Action<SvgShapeGroup>? OnTextSpan { get; init; }
}
