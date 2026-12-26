// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using PowerSharp.Formats;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Ppt;
using PowerSharp.Imaging;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Objects;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Objects;

/// <summary>Ink that a save to a format without ink draws (T23.26.05, FR-ODP-414, FR-PPT-366): the saved slide looks as the slide that was saved.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class InkSnapshotServiceTests
{
    private const double MinimumSsim = 0.985;

    private static readonly string[] s_names = ["zigzag", "level", "turned", "flipped", "group", "pressure"];
    private static readonly DocumentFormat[] s_formats = [DocumentFormat.Odp, DocumentFormat.Fodp, DocumentFormat.Ppt];
    private static readonly Rect2D s_bounds = new(Length.FromPoints(200), Length.FromPoints(150), Length.FromPoints(300), Length.FromPoints(120));

    public TestContext TestContext { get; set; } = null!;

    public static IEnumerable<object[]> Cases =>
        from name in s_names
        from format in s_formats
        select new object[] { name, format };

    [TestMethod]
    public void TheLayoutServices_HaveTheInkSnapshotService()
    {
        Assert.IsInstanceOfType<InkSnapshotService>(RenderingLayoutServices.Default.InkSnapshot);
        Assert.IsInstanceOfType<InkSnapshotService>(RenderingLayoutServices.Create(PowerSharp.Text.Fonts.FontProvider.Create()).InkSnapshot);
    }

    [TestMethod]
    [DynamicData(nameof(Cases))]
    [Requirement("FR-ODP-414")]
    [Requirement("FR-PPT-366")]
    public void SavedInk_LooksAsOnTheSlide(string name, DocumentFormat format)
    {
        using var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Masters[0].Layouts[6]);
        InkShape ink = AddInk(slide, name);
        var collector = new ConversionReportCollector();
        using var file = new MemoryStream();

        deck.Save(file, format, new SaveOptions { Layout = RenderingLayoutServices.Default, Odp = new OdpSaveOptions { ReportCollector = collector }, Ppt = new PptSaveOptions { ReportCollector = collector } });
        file.Position = 0;
        using var loaded = Presentation.Load(file, new LoadOptions { Format = format });

        ConversionLoss loss = collector.Report!.Losses.Single(static loss => loss.Code is "PS2261" or "PS2359");
        Assert.AreEqual(format == DocumentFormat.Ppt ? "PS2261" : "PS2359", loss.Code);
        Assert.AreEqual(ConversionLossKind.Rasterized, loss.Kind);
        Assert.AreEqual(LossSeverity.Major, loss.Severity);
        PictureFrame picture = loaded.Slides[0].Shapes.Descendants().OfType<PictureFrame>().Single();
        Assert.AreEqual(ink.Name, picture.Name);

        using RenderedImage expected = slide.RenderToImage(new RasterOptions { Dpi = 96 });
        using RenderedImage actual = loaded.Slides[0].RenderToImage(new RasterOptions { Dpi = 96 });
        double ssim = DocumentModel.PowerPointReference.Ssim(expected.Pixels, actual.Pixels);
        int drawn = Count(expected.Pixels);
        TestContext.WriteLine(FormattableString.Invariant($"{name} {format}: SSIM {ssim:0.0000}, pixels {drawn} and {Count(actual.Pixels)}"));
        Assert.IsGreaterThan(500, drawn);
        Assert.AreEqual(drawn, Count(actual.Pixels), drawn * 0.12);
        Assert.IsGreaterThanOrEqualTo(MinimumSsim, ssim);
    }

    [TestMethod]
    public void ThePicture_ReachesBeyondTheFrameByHalfThePen()
    {
        using var deck = Presentation.Create();
        InkShape ink = AddInk(deck.Slides.Add(deck.Masters[0].Layouts[6]), "turned");

        InkSnapshot picture = RenderingLayoutServices.Default.InkSnapshot!.RenderPicture(ink, 192, default)!;

        Assert.AreEqual(-0.01, picture.Area.Left.ToFraction(), 0.001);
        Assert.AreEqual(-0.025, picture.Area.Top.ToFraction(), 0.001);
        Assert.AreEqual(-0.01, picture.Area.Right.ToFraction(), 0.001);
        Assert.AreEqual(-0.025, picture.Area.Bottom.ToFraction(), 0.001);
        using var image = RasterImage.Decode(picture.Picture.Span);
        Assert.AreEqual(306 * 192 / 72, image.Width, 1);
        Assert.AreEqual(126 * 192 / 72, image.Height, 1);
    }

    [TestMethod]
    public void InkWithoutAPage_HasNoPicture()
    {
        using var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Masters[0].Layouts[6]);
        InkShape ink = AddInk(slide, "zigzag");
        _ = slide.Shapes.Shapes.Remove(ink);

        Assert.IsNull(RenderingLayoutServices.Default.InkSnapshot!.RenderPicture(ink, 192, default));
    }

    private static InkShape AddInk(Slide slide, string name)
    {
        bool isLevel = name == "level";
        var pen = new InkBrush(null, ColorSpec.FromHex("C00000"), Length.FromPoints(6), Length.FromPoints(6), InkTip.Ellipse, Ratio.Zero, false, name != "pressure", false, true, InkEffect.None, null);

        // The strokes are not symmetrical, so that a wrong turn or flip shows.
        InkPoint[] points = [.. Enumerable.Range(0, 12).Select(i => new InkPoint(Length.FromPoints(i * 10), Length.FromPoints(isLevel ? 0 : i % 2 * (10 + (i * 3))), name == "pressure" ? i / 11f : (float?)null, null))];
        InkShape ink = slide.Shapes.Shapes.AddInk([new InkTrace(null, pen, points, null, null)], s_bounds);
        ink.Name = "Strokes";
        if (name is "turned" or "group")
        {
            ink.Transform = ink.Transform! with { Rotation = Angle.FromDegrees(30) };
        }
        else if (name == "flipped")
        {
            ink.Transform = ink.Transform! with { Rotation = Angle.FromDegrees(30), FlipHorizontal = true };
        }

        if (name == "group")
        {
            AutoShape box = slide.Shapes.Shapes.AddAutoShape(PowerSharp.Shapes.Geometry.PresetShape.Rectangle, new Rect2D(Length.FromPoints(520), Length.FromPoints(300), Length.FromPoints(60), Length.FromPoints(40)));
            GroupShape group = slide.Shapes.Group([ink, box]);
            group.Transform = group.Transform! with { Rotation = Angle.FromDegrees(20) };
        }

        return ink;
    }

    private static int Count(RasterImage image)
    {
        int count = 0;
        for (int y = 0; y < image.Height; y++)
        {
            ReadOnlySpan<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < row.Length; x += 4)
            {
                count += row[x + 1] < 128 ? 1 : 0;
            }
        }

        return count;
    }
}
