// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Rendering.Tests.Visual.SmartArt;

/// <summary>A diagram and the shapes it is converted to look the same (T18.28.03, TR-SMA-018). The picture of the diagram is the reference, so the test needs none of PowerPoint.</summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-SMA-018")]
public sealed class ConvertToShapesVisualTests
{
    private const double LeastSsim = 0.99;

    /// <summary>Every layout that the library has a definition of; one that is added later is tested too.</summary>
    public static IEnumerable<SmartArtLayout> Layouts => SmartArtLibrary.BuiltIn.Layouts.Where(static info => info.IsAvailable).Select(static info => info.Layout);

    [TestMethod]
    [DynamicData(nameof(Layouts))]
    [Timeout(TestTimeouts.Slow)]
    public void ShapesOfAFreshDrawing_LookLikeTheDiagram(SmartArtLayout layout)
    {
        using Presentation deck = Deck(layout, SmartArtColorStyle.ColorfulAccentColors, SmartArtQuickStyle.IntenseEffect);
        SmartArtFrame frame = Frame(deck);
        RenderedDiagram.Refresh(deck, frame);

        AssertSame(deck, frame, service: null, layout.ToString());
    }

    // Without a drawing the diagram is laid out for the picture, and once more for the shapes.
    [TestMethod]
    [DynamicData(nameof(Layouts))]
    [Timeout(TestTimeouts.Slow)]
    public void ShapesOfAnEditedDiagram_LookLikeTheDiagram(SmartArtLayout layout)
    {
        using Presentation deck = Deck(layout, SmartArtColorStyle.ColoredFillAccent1, SmartArtQuickStyle.SimpleFill);
        SmartArtFrame frame = Frame(deck);
        frame.Diagram.Nodes[0].SetText("Edited after the drawing");

        AssertSame(deck, frame, RenderedDiagram.Service, layout + "-edited");
    }

    private static void AssertSame(Presentation deck, SmartArtFrame frame, ISmartArtLayoutService? service, string name)
    {
        RgbaImage diagram = RenderedDiagram.Render(deck);
        _ = frame.ConvertToShapes(service);
        RgbaImage shapes = RenderedDiagram.Render(deck);

        // A slide on which nothing was drawn would pass every comparison.
        byte[] first = [.. diagram.Pixels.AsSpan(0, 4)];
        int drawn = Enumerable.Range(0, diagram.Pixels.Length / 4).Count(i => !diagram.Pixels.AsSpan(4 * i, 4).SequenceEqual(first));
        Assert.IsGreaterThan(diagram.Pixels.Length / 4 / 20, drawn, "The diagram was not drawn.");

        double ssim = Ssim.Compute(diagram, shapes);
        Assert.IsGreaterThanOrEqualTo(LeastSsim, ssim, name);
    }

    private static SmartArtFrame Frame(Presentation deck)
    {
        return deck.Slides[0].Shapes.Shapes.OfType<SmartArtFrame>().Single();
    }

    // The diagram fills the slide, so that empty space does not hide a difference.
    private static Presentation Deck(SmartArtLayout layout, SmartArtColorStyle colors, SmartArtQuickStyle style)
    {
        var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[0]);
        slide.Shapes.Shapes.Clear();
        var bounds = new Rect2D(Length.Zero, Length.Zero, deck.SlideSize.Width, deck.SlideSize.Height);
        _ = slide.Shapes.Shapes.AddSmartArt(bounds, layout, new SmartArtCreateOptions
        {
            Nodes = [new("Plan", [new("Gather what is known"), new("Ask the people who use it")]), new("Build it in small steps", [new("One at a time")]), new("Ship"), new("Learn")],
            ColorStyle = colors,
            QuickStyle = style,
        });
        return deck;
    }
}

/// <summary>Draws the first slide of a deck with the fonts of the tests.</summary>
internal static class RenderedDiagram
{
    /// <summary>Gets the layout service with the fonts of the tests.</summary>
    public static ISmartArtLayoutService Service => RenderingLayoutServices.Create(TestFonts.Provider).SmartArt!;

    /// <summary>Draws a diagram anew.</summary>
    public static void Refresh(Presentation deck, SmartArtFrame frame)
    {
        Assert.AreSame(deck, frame.Presentation);
        frame.Diagram.RefreshDrawing(Service);
        Assert.AreEqual(SmartArtDrawingState.Fresh, frame.Diagram.DrawingState);
    }

    /// <summary>Draws the slide.</summary>
    public static RgbaImage Render(Presentation deck)
    {
        using RenderedImage image = deck.Slides[0].RenderToImage(new RasterOptions { Width = 960, Backend = RasterBackendKind.Managed }, new RenderOptions { Fonts = TestFonts.Options });
        return ManagedRasterVisualRenderer.Copy(image.Pixels);
    }
}
