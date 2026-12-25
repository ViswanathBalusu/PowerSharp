// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt;

/// <summary>Conversion to shapes: the place of the text, relationships and the parts of the package (T18.22.06).</summary>
[TestClass]
public sealed class ConvertDetailsTests
{
    [TestMethod]
    [Requirement("FR-SMA-222")]
    public void TextRectangleInsideTheShape_GivesInsets()
    {
        // A rectangle of 200 x 100 pt whose text rectangle leaves 10, 20, 30 and 40 pt free, and the insets of the body besides.
        AutoShape shape = Convert(Box(0, 0, 200, 100), Box(10, 20, 160, 40)).Single();

        TextBodyProperties properties = shape.TextBody!.Properties;
        Assert.AreEqual((11d, 21d, 31d, 41d), (Points(properties.InsetLeft), Points(properties.InsetTop), Points(properties.InsetRight), Points(properties.InsetBottom)));
    }

    [TestMethod]
    [Requirement("FR-SMA-222")]
    public void TextRectangleOfTheGeometry_KeepsTheInsets()
    {
        using var deck = new SmartArtTestDeck();
        Length? inset = deck.Draw().Shapes[0].Text!.Properties.InsetLeft;

        var shape = (AutoShape)deck.Frame.ConvertToShapes(deck.Service).Shapes[0];

        Assert.AreEqual(inset, shape.TextBody!.Properties.InsetLeft);
    }

    [TestMethod]
    [Requirement("FR-SMA-222")]
    [DataRow(-5d, 0d, 0d, false, 0d, DisplayName = "outside")]
    [DataRow(10d, 0d, 30d, false, 30d, DisplayName = "turned shape")]
    [DataRow(10d, 15d, 0d, false, 15d, DisplayName = "turned text")]
    [DataRow(10d, 0d, 0d, true, 0d, DisplayName = "flipped shape")]
    public void OtherTextRectangle_GivesATextBox(double x, double textRotation, double rotation, bool flip, double expected)
    {
        DeclaredTransform place = Box(0, 0, 200, 100) with { Rotation = Angle.FromDegrees(rotation), FlipVertical = flip };

        AutoShape[] shapes = Convert(place, Box(x, 20, 160, 40) with { Rotation = Angle.FromDegrees(textRotation) });

        Assert.HasCount(2, shapes);
        Assert.IsNull(shapes[0].TextBody);
        Assert.AreEqual((true, "Text"), (shapes[1].IsTextBox, shapes[1].TextBody!.GetPlainText()));
        Assert.AreEqual(Box(x, 20, 160, 40).Offset, shapes[1].DeclaredTransform!.Offset);
        Assert.AreEqual(expected, shapes[1].DeclaredTransform!.Rotation!.Value.Degrees, 0.001);
        Assert.AreEqual(Fill.None, shapes[1].Format.Fill);
    }

    [TestMethod]
    [Requirement("FR-SMA-220")]
    public void BackgroundAndOutline_BecomeTheShapeBehindTheOthers()
    {
        using var deck = new SmartArtTestDeck();
        deck.Diagram.Background.Fill = new SolidFill(ColorSpec.FromSrgb(1, 2, 3));

        GroupShape group = deck.Frame.ConvertToShapes(deck.Service);

        var background = (AutoShape)group.Shapes[0];
        Assert.HasCount(6, group.Shapes);
        Assert.AreEqual(new SolidFill(ColorSpec.FromSrgb(1, 2, 3)), background.Format.Fill);
        Assert.AreEqual(new Size2D(Length.FromPoints(480), Length.FromPoints(320)), background.DeclaredTransform!.Extent);
    }

    [TestMethod]
    [Requirement("FR-SMA-224")]
    public void Relationships_MoveToThePage_AndTheDiagramPartsGo()
    {
        using var deck = new SmartArtTestDeck();
        PresentationImage image = deck.Presentation.Images.Add(Png);
        deck.Diagram.Nodes[0].Format.Primary.Fill = new PictureFill(new Blip(image.Reference));
        ((Run)deck.Diagram.Nodes[1].Text.Paragraphs[0].Items[0]).Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.com/");
        using Presentation loaded = deck.Save().Load();
        var frame = (SmartArtFrame)loaded.Slides[0].Shapes.Shapes[0];

        _ = frame.ConvertToShapes();
        SmartArtTestDeck.Saved saved = SmartArtTestDeck.Save(loaded, service: null);

        Assert.IsEmpty(saved.Parts);
        Assert.AreEqual(string.Empty, saved.Codes);
        string relationships = saved.Xml("ppt/slides/_rels/slide1.xml.rels").ToString();
        Assert.Contains("https://example.com/", relationships);
        Assert.Contains("../media/", relationships);
        Assert.DoesNotContain("diagram", relationships);
        using Presentation reloaded = saved.Load();
        var group = (GroupShape)reloaded.Slides[0].Shapes.Shapes[0];
        Assert.IsInstanceOfType<PictureFill>(((AutoShape)group.Shapes[0]).Format.Fill);
        Assert.AreEqual(Hyperlink.ToUrl("https://example.com/"), ((Run)((AutoShape)group.Shapes[2]).TextBody!.Paragraphs[0].Items[0]).Properties.ClickHyperlink);
    }

    [TestMethod]
    [Requirement("FR-SMA-224")]
    public void UnsavedConversion_WritesNoDiagramPart()
    {
        using var deck = new SmartArtTestDeck();
        _ = deck.Frame.ConvertToShapes(deck.Service);

        SmartArtTestDeck.Saved saved = deck.Save(withService: false);

        Assert.IsEmpty(saved.Parts);
        Assert.AreEqual(string.Empty, saved.Codes);
    }

    private static byte[] Png =>
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R', 0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, (byte)'I', (byte)'E', (byte)'N', (byte)'D', 0, 0, 0, 0,
    ];

    // The shapes of a drawing with one shape, whose insets are 1 pt.
    private static AutoShape[] Convert(DeclaredTransform place, DeclaredTransform textPlace)
    {
        using var deck = new SmartArtTestDeck();
        SmartArtDrawingShape drawn = deck.Draw().Shapes[0];
        TextBody text = drawn.Text!.Clone();
        text.SetText("Text");
        text.Properties.InsetLeft = text.Properties.InsetTop = text.Properties.InsetRight = text.Properties.InsetBottom = Length.FromPoints(1);
        var properties = new SmartArtShapeProperties { Transform = place, Geometry = PresetGeometry.Create(PresetShape.Rectangle) };
        deck.Diagram.LoadLater(() => new SmartArtDrawing([new SmartArtDrawingShape(drawn.ModelId, string.Empty, properties, null, text, textPlace)]));
        return [.. deck.Frame.ConvertToShapes().Shapes.Cast<AutoShape>()];
    }

    private static DeclaredTransform Box(double x, double y, double width, double height)
    {
        Rect2D bounds = Text.FitTestDeck.Bounds(x, y, width, height);
        return new DeclaredTransform(bounds.Location, bounds.Size, null, null, null);
    }

    private static double Points(Length? length)
    {
        return length!.Value.Emu / 12_700d;
    }
}
