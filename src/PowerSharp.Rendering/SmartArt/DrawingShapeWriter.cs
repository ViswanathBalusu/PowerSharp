// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.SmartArt.TextFit;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt;

/// <summary>Turns an output shape into a shape of a drawing: place, geometry and the text with its sizes.</summary>
internal static class DrawingShapeWriter
{
    internal static SmartArtDrawingShape Create(OutputShape shape)
    {
        var properties = new SmartArtShapeProperties
        {
            Transform = new DeclaredTransform(
                shape.Bounds.Location,
                shape.Bounds.Size,
                shape.Rotation == default ? null : shape.Rotation,
                shape.FlipHorizontal ? true : null,
                shape.FlipVertical ? true : null),
            Geometry = shape.Geometry,
        };
        if (shape.HidesGeometry)
        {
            properties.Format.Fill = Fill.None;
            properties.Format.Line = new LineProperties(fill: Fill.None);
        }

        else if (shape.Arrowheads is { } ends && (ends.Begin || ends.End))
        {
            properties.Format.Line = new LineProperties { Head = ends.Begin ? new LineEnd(LineEndType.Arrow) : null, Tail = ends.End ? new LineEnd(LineEndType.Arrow) : null };
        }

        PresentationInstance instance = shape.Item.Instance;
        return new SmartArtDrawingShape(instance.Existing?.ModelId ?? FormattableString.Invariant($"{shape.Item.Index}"), shape.Item.Name, properties);
    }
}
