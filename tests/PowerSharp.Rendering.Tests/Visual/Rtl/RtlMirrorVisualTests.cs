// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Localization;
using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Snapshots;
using PowerSharp.Testing.Visual;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Rendering.Tests.Visual.Rtl;

/// <summary>Mirrored decks against committed images (T40.21.05, TR-ENH-016). <c>POWERSHARP_UPDATE_SNAPSHOTS=1</c> writes the images anew.</summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-ENH-016")]
[Requirement("FR-ENH-143")]
[Requirement("RR-ENH-002")]
public sealed class RtlMirrorVisualTests
{
    private const string Expected = "tests/PowerSharp.Rendering.Tests/Visual/Rtl/Expected/";

    // Smooth edges can differ a little between processors.
    private const double MostChangedPixels = 0.002;

    private static readonly VisualPage s_page = new("powersharp-generated/rtl", "slide", 1);

    private static readonly Dictionary<string, Action<Slide>> s_decks = new(StringComparer.Ordinal)
    {
        ["diagram"] = static slide =>
        {
            AutoShape a = Box(slide, PresetShape.HomePlate, 40, 60, 200, 90, "Plan", 0x2F, 0x6F, 0xB7);
            AutoShape b = Box(slide, PresetShape.Chevron, 260, 60, 200, 90, "Build", 0x2F, 0x9F, 0x77);
            AutoShape c = Box(slide, PresetShape.RoundRectangle, 600, 300, 200, 90, "Ship", 0xB7, 0x5F, 0x2F);
            foreach (Connector line in new[]
            {
                slide.Shapes.Shapes.AddConnector(ConnectorRouting.Elbow, ConnectorEndpoint.At(FitTestDeck.Bounds(140, 150, 0, 0).Location), ConnectorEndpoint.To(c, 1)),
                slide.Shapes.Shapes.AddConnector(ConnectorRouting.Straight, ConnectorEndpoint.At(FitTestDeck.Bounds(440, 105, 0, 0).Location), ConnectorEndpoint.To(c, 0)),
            })
            {
                line.Format.Line = new LineProperties(Length.FromPoints(3), fill: Fill.Solid(ColorSpec.FromSrgb(0x40, 0x40, 0x40))) { Tail = new LineEnd(LineEndType.Triangle) };
            }

            AutoShape note = Box(slide, PresetShape.WedgeRectangleCallout, 60, 380, 260, 90, "A note", 0x70, 0x70, 0x90);
            note.Transform = note.Transform! with { Rotation = Angle.FromDegrees(10) };
        },
        ["table"] = static slide =>
        {
            Table table = slide.Shapes.Shapes.AddTableFromData([["Region", "Sales", "", "Total"], ["North", "4", "5", "9"], ["South", "1", "2", "3"]], FitTestDeck.Bounds(60, 80, 640, 180));
            _ = table.MergeCells(new TableRange(0, 1, 1, 2));
            table.Columns[0].Width = Length.FromPoints(280);
            table.Options = table.Options with { FirstRow = true, FirstColumn = true, BandedRows = true };
            table[1, 0].Format.BorderLeft = new LineProperties(Length.FromPoints(6), fill: Fill.Solid(ColorSpec.FromSrgb(0xC0, 0x20, 0x20)));
        },
        ["column-chart"] = static slide => AddChart(slide, ChartType.ClusteredColumn),
        ["bar-chart"] = static slide => AddChart(slide, ChartType.ClusteredBar),
        ["pictures"] = static slide =>
        {
            Presentation deck = slide.Presentation!;
            PictureFrame picture = slide.Shapes.Shapes.AddPicture(deck.Images.Add(Png()).Reference, FitTestDeck.Bounds(40, 60, 240, 160));
            AutoShape arrow = Box(slide, PresetShape.RightArrow, 300, 100, 120, 80, "", 0x2F, 0x6F, 0xB7);
            _ = slide.Shapes.Group([picture, arrow]);
            AutoShape text = slide.Shapes.Shapes.AddTextBox(FitTestDeck.Bounds(60, 280, 420, 200), "A line at the left\nA line in the middle\nA line at the right");
            text.TextBody!.Paragraphs[1].Properties.Alignment = TextAlignment.Center;
            text.TextBody.Paragraphs[2].Properties.Alignment = TextAlignment.Right;
            text.Format.Line = new LineProperties(Length.FromPoints(1), fill: Fill.Solid(ColorSpec.FromSrgb(0x80, 0x80, 0x80)));
        },
    };

    public static IEnumerable<string> Decks => s_decks.Keys;

