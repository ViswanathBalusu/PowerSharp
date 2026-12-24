// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Diffing;
using PowerSharp.Formats;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.Rendering.Vision;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Tests.VisualDiff;

/// <summary>A deck and its copy with an edit, for the tests of the visual diff. A character of 20 pt is 10 pt wide and a line 24 pt high.</summary>
internal sealed class DiffPair : IDisposable
{
    private readonly FitTestDeck _deck = new();

    /// <param name="arrange">What the slide has before.</param>
    /// <param name="edit">What is done to the copy.</param>
    /// <param name="fonts">The fonts, or <see langword="null"/> for the one of <see cref="FitTestDeck"/>, whose characters have no outlines.</param>
    public DiffPair(Action<FitTestDeck> arrange, Action<Presentation> edit, IFontProvider? fonts = null)
    {
        Fonts = fonts ?? _deck.Fonts;
        arrange(_deck);
        using var stream = new MemoryStream();
        Before.Save(stream, DocumentFormat.Pptx);
        After = Presentation.Load(stream.ToArray());
        edit(After);
        Diff = Presentation.Diff(Before, After);
    }

    public Presentation Before => _deck.Presentation;

    public Presentation After { get; }

    public IFontProvider Fonts { get; }

    public DeckDiff Diff { get; }

    /// <summary>Builds the page of a slide and finds its regions.</summary>
    public IReadOnlyList<ChangedRegion> Regions(bool isAfter, int slide = 0)
    {
        Presentation deck = isAfter ? After : Before;
        using var session = RenderSession.Create(deck, null, Fonts);
        ScenePage page = session.BuildPage(SlidePages.Find(deck.Slides[slide]).Page);
        return ChangedRegions.Find(page, deck, DiffSlideGroup.Of(Diff).Slides[0].Changes, isAfter, Fonts, CancellationToken.None);
    }

    public VisionImage[] Render(VisionRenderOptions? options = null)
    {
        return [.. VisualDiffRenderer.Render(Diff, Before, After, options ?? new VisionRenderOptions(), Fonts, Fonts, CancellationToken.None)];
    }

    public static AutoShape AddBox(Slide slide, double x, double y, double width, double height, byte red = 0x30, byte green = 0x90, byte blue = 0xD0)
    {
        AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, FitTestDeck.Bounds(x, y, width, height));
        shape.Format.Fill = PowerSharp.Formatting.Fill.Solid(PowerSharp.Primitives.Colors.ColorSpec.FromSrgb(red, green, blue));
        shape.Format.Line = new PowerSharp.Formatting.LineProperties(fill: PowerSharp.Formatting.Fill.None);
        return shape;
    }

    public static void Move(Shape shape, double x, double y)
    {
        shape.Transform = shape.Transform! with { Offset = FitTestDeck.Bounds(x, y, 0, 0).Location };
    }

    public void Dispose()
    {
        After.Dispose();
        _deck.Dispose();
    }
}
