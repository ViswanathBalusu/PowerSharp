// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Deck;
using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Visual;
using static PowerSharp.Rendering.Tests.Visual.Drawing;

namespace PowerSharp.Rendering.Tests.Visual.Reflow;

/// <summary>Six decks that are laid out anew from 4:3 to 16:9 and back, against committed pictures of both (T40.18.05).</summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-ENH-016")]
[Requirement("FR-ENH-121")]
[Requirement("RR-ENH-002")]
public sealed class ReflowVisualTests
{
    private static readonly SlideSize s_wide = SlideSize.FromPreset(SlideSizePreset.Widescreen);
    private static readonly SlideSize s_narrow = SlideSize.FromPreset(SlideSizePreset.Screen4x3);
    private static readonly VisualSettings s_settings = new(800, 96, "color");

    private static readonly Dictionary<string, Action<Presentation>> s_decks = new(StringComparer.Ordinal)
    {
        // Long text, whose lines break at other places on each of the slides.
        ["bullets"] = static deck =>
        {
            Slide slide = Add(deck, "Title and Content", "What we learned from the first quarter of the year");
            Fill(slide, 1, string.Join('\n', Enumerable.Range(1, 8).Select(static number => $"Point {number} says something that takes more than one line of the box on a narrow slide, but not much more")));
        },
        ["two-columns"] = static deck =>
        {
            Slide slide = Add(deck, "Two Content", "Before and after");
            Fill(slide, 1, "The old way\nSlow\nBy hand");
            Fill(slide, 2, "The new way\nFast\nWithout anybody");
        },
        ["diagram"] = static deck =>
        {
            Slide slide = Add(deck, "Title Only", "How a request travels");
            string[] names = ["Browser", "Server", "Store"];
            var boxes = new AutoShape[3];
            for (int i = 0; i < 3; i++)
            {
                boxes[i] = Box(slide, PresetShape.RoundRectangle, 50 + (i * 225), 230, 150, 80, names[i], i == 1 ? Orange : Blue);
            }

            for (int i = 0; i < 2; i++)
            {
                Connector line = slide.Shapes.Shapes.AddConnector(ConnectorRouting.Straight, ConnectorEndpoint.To(boxes[i], 3), ConnectorEndpoint.To(boxes[i + 1], 1));
                line.Format.Line = Line(3) with { Tail = new LineEnd(LineEndType.Triangle) };
            }

            _ = Box(slide, PresetShape.WedgeRectangleCallout, 260, 380, 200, 70, "Only this part is ours", Green);
        },

        // Marks in the corners keep their distance to the edges, and a band from edge to edge stays one.
        ["edges"] = static deck =>
        {
            Slide slide = Add(deck, "Blank", null);
            _ = Box(slide, PresetShape.Rectangle, 0, 0, 720, 40, "A band from edge to edge", Ink);
            _ = Box(slide, PresetShape.Ellipse, 20, 60, 70, 70, "1", Blue);
            _ = Box(slide, PresetShape.Ellipse, 630, 60, 70, 70, "2", Orange);
            _ = Box(slide, PresetShape.Ellipse, 20, 450, 70, 70, "3", Green);
            _ = Box(slide, PresetShape.Ellipse, 630, 450, 70, 70, "4", Ink);
            _ = Box(slide, PresetShape.Rectangle, 260, 220, 200, 100, "In the middle", Blue);
        },
        ["table-and-chart"] = static deck =>
        {
            Slide slide = Add(deck, "Title Only", "Sales by region");
            Table table = slide.Shapes.Shapes.AddTableFromData([["Region", "First", "Second"], ["North", "4", "5"], ["South", "1", "2"]], Bounds(40, 160, 310, 120));
            table.Options = table.Options with { FirstRow = true, BandedRows = true };
            ChartFrame chart = slide.Shapes.Shapes.AddChart(
                ChartType.ClusteredColumn,
                Bounds(370, 150, 320, 320),
                new NewChartData(["North", "South"], [new NewChartSeries("First", [4, 1]), new NewChartSeries("Second", [5, 2])]));
            foreach (ChartAxis axis in chart.Chart.PlotArea.Axes)
            {
                (axis.MajorTickMark, axis.MinorTickMark) = (TickMark.None, TickMark.None);
            }
        },
        ["pictures"] = static deck =>
        {
            Slide slide = Add(deck, "Title Only", "Two pictures");
            ImageReference image = deck.Images.Add(Rings()).Reference;
            PictureFrame turned = slide.Shapes.Shapes.AddPicture(image, Bounds(380, 180, 290, 200));
            turned.Transform = turned.Transform! with { Rotation = Angle.FromDegrees(8) };
            PictureFrame picture = slide.Shapes.Shapes.AddPicture(image, Bounds(50, 170, 290, 200));
            AutoShape caption = AddText(slide, "caption", 50, 380, 290, 30, "A caption below the picture", 14, frame: false);
            _ = slide.Shapes.Group([picture, caption]);
        },
    };

