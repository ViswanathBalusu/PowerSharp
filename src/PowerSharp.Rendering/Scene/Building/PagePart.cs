// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>What of a slide a page with a part of it shows.</summary>
internal enum PagePartContent
{
    /// <summary>The background and what the slide inherits, without its own shapes.</summary>
    Surroundings,

    /// <summary>A shape.</summary>
    Shape,

    /// <summary>A shape without its text.</summary>
    ShapeWithoutText,

    /// <summary>The text of a shape.</summary>
    Text,
}

/// <summary>A look that a shape has for a moment in place of its own.</summary>
/// <param name="Transform">The matrix, in points, from the local box to the slide.</param>
/// <param name="Size">The size of the local box in points.</param>
internal sealed record ElementLook(Matrix3x2 Transform, SizeF Size)
{
    /// <summary>Gets the geometry, or <see langword="null"/> for that of the shape.</summary>
    internal ShapeGeometry? Geometry { get; init; }

    /// <summary>Gets the fill, line and effects, or <see langword="null"/> for those of the shape.</summary>
    internal EffectiveShapeFormat? Format { get; init; }

    /// <summary>Gets the picture of a picture frame, or <see langword="null"/> for its own.</summary>
    internal PictureFill? Picture { get; init; }
}

/// <summary>A part of a slide that is drawn alone on a page of the size of the slide. Transitions that move shapes are put together from such pages.</summary>
/// <param name="Content">What is drawn.</param>
/// <param name="Shape">The shape; a group is not drawn. It is <see langword="null"/> for the surroundings.</param>
internal sealed record PagePart(PagePartContent Content, Shape? Shape = null)
{
    /// <summary>Gets the look of the shape, or <see langword="null"/> for its own.</summary>
    internal ElementLook? Look { get; init; }

    /// <summary>Gets the state of the text of the shape, or <see langword="null"/> when it is drawn as declared.</summary>
    internal SlideAnimationState? Animation { get; init; }

    /// <summary>Gets a value indicating whether it is reported that the turn of a 3D model is not drawn.</summary>
    internal bool ReportsModelTurn { get; init; }
}
