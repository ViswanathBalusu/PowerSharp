// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Conversion.Tests.Traversal;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;

namespace PowerSharp.Conversion.Tests.Queries;

/// <summary>Builds pages for the query and reading-order tests through the public shape operations.</summary>
internal static class QueryDeck
{
    internal static Slide AddSlide(Presentation presentation)
    {
        return presentation.Slides.Add(presentation.Masters[0].Layouts[presentation.Masters[0].Layouts.Count - 1]);
    }

    /// <summary>A presentation of one slide on the last layout (blank) of the default master, without shapes.</summary>
    internal static (Presentation Presentation, Slide Slide) Blank()
    {
        var presentation = Presentation.Create();
        while (presentation.Slides.Count > 0)
        {
            TraversalDeck.Remove(presentation.Slides, presentation.Slides[0]);
        }

        Slide slide = AddSlide(presentation);
        while (slide.Shapes.Shapes.Count > 0)
        {
            TraversalDeck.Remove(slide.Shapes.Shapes, slide.Shapes.Shapes[0]);
        }

        return (presentation, slide);
    }

    internal static Rect2D Rect(long x, long y, long width, long height)
    {
        return new Rect2D(new Length(x), new Length(y), new Length(width), new Length(height));
    }

    internal static AutoShape Text(ShapeCollection into, string text, long x, long y, long width = 1_000_000, long height = 500_000)
    {
        return into.AddTextBox(Rect(x, y, width, height), text);
    }

    internal static AutoShape Text(SlideBase page, string text, long x, long y, long width = 1_000_000, long height = 500_000)
    {
        return Text(page.Shapes.Shapes, text, x, y, width, height);
    }

    internal static Table AddTable(SlideBase page, int rows, int columns)
    {
        Length[] widths = [.. Enumerable.Repeat(new Length(1_000_000), columns)];
        Length[] heights = [.. Enumerable.Repeat(new Length(400_000), rows)];
        var table = (Table)Activator.CreateInstance(
            typeof(Table), BindingFlags.Instance | BindingFlags.NonPublic, binder: null, [widths, heights], culture: null)!;
        page.Shapes.Shapes.Add(table);
        return table;
    }
}
