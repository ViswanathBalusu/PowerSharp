// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Themes;

namespace PowerSharp.Pictures;

// The style reference of a picture (spec 08 section 3.3, T08.03.01).
public partial class PictureFrame
{
    private ShapeStyleReference? _style;

    /// <summary>Gets or sets the style of the picture (<c>p:style</c>), or <see langword="null"/> when it has none.</summary>
    /// <exception cref="System.InvalidOperationException">The style belongs to another shape.</exception>
    public ShapeStyleReference? Style
    {
        get => _style;
        set => SetChild(ref _style, value);
    }

    /// <summary>Moves what a picture has besides its non-visual properties, its transform and its geometry from a frame that this one takes the place of during a load.</summary>
    /// <param name="staging">The frame that was read; it is not used afterwards.</param>
    internal void TakeOver(PictureFrame staging)
    {
        ArgumentNullException.ThrowIfNull(staging);
        _fill = staging._fill;
        _preferRelativeResize = staging._preferRelativeResize;
        _frameExtent = staging._frameExtent;
        if (staging._format is { } format)
        {
            staging._format = null;
            format.Detach();
            format.AttachTo(this);
            _format = format;
        }

        ShapeStyleReference? style = staging._style;
        staging.Style = null;
        Style = style;
    }
}
