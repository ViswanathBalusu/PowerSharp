// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Themes;

namespace PowerSharp.Shapes;

// The style reference of a shape (spec 09 section 3.4, spec 08 section 3.3, T08.03.01).
public sealed partial class AutoShape
{
    private ShapeStyleReference? _style;

    /// <summary>Gets or sets the style of the shape (<c>p:style</c>), or <see langword="null"/> when it has none.</summary>
    /// <exception cref="System.InvalidOperationException">The style belongs to another shape.</exception>
    public ShapeStyleReference? Style
    {
        get => _style;
        set => SetChild(ref _style, value);
    }
}

/// <content>The style reference.</content>
public sealed partial class Connector
{
    private ShapeStyleReference? _style;

    /// <summary>Gets or sets the style of the connector (<c>p:style</c>), or <see langword="null"/> when it has none.</summary>
    /// <exception cref="System.InvalidOperationException">The style belongs to another shape.</exception>
    public ShapeStyleReference? Style
    {
        get => _style;
        set => SetChild(ref _style, value);
    }
}
