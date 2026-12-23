// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Preservation;

namespace PowerSharp.Formatting;

/// <summary>The children of <c>p:spPr</c> or <c>p:grpSpPr</c> that the read of a file took, beside the geometry.</summary>
/// <remarks>Maps to the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
[Flags]
internal enum ShapeFormatParts
{
    /// <summary>None.</summary>
    /// <remarks>A value of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    None = 0,

    /// <summary>The <c>a:xfrm</c> of a <c>p:grpSpPr</c>; that of a <c>p:spPr</c> belongs to the reader of the geometry and is not counted here.</summary>
    /// <remarks>A value of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    Transform = 1,

    /// <summary>The fill, a child of <c>EG_FillProperties</c>.</summary>
    /// <remarks>A value of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    Fill = 2,

    /// <summary>The line, <c>a:ln</c>.</summary>
    /// <remarks>A value of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    Line = 4,

    /// <summary>The effects, a child of <c>EG_EffectProperties</c>.</summary>
    /// <remarks>A value of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    Effects = 8,

    /// <summary>The scene, <c>a:scene3d</c>.</summary>
    /// <remarks>A value of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    Scene3D = 16,

    /// <summary>The 3D of the shape, <c>a:sp3d</c>.</summary>
    /// <remarks>A value of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    Shape3D = 32,

    /// <summary>The extension list, <c>a:extLst</c>.</summary>
    /// <remarks>A value of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    Extensions = 64,
}

/// <summary>
/// What the read of <c>p:spPr</c> or <c>p:grpSpPr</c> keeps beside the formatting records of a <see cref="ShapeFormat"/> or <see cref="GroupFormat"/>, which the writer gives back (spec 10 SR-FMT-111): the details
/// of the fill, the line, the effect list, the scene and the shape 3D, which children the file had, and the order of its extension list. The object is immutable; the formatting holds it in a field that a transaction
/// restores with the records.
/// </summary>
/// <remarks>Maps to the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
internal sealed record ShapeFormatReadDetails
{
    /// <summary>Gets the details of formatting that was not read.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public static ShapeFormatReadDetails Empty { get; } = new();

    /// <summary>Gets the children that the file had. The anchors of the preserved children count them.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public ShapeFormatParts Parts { get; init; }

    /// <summary>Gets what the fill records cannot hold of the fill, or <see langword="null"/>.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public FillReadDetails? Fill { get; init; }

    /// <summary>Gets what the line records cannot hold of <c>a:ln</c>, or <see langword="null"/>.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public LineReadDetails? Line { get; init; }

    /// <summary>Gets what the effect records cannot hold of <c>a:effectLst</c>, or <see langword="null"/>; an <see cref="EffectDag"/> holds its own text.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public EffectListReadDetails? Effects { get; init; }

    /// <summary>
    /// Gets the <c>a:effectDag</c> as read when it has branches of markup compatibility that its tree does not show, or <see langword="null"/>. It stays when the effects are replaced, so that the writer can tell that
    /// the branches are lost.
    /// </summary>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public EffectDagSource? EffectGraph { get; init; }

    /// <summary>Gets what the records cannot hold of <c>a:scene3d</c>, or <see langword="null"/>.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public ThreeDReadDetails? Scene3D { get; init; }

    /// <summary>Gets what the records cannot hold of <c>a:sp3d</c>, or <see langword="null"/>.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public ThreeDReadDetails? Shape3D { get; init; }

    /// <summary>Gets the order of <c>a:extLst</c> as read, or <see langword="null"/>.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public ExtensionListLayout? Extensions { get; init; }

    /// <summary>Gets the number of children that the file had.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public int Count => BitOperations.PopCount((uint)Parts);

    /// <summary>Tells whether the file had a child.</summary>
    /// <param name="part">The child.</param>
    /// <returns><see langword="true"/> when the read took it.</returns>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public bool Has(ShapeFormatParts part)
    {
        return (Parts & part) != 0;
    }

    /// <summary>Gives the details for another fill: those of the fill stay while the fill keeps its kind, so that an edit of a picture fill keeps the extensions of its blip.</summary>
    /// <param name="current">The fill that is replaced.</param>
    /// <param name="value">The new fill.</param>
    /// <returns>The details.</returns>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public ShapeFormatReadDetails ForFill(Fill? current, Fill? value)
    {
        return Fill is null || (value is not null && value.GetType() == current?.GetType()) ? this : this with { Fill = null };
    }

    /// <summary>Gives the details for another line: the extensions and the unknown content of <c>a:ln</c> stay as long as there is a line.</summary>
    /// <param name="value">The new line.</param>
    /// <returns>The details.</returns>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public ShapeFormatReadDetails ForLine(LineProperties? value)
    {
        return Line is null || value is not null ? this : this with { Line = null };
    }

    /// <summary>Gives the details for other effects: those of the effect list stay as long as there is a list.</summary>
    /// <param name="value">The new effects.</param>
    /// <returns>The details.</returns>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public ShapeFormatReadDetails ForEffects(EffectProperties? value)
    {
        return Effects is null || value is EffectList ? this : this with { Effects = null };
    }

    /// <summary>Gives the details for another scene: those of <c>a:scene3d</c> stay as long as there is a scene.</summary>
    /// <param name="value">The new scene.</param>
    /// <returns>The details.</returns>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public ShapeFormatReadDetails ForScene3D(Scene3D? value)
    {
        return Scene3D is null || value is not null ? this : this with { Scene3D = null };
    }

    /// <summary>Gives the details for another shape 3D: those of <c>a:sp3d</c> stay as long as there is one.</summary>
    /// <param name="value">The new shape 3D.</param>
    /// <returns>The details.</returns>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public ShapeFormatReadDetails ForShape3D(Shape3D? value)
    {
        return Shape3D is null || value is not null ? this : this with { Shape3D = null };
    }
}
