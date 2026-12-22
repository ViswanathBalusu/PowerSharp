// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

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
}