    [TestMethod]
    [DynamicData(nameof(Decks))]
    public void AMirroredDeck_IsDrawnAsExpected(string name)
    {
        using Presentation deck = Deck(name);
        Mirror(deck);
        RgbaImage actual = Render(deck);
        string path = RepositoryFiles.Path(Expected + name + ".png");
        if (SnapshotMode.IsUpdateMode())
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, Encode(actual));
            return;
        }

        using var stored = RasterImage.Decode(File.ReadAllBytes(path), new DecodeOptions { PreferredFormat = PixelFormat.Rgba32 });
        Assert.AreEqual((stored.Width, stored.Height), (actual.Width, actual.Height));
        PixelMetrics metrics = ImageComparer.Compare(Pixels(stored), actual).Pixels;
        Assert.IsLessThanOrEqualTo(MostChangedPixels, metrics.ShareAbove16, metrics.ToString());
    }

    // The preview of a host: the operation runs on a copy, which is drawn.
    [TestMethod]
    public void APreviewOnACopy_ShowsTheResultAndLeavesTheDeck()
    {
        using Presentation deck = Deck("diagram");
        RgbaImage before = Render(deck);
        long version = deck.Version;
        using var stream = new MemoryStream();
        deck.Save(stream, DocumentFormat.Pptx);
        using var copy = Presentation.Load(stream.ToArray());

        Mirror(copy);
        RgbaImage preview = Render(copy);

        Assert.AreEqual(version, deck.Version);
        Assert.AreEqual(0, ImageComparer.Compare(before, Render(deck)).Pixels.MaxChannelDifference);
        Assert.IsGreaterThan(0.01, ImageComparer.Compare(before, preview).Pixels.ShareAbove16);
        Mirror(deck);
        Assert.AreEqual(0, ImageComparer.Compare(preview, Render(deck)).Pixels.MaxChannelDifference);
    }

    private static void Mirror(Presentation deck)
    {
        ApplyResult result = deck.Apply([new MirrorForRtlOperation { TargetLanguage = "ar" }]);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
    }

    private static Presentation Deck(string name)
    {
        var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[^1]);
        slide.Shapes.Shapes.Clear();
        s_decks[name](slide);
        return deck;
    }

    private static AutoShape Box(Slide slide, PresetShape preset, double x, double y, double width, double height, string text, byte red, byte green, byte blue)
    {
        AutoShape shape = slide.Shapes.Shapes.AddAutoShape(preset, FitTestDeck.Bounds(x, y, width, height), text);
        shape.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(red, green, blue));
        shape.Format.Line = new LineProperties(fill: Fill.None);
        return shape;
    }

    private static void AddChart(Slide slide, ChartType type)
    {
        _ = slide.Shapes.Shapes.AddChart(
            type,
            FitTestDeck.Bounds(60, 60, 700, 400),
            new NewChartData(["First", "Second", "Third"], [new NewChartSeries("One", [1, 2, 5]), new NewChartSeries("Two", [2, 3, 4])]));
    }

    private static RgbaImage Render(Presentation deck)
    {
        return new ManagedRasterVisualRenderer(_ => deck, new RenderOptions { Fonts = TestFonts.Options }).Render(s_page, VisualSettings.Default);
    }

    // The left half is red and the right one green, so a flip would show.
    private static byte[] Png()
    {
        byte[] pixels = new byte[24 * 16 * 4];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            bool left = i / 4 % 24 < 12;
            (new[] { left ? (byte)0xC0 : (byte)0x20, left ? (byte)0x30 : (byte)0x90, (byte)0x40, (byte)255 }).CopyTo(pixels, i);
        }

        return Encode(new RgbaImage(24, 16, pixels));
    }

    private static byte[] Encode(RgbaImage source)
    {
        using var image = RasterImage.Create(source.Width, source.Height, PixelFormat.Rgba32);
        for (int y = 0; y < source.Height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < source.Width; x++)
            {
                (row[x * 4], row[(x * 4) + 1], row[(x * 4) + 2], row[(x * 4) + 3]) = source[x, y];
            }
        }

        using var stream = new MemoryStream();
        image.Encode(stream, new PngEncoderOptions(PngColorMode.Rgba));
        return stream.ToArray();
    }

    private static RgbaImage Pixels(RasterImage image)
    {
        byte[] pixels = new byte[image.Width * image.Height * 4];
        for (int y = 0; y < image.Height; y++)
        {
            image.GetRowSpan(y)[..(image.Width * 4)].CopyTo(pixels.AsSpan(y * image.Width * 4));
        }

        return new RgbaImage(image.Width, image.Height, pixels);
    }
}
