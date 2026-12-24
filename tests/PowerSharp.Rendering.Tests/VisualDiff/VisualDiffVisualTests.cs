// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Rendering.Tests.Agent.Vision;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.Rendering.Vision;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Snapshots;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Rendering.Tests.VisualDiff;

/// <summary>Visual diffs against committed images (T40.03.04). <c>POWERSHARP_UPDATE_SNAPSHOTS=1</c> writes the images anew.</summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("FR-ENH-005")]
[Requirement("RR-ENH-001")]
public sealed class VisualDiffVisualTests
{
    private const string Expected = "tests/PowerSharp.Rendering.Tests/VisualDiff/Expected/";

    // Smooth edges can differ a little between processors.
    private const double MostChangedPixels = 0.002;

    private static readonly Dictionary<string, Func<DiffPair>> s_pairs = new(StringComparer.Ordinal)
    {
        ["text-edit"] = static () => new DiffPair(
            static deck =>
            {
                _ = DiffPair.AddBox(deck.Slide, 90, 90, 330, 110, 0xE8, 0xEE, 0xF7);
                _ = deck.AddTextBox("First line\nSecond line\nThird line", 300, 90);
            },
            static deck => ((AutoShape)deck.Slides[0].Shapes.Shapes[1]).TextBody!.Paragraphs[1].Runs.First().Text = "Second row",
            TestFonts.Provider),
        ["shape-move"] = static () => new DiffPair(
            static deck =>
            {
                _ = DiffPair.AddBox(deck.Slide, 50, 60, 200, 120);
                _ = DiffPair.AddBox(deck.Slide, 600, 60, 200, 120, 0xF2, 0xA0, 0x30);
            },
            static deck => DiffPair.Move(deck.Slides[0].Shapes.Shapes[0], 300, 320)),
        ["picture-replace"] = static () => new DiffPair(
            static deck => deck.Slide.Shapes.Shapes.AddPicture(deck.Presentation.Images.Add(Png(0x20, 0x80, 0x40)).Reference, FitTestDeck.Bounds(200, 120, 400, 240)),
            static deck => ((PictureFrame)deck.Slides[0].Shapes.Shapes[0]).ReplaceImage(deck.Images.Add(Png(0xC0, 0x30, 0x60)).Reference)),
        ["slide-added"] = static () => new DiffPair(
            static deck => DiffPair.AddBox(deck.Slide, 50, 60, 200, 120),
            static deck => DiffPair.AddBox(deck.Slides.Add(deck.Layouts[0]), 380, 200, 200, 140)),
    };

    public static IEnumerable<string> Pairs => s_pairs.Keys;

    [TestMethod]
    [DynamicData(nameof(Pairs))]
    public void TheImage_IsTheExpectedOne(string name)
    {
        using DiffPair pair = s_pairs[name]();
        VisionImage image = Assert.ContainsSingle(pair.Render(new VisionRenderOptions { MaxLongEdge = 900 }));
        string path = RepositoryFiles.Path(Expected + name + ".png");
        if (SnapshotMode.IsUpdateMode())
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, image.Data.ToArray());
            return;
        }

        using var expected = RasterImage.Decode(File.ReadAllBytes(path), new DecodeOptions { PreferredFormat = PixelFormat.Rgba32 });
        using RasterImage actual = VisionScene.Decode(image);
        Assert.AreEqual((expected.Width, expected.Height), (actual.Width, actual.Height));
        PixelMetrics metrics = ImageComparer.Compare(Pixels(expected), Pixels(actual)).Pixels;
        Assert.IsLessThanOrEqualTo(MostChangedPixels, metrics.ShareAbove16, metrics.ToString());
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

    private static byte[] Png(byte red, byte green, byte blue)
    {
        using var image = RasterImage.Create(4, 4, PixelFormat.Rgba32);
        for (int y = 0; y < 4; y++)
        {
            for (int x = 0; x < 4; x++)
            {
                (new[] { red, green, blue, (byte)255 }).CopyTo(image.GetRowSpan(y).Slice(x * 4, 4));
            }
        }

        using var stream = new MemoryStream();
        image.Encode(stream, new PngEncoderOptions(PngColorMode.Rgba));
        return stream.ToArray();
    }
}
