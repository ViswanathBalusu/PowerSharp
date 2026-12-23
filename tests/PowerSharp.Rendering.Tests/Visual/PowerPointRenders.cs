// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Imaging;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Imaging;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Rendering.Tests.Visual;

/// <summary>
/// The decks of the corpus store that come with PowerPoint's exports of their slides, and our pictures of the same slides. A deck has the tag <c>feature:&lt;name&gt;</c>, the archive of
/// its exports <c>feature:&lt;name&gt;-reference</c> with a <c>slide&lt;n&gt;.png</c> per slide.
/// </summary>
internal static class PowerPointRenders
{
    public const int Width = 1280;

    public const int Height = 720;

    /// <summary>Gets how far one word may be from PowerPoint's, which fits glyphs to whole pixels where we do not.</summary>
    public static TextInkLimits TextLimits { get; } = new() { Offset = 1.25, Spread = 0.13, Amount = 0.25, Color = 0.05, Shape = 0.8 };

    /// <summary>
    /// Gets how far the median word of a table or a slide may be from PowerPoint's. The fitting of glyphs to pixels goes either way from word to word; a wrong font, size, weight, color
    /// or place goes one way.
    /// </summary>
    public static TextInkLimits MedianTextLimits { get; } = new() { Offset = 0.7, Spread = 0.06, Amount = 0.12, Color = 0.02, Shape = 0.925 };

    /// <summary>Lists what is wrong with the words of a table or a slide.</summary>
    public static IReadOnlyList<string> FindTextFaults(IReadOnlyList<TextInkWord> words, TextInkLimits medianLimits)
    {
        if (words.Count == 0)
        {
            return ["There is no text."];
        }

        List<string> faults = [.. words.Where(static word => !word.IsWithin(TextLimits)).Select(static word => word.ToString())];
        TextInkWord median = TextInk.Median(words);
        if (!median.IsWithin(medianLimits))
        {
            faults.Insert(0, $"The median of {words.Count} words is out of its limits: {median}");
        }

        return faults;
    }

    /// <summary>Loads a deck of the store, or ends the test inconclusive.</summary>
    public static Presentation Deck(string feature)
    {
        // Charts and media are read from the file when they are asked for, so it has to stay open.
        return Presentation.Load(File(feature).ReadAllBytes());
    }

    /// <summary>PowerPoint's picture of a slide.</summary>
    public static RgbaImage Reference(string feature, int slide)
    {
        using var image = RasterImage.Decode(ReferencePng(feature, slide), new DecodeOptions { PreferredFormat = PixelFormat.Rgba32 });
        return Copy(image);
    }

    /// <summary>The PNG file of PowerPoint's picture of a slide.</summary>
    public static byte[] ReferencePng(string feature, int slide)
    {
        using var zip = new ZipArchive(new MemoryStream(File(feature + "-reference").ReadAllBytes()), ZipArchiveMode.Read);
        ZipArchiveEntry entry = zip.GetEntry($"slide{slide}.png") ?? throw new AssertFailedException($"The archive has no slide {slide}.");
        using var png = new MemoryStream();
        using (Stream content = entry.Open())
        {
            content.CopyTo(png);
        }

        return png.ToArray();
    }

    /// <summary>Our picture of a slide at the size of PowerPoint's.</summary>
    public static RgbaImage Render(Slide slide)
    {
        using RenderedImage image = slide.RenderToImage(new RasterOptions { Width = Width, Height = Height });
        return Copy(image.Pixels);
    }

    /// <summary>Ends the test inconclusive when the store has no file with the tag.</summary>
    public static CorpusFile File(string feature)
    {
        CorpusFile? file = CorpusApi.Query("feature:" + feature).FirstOrDefault(static file => file.IsCached);
        if (file is null)
        {
            Assert.Inconclusive($"The corpus cache has no file with the tag feature:{feature}; fetch it from the corpus store.");
        }

        return file!;
    }

    // Every picture here is opaque, so premultiplied and straight pixels are the same.
    private static RgbaImage Copy(RasterImage image)
    {
        Assert.AreEqual((Width, Height), (image.Width, image.Height));
        RgbaImage copy = new(Width, Height);
        for (int y = 0; y < Height; y++)
        {
            image.GetRowSpan(y)[..(4 * Width)].CopyTo(copy.Pixels.AsSpan(4 * Width * y));
        }

        return copy;
    }
}
