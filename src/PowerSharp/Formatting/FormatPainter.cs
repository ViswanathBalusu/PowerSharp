// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.Formatting;

/// <summary>The parts of the formatting of a shape that <see cref="ShapeFormat.CopyTo"/> copies.</summary>
/// <remarks>Maps to the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
[Flags]
public enum FormatParts
{
    /// <summary>Nothing.</summary>
    /// <remarks>A value of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    None = 0,

    /// <summary>The declared fill.</summary>
    /// <remarks>A value of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    Fill = 1,

    /// <summary>The declared line.</summary>
    /// <remarks>A value of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    Line = 2,

    /// <summary>The declared effects.</summary>
    /// <remarks>A value of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    Effects = 4,

    /// <summary>The declared 3D scene and shape 3D.</summary>
    /// <remarks>A value of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    ThreeD = 8,

    /// <summary>The shape style reference (<c>p:style</c>).</summary>
    /// <remarks>A value of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    Style = 16,

    /// <summary>Every part.</summary>
    /// <remarks>A value of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    All = Fill | Line | Effects | ThreeD | Style,
}

public sealed partial class ShapeFormat
{
    /// <summary>
    /// Copies declared formatting to another shape, like the format painter of PowerPoint (FR-FMT-224): each selected part of the target becomes what this shape declares, so a part that this shape does not declare
    /// is removed from the target. Theme colors stay references. Pictures are added to the presentation of the target when it is another one.
    /// </summary>
    /// <param name="target">The formatting that receives the parts.</param>
    /// <param name="parts">The parts to copy.</param>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of the fill, line, effect and 3D children of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public void CopyTo(ShapeFormat target, FormatParts parts = FormatParts.All)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (ReferenceEquals(target, this))
        {
            return;
        }

        ImageImporter? images = HomeOf(this) is { } from && HomeOf(target) is { } to && !ReferenceEquals(from, to) ? new ImageImporter(from, to) : null;
        using var batch = ChangeBatch.Begin(target);
        if ((parts & FormatParts.Fill) != 0)
        {
            target.Fill = _fill is null ? null : images?.Map(_fill) ?? _fill;
        }

        if ((parts & FormatParts.Line) != 0)
        {
            target.Line = _line;
        }

        if ((parts & FormatParts.Effects) != 0)
        {
            target.Effects = images is null ? _effects : images.Map(_effects);
        }

        if ((parts & FormatParts.ThreeD) != 0)
        {
            target.Scene3D = _scene3D;
            target.Shape3D = _shape3D;
        }

        if ((parts & FormatParts.Style) != 0 && Parent is Shape source && target.Parent is Shape other)
        {
            CopyStyle(source, other);
        }
    }

    private static Presentation? HomeOf(ShapeFormat format)
    {
        return (format.Parent as Shape)?.FindAncestor<SlideBase>()?.HomePresentation;
    }

    // An equal style stays, so that copying the same look twice changes nothing.
    private static void CopyStyle(Shape source, Shape target)
    {
        var style = ShapeStyleReference.Of(source);
        var current = ShapeStyleReference.Of(target);
        if (style is null ? current is null : current is not null && style.Fill == current.Fill && style.Line == current.Line && style.Effect == current.Effect && style.Font == current.Font)
        {
            return;
        }

        switch (target)
        {
            case AutoShape auto:
                auto.Style = style?.Copy();
                break;
            case Connector connector:
                connector.Style = style?.Copy();
                break;
            case PictureFrame picture:
                picture.Style = style?.Copy();
                break;
        }
    }
}
