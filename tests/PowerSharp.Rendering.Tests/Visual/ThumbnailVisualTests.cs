// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Visual;
using PowerSharp.Text.Fonts;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Rendering.Tests.Visual;

/// <summary>The thumbnails of saved presentations against larger pictures of the same slide made smaller (T21.10.05, FR-PPTX-211).</summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("FR-PPTX-211")]
public sealed class ThumbnailVisualTests
{
    // What T21.10.05 asks for.
    private const double LeastSsim = 0.95;

    public TestContext TestContext { get; set; } = null!;

    public static IEnumerable<object[]> Decks => CorpusApi.Default.Files
        .SelectMany(static file => file.Tags)
        .Where(static tag => tag.StartsWith("feature:", StringComparison.Ordinal) && tag.EndsWith("-reference", StringComparison.Ordinal))
        .Select(static tag => new object[] { tag["feature:".Length..^"-reference".Length] });

    /// <summary>The first slide of a deck against PowerPoint's picture of it.</summary>
    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    [DynamicData(nameof(Decks))]
    public async Task CorpusDeck_LooksLikePowerPointsPictureMadeSmaller(string feature)
    {
        using Presentation deck = PowerPointRenders.Deck(feature);
        RgbaImage reference = PowerPointRenders.Reference(feature, 1);
        var page = new VisualPage("team-authored/" + feature, "slide", 1);
        IReadOnlyList<string> missing = new ManagedRasterVisualRenderer(_ => deck, new RenderOptions()).GetMissingFonts(page, new VisualSettings(PowerPointRenders.Width, 96, "color"));
        if (missing.Count > 0)
        {
            Assert.Inconclusive("The reference has fonts that are not here: " + string.Join(", ", missing));
        }

        using var fonts = FontProvider.Create(new FontOptions());
        RgbaImage thumbnail = await ThumbnailAsync(deck, fonts);

        // What of a difference is the drawing of the slide, and what is the small size.
        RgbaImage expected = Shrink(reference, thumbnail.Width, thumbnail.Height);
        RgbaImage large = Shrink(PowerPointRenders.Render(deck.Slides[0]), thumbnail.Width, thumbnail.Height);
        double ssim = Ssim.Compute(expected, thumbnail);
        TestContext.WriteLine($"SSIM {ssim:F4}; the large picture of PowerSharp made smaller has {Ssim.Compute(expected, large):F4}, and the thumbnail against that {Ssim.Compute(large, thumbnail):F4}");
        Assert.IsGreaterThanOrEqualTo(LeastSsim, ssim);
    }

    /// <summary>
    /// A deck that the test builds: its thumbnail against the large picture that PowerSharp draws of the slide. This tells that the thumbnail shows the slide, not that the slide is right.
    /// </summary>
    [TestMethod]
    public async Task BuiltDeck_LooksLikeItsLargePictureMadeSmaller()
    {
        using var deck = Presentation.Create();
        Slide hidden = Add(deck, 0xFF, 0x00, 0x00);
        hidden.Hidden = true;
        Slide first = Add(deck, 0x20, 0x60, 0xC0);
        using RenderedImage large = first.RenderToImage(new RasterOptions { Width = 1280 }, new RenderOptions { Fonts = TestFonts.Options });

        RgbaImage thumbnail = await ThumbnailAsync(deck, TestFonts.Provider);

        Assert.AreEqual((256, 144), (thumbnail.Width, thumbnail.Height));
        double ssim = Ssim.Compute(Shrink(ManagedRasterVisualRenderer.Copy(large.Pixels), 256, 144), thumbnail);
        TestContext.WriteLine($"SSIM {ssim:F4}");
        Assert.IsGreaterThanOrEqualTo(LeastSsim, ssim);

        // The comparison sees another slide.
        using RenderedImage other = hidden.RenderToImage(new RasterOptions { Width = 1280 }, new RenderOptions { Fonts = TestFonts.Options });
        Assert.IsLessThan(LeastSsim, Ssim.Compute(Shrink(ManagedRasterVisualRenderer.Copy(other.Pixels), 256, 144), thumbnail));
    }

    private static Slide Add(Presentation deck, byte red, byte green, byte blue)
    {
        Slide slide = deck.Slides.Add(deck.Layouts[^1]);
        slide.Shapes.Shapes.Clear();
        double left = red == 0xFF ? 500 : 100;
        AutoShape shape = slide.Shapes.Shapes.AddAutoShape(
            PresetShape.Rectangle, new Rect2D(Length.FromPoints(left), Length.FromPoints(100), Length.FromPoints(350), Length.FromPoints(300)), "Thumbnail");
        shape.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(red, green, blue));
        return slide;
    }

    // The slide that a saved file shows: the first that is not hidden.
    private static async Task<RgbaImage> ThumbnailAsync(Presentation deck, IFontProvider fonts)
    {
        Slide slide = deck.Slides.FirstOrDefault(static slide => !slide.Hidden) ?? deck.Slides[0];
        ReadOnlyMemory<byte> jpeg = await RenderingLayoutServices.Create(fonts).Thumbnail!.RenderThumbnailAsync(slide, new ThumbnailRequest(), CancellationToken.None);
        using var image = RasterImage.Decode(jpeg.Span, new DecodeOptions { PreferredFormat = PixelFormat.Rgba32 });
        return ManagedRasterVisualRenderer.Copy(image);
    }

    // The mean of the pixels that each smaller pixel covers; all pictures here are opaque.
    private static RgbaImage Shrink(RgbaImage image, int width, int height)
    {
        var small = new RgbaImage(width, height);
        for (int y = 0; y < height; y++)
        {
            (int top, int bottom) = (y * image.Height / height, (y + 1) * image.Height / height);
            for (int x = 0; x < width; x++)
            {
                (int left, int right) = (x * image.Width / width, (x + 1) * image.Width / width);
                int count = (bottom - top) * (right - left);
                for (int channel = 0; channel < 4; channel++)
                {
                    int sum = count / 2;
                    for (int row = top; row < bottom; row++)
                    {
                        for (int column = left; column < right; column++)
                        {
                            sum += image.Pixels[(((row * image.Width) + column) * 4) + channel];
                        }
                    }

                    small.Pixels[(((y * width) + x) * 4) + channel] = (byte)(sum / count);
                }
            }
        }

        return small;
    }
}
