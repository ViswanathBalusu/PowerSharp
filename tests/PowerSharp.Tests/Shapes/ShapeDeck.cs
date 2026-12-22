// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// A presentation with a history and one master, one layout and one slide, for the tests of what shapes declare and inherit (T09.28.01, T09.06.02,
/// T09.06.03, T09.06.05, T14.08.01). A slide has no link to its layout before T07.09.01, so a test of the layout level supplies the chain of a slide
/// placeholder itself (<see cref="Chain"/>); layouts inherit from their master through the model.
/// </summary>
internal sealed class ShapeDeck
{
    private static readonly Guid s_seed = new("3c7a1d52-90be-4c86-9a31-5f2e6d7b8c90");

    public ShapeDeck(bool history = true)
    {
        Presentation = new Presentation(new DeterministicIds(s_seed));
        if (history)
        {
            _ = Presentation.EnableHistory(new HistoryOptions());
        }

        Presentation.EditDiagnostics = new DiagnosticsReporter(Sink);
        Master = new SlideMaster(Presentation);
        Presentation.PageIds.AssignNewId(Master);
        Presentation.Masters.AttachLast(Master);
        Layout = new SlideLayout(Presentation);
        Presentation.PageIds.AssignNewId(Layout);
        Master.Layouts.AttachLast(Layout);
        Slide = new Slide(Presentation);
        Presentation.PageIds.AssignNewId(Slide);
        Presentation.Slides.AttachLast(Slide);
    }

    public Presentation Presentation { get; }

    public CollectingDiagnosticsSink Sink { get; } = new();

    public SlideMaster Master { get; }

    public SlideLayout Layout { get; }

    public Slide Slide { get; }

    /// <summary>Adds a shape to a page.</summary>
    public static T Add<T>(SlideBase page, T shape, PlaceholderType? placeholder = null, DeclaredTransform? transform = null, ShapeGeometry? geometry = null)
        where T : Shape
    {
        shape.Placeholder = placeholder is { } type ? new Placeholder(type) : null;
        shape.DeclaredTransform = transform;
        shape.DeclaredGeometry = geometry;
        page.Shapes.Shapes.Add(shape);
        return shape;
    }

    /// <summary>The placeholder levels of one slide shape, as its chain will find them.</summary>
    public static LevelProvider<Shape, Shape>[] Chain(Shape onSlide, Shape? layout, Shape? master)
    {
        return
        [
            new LevelProvider<Shape, Shape>(SourceLevel.Layout, shape => ReferenceEquals(shape, onSlide) ? layout : null),
            new LevelProvider<Shape, Shape>(SourceLevel.Master, shape => ReferenceEquals(shape, onSlide) ? master : null),
        ];
    }

    public static Point2D At(long x, long y)
    {
        return new Point2D(new Length(x), new Length(y));
    }

    public static Size2D Sized(long width, long height)
    {
        return new Size2D(new Length(width), new Length(height));
    }

    public static Rect2D Box(long x, long y, long width, long height)
    {
        return new Rect2D(At(x, y), Sized(width, height));
    }

    public static Angle Degrees(int degrees)
    {
        return new Angle(degrees * 60_000);
    }

    /// <summary>A transform that declares every component.</summary>
    public static DeclaredTransform Full(long x, long y, long width, long height, int degrees = 0, bool flipH = false, bool flipV = false)
    {
        return new DeclaredTransform(At(x, y), Sized(width, height), Degrees(degrees), flipH, flipV);
    }

    public static ShapeFrame Frame(long x, long y, long width, long height, int degrees = 0, bool flipH = false, bool flipV = false)
    {
        return new ShapeFrame(new Length(x), new Length(y), new Length(width), new Length(height), Degrees(degrees), flipH, flipV);
    }
}
