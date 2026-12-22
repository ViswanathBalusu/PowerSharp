// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Export.Svg.Tests;

/// <summary>Decks whose slides hold only filled shapes, which this version can write.</summary>
internal static class ExportDecks
{
    /// <summary>Creates a deck in which slide i (1-based) holds i rectangles.</summary>
    public static Presentation Shapes(int slides)
    {
        var presentation = Presentation.Create();
        for (int i = 0; i < slides; i++)
        {
            Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
            foreach (Shape placeholder in System.Linq.Enumerable.ToArray(slide.Shapes.Shapes))
            {
                _ = slide.Shapes.Shapes.Remove(placeholder);
            }

            for (int j = 0; j <= i; j++)
            {
                _ = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, Box(20 + (30 * j), 30 + (10 * i), 25, 40));
            }
        }

        return presentation;
    }

    public static Rect2D Box(double x, double y, double width, double height)
    {
        return new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(width), Length.FromPoints(height));
    }
}