    public static IEnumerable<string> Decks => s_decks.Keys;

    [TestMethod]
    [DynamicData(nameof(Decks))]
    public void ADeckThatIsLaidOutAnew_LooksAsExpected(string name)
    {
        using Presentation deck = Deck(name);

        Resize(deck, s_wide);
        RgbaImage wide = Render(deck);
        Resize(deck, s_narrow);
        RgbaImage back = Render(deck);

        Assert.AreEqual((800, 450), (wide.Width, wide.Height));
        Assert.AreEqual((800, 600), (back.Width, back.Height));
        ExpectedPictures.AssertMatches("Reflow", name + "-wide", wide);
        ExpectedPictures.AssertMatches("Reflow", name + "-back", back);
    }

    // The preview of a host: the operation runs on a copy, which is drawn. A circle stays one, which stretching would not give.
    [TestMethod]
    public void APreviewOnACopy_ShowsTheResultAndLeavesTheDeck()
    {
        using Presentation deck = Deck("edges");
        RgbaImage before = Render(deck);
        long version = deck.Version;
        using var stream = new MemoryStream();
        deck.Save(stream, DocumentFormat.Pptx);
        using var copy = Presentation.Load(stream.ToArray());

        Resize(copy, s_wide);
        RgbaImage preview = Render(copy);

        Assert.AreEqual(version, deck.Version);
        Assert.AreEqual(0, ImageComparer.Compare(before, Render(deck)).Pixels.MaxChannelDifference);
        foreach (AutoShape circle in copy.Slides[0].Shapes.Shapes.OfType<AutoShape>().Where(static shape => shape.Geometry is PresetGeometry { Preset: PresetShape.Ellipse }))
        {
            ShapeFrame frame = circle.GetEffectiveFrame().Value;
            Assert.AreEqual(frame.Extent.Width, frame.Extent.Height);
        }

        Resize(deck, s_wide);
        Assert.AreEqual(0, ImageComparer.Compare(preview, Render(deck)).Pixels.MaxChannelDifference);
    }

    private static Presentation Deck(string name)
    {
        // The layouts are made for 16:9. They have to fit the narrow slide, as those of a deck that was made for 4:3 do.
        var deck = Presentation.Create();
        deck.ResizeSlides(s_narrow, SlideResizeMode.Stretch);
        s_decks[name](deck);
        return deck;
    }

    private static Slide Add(Presentation deck, string layout, string? title)
    {
        Slide slide = deck.Slides.Add(deck.Masters[0].Layouts.FindByName(layout)!);
        if (title is not null)
        {
            Fill(slide, 0, title);
        }

        return slide;
    }

    private static void Fill(Slide slide, int placeholder, string text)
    {
        slide.Shapes.Shapes.OfType<AutoShape>().Where(static shape => shape.Placeholder is not null).ElementAt(placeholder).EnsureTextBody().SetText(text);
    }

    private static AutoShape Box(Slide slide, PresetShape preset, double x, double y, double width, double height, string text, PowerSharp.Primitives.Colors.ColorSpec color)
    {
        AutoShape shape = AddShape(slide, text, preset, x, y, width, height, color);
        TextBody body = shape.EnsureTextBody();
        body.SetText(text);
        body.Properties.Anchor = TextAnchor.Center;
        body.Paragraphs[0].Properties.Alignment = TextAlignment.Center;
        SetText(body, 16, Rgb(0xFF, 0xFF, 0xFF));
        return shape;
    }

    private static void Resize(Presentation deck, SlideSize size)
    {
        var operation = new ResizeSlidesOperation { Size = SlideSizeJson.FromPreset(size.Preset), Mode = SlideResizeMode.Reflow };
        ApplyResult result = deck.Apply([operation], new ApplyOptions { Layout = RenderingLayoutServices.Create(TestFonts.Provider) });
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
    }

    private static RgbaImage Render(Presentation deck)
    {
        return new ManagedRasterVisualRenderer(_ => deck, new RenderOptions { Fonts = TestFonts.Options }).Render(new VisualPage("powersharp-generated/reflow", "slide", 1), s_settings);
    }

    // Circles that a stretched picture would show as ellipses.
    private static byte[] Rings()
    {
        RgbaImage image = new(290, 200);
        for (int y = 0; y < image.Height; y++)
        {
            for (int x = 0; x < image.Width; x++)
            {
                double distance = double.Hypot(x - 145, y - 100);
                image[x, y] = distance < 90 && (int)(distance / 15) % 2 == 0 ? ((byte)0xD0, (byte)0x78, (byte)0x28, (byte)255) : ((byte)0xE4, (byte)0xEA, (byte)0xF2, (byte)255);
            }
        }

        return ExpectedPictures.Encode(image);
    }
}
