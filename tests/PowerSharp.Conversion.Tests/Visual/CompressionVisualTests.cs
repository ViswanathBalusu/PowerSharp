// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp.Conversion.Tests.Compression;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Conversion.Tests.Visual;

/// <summary>Compression makes the files of the corpus smaller, and the slides look as before: a structural similarity of at least 0.98 at 150 DPI (T34.12.04, TR-LOW-004, RR-LOW-003).</summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-LOW-004")]
[Requirement("RR-LOW-003")]
public sealed class CompressionVisualTests
{
    private const double MinSimilarity = 0.98;
    private const float Dpi = 150;

    /// <summary>Gets or sets the context.</summary>
    public TestContext TestContext { get; set; } = null!;

    /// <summary>Gets the files of the corpus that hold a presentation in a package.</summary>
    public static IEnumerable<string> Files => CorpusApi.Default.Files.Where(static file => file is { IsCached: true, OpensWithoutRepair: true } && file.Format is "pptx" or "pptm" or "ppsx" or "potx").Select(static file => file.Id);

    [TestMethod]
    [DynamicData(nameof(Files))]
    public void DeckOfTheCorpus_GetsSmaller_AndLooksTheSame(string id)
    {
        CorpusFile file = CorpusApi.Default.Get(id);
        var faults = new List<string>();

        _ = Check(id, () => Presentation.Load(file.ReadAllBytes()), new CompressionOptions(), faults);

        Assert.IsEmpty(faults, string.Join('\n', faults));
    }

    [TestMethod]
    [DataRow("large", false)]
    [DataRow("jpeg", false)]
    [DataRow("cropped", false)]
    [DataRow("shared", false)]
    [DataRow("transparent", false)]
    [DataRow("fill", false)]
    [DataRow("large", true)]
    [DataRow("cropped", true)]
    public void ImagesThatAreTooLarge_GetSmaller_AndLookTheSame(string name, bool toJpeg)
    {
        var faults = new List<string>();

        bool compressed = Check(name, () => Build(name), new CompressionOptions { Images = new ImageCompressionOptions(ConvertOpaquePngToJpeg: toJpeg) }, faults);

        Assert.IsTrue(compressed, "No image changed.");
        Assert.IsEmpty(faults, string.Join('\n', faults));
    }

    // Returns whether an image changed; only then can a slide look different.
    private bool Check(string name, Func<Presentation> open, CompressionOptions options, List<string> faults)
    {
        using Presentation original = open();
        using Presentation smaller = open();
        CompressionReport report = PresentationCompressor.Compress(smaller, options, TestContext.CancellationToken);
        byte[] before = Save(original);
        byte[] after = Save(smaller);
        // Media without a use are not written by a save in any case (FR-IMG-048), so to remove them saves no bytes here.
        bool changed = report.RemovedMasters + report.RemovedLayouts + report.Images.Images.Count + report.Fonts.SubsetFonts > 0;
        if (changed ? after.Length >= before.Length : after.Length > before.Length)
        {
            faults.Add(string.Create(CultureInfo.InvariantCulture, $"{name}: {before.Length} bytes became {after.Length}."));
        }

        if (report.Images.Images.Count == 0)
        {
            return false;
        }

        // The images as a reader of the file gets them.
        using var expected = Presentation.Load(before);
        using var actual = Presentation.Load(after);
        for (int i = 0; i < expected.Slides.Count; i++)
        {
            double similarity = Ssim.Compute(Draw(expected.Slides[i]), Draw(actual.Slides[i]));
            TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{name}, slide {i + 1}: {similarity:F5}, {before.Length} to {after.Length} bytes"));
            if (similarity < MinSimilarity)
            {
                faults.Add(string.Create(CultureInfo.InvariantCulture, $"{name}, slide {i + 1}: the similarity is {similarity:F5}."));
            }
        }

        return true;
    }

    private static Presentation Build(string name)
    {
        Presentation deck = CompressionDecks.Create();
        Slide slide = deck.Slides[0];
        byte[] png = TestPng.Write(Photo(1600, 1200, name == "transparent"));
        switch (name)
        {
            case "jpeg":
                using (var image = RasterImage.Decode(png))
                using (var output = new MemoryStream())
                {
                    image.Encode(output, new JpegEncoderOptions(95));
                    _ = CompressionDecks.Add(slide, deck.Images.Add(output.ToArray()), CompressionDecks.Inches(1, 1, 4, 3));
                }

                break;
            case "cropped":
                _ = CompressionDecks.Add(slide, deck.Images.Add(png), CompressionDecks.Inches(1, 1, 4, 3), CompressionDecks.Crop(25, 10, 30, 40));
                break;
            case "shared":
                PresentationImage shared = deck.Images.Add(png);
                _ = CompressionDecks.Add(slide, shared, CompressionDecks.Inches(0.5, 0.5, 2, 1.5), CompressionDecks.Crop(0, 0, 50, 50));
                _ = CompressionDecks.Add(slide, shared, CompressionDecks.Inches(4, 1, 5, 3.75), CompressionDecks.Crop(20, 20, 20, 20));
                break;
            case "fill":
                slide.Shapes.Shapes.AddAutoShape(PresetShape.Ellipse, CompressionDecks.Inches(1, 1, 4, 3)).Format.Fill = new PictureFill(new Blip(deck.Images.Add(png).Reference), null, new StretchMode(null));
                break;
            default:
                _ = CompressionDecks.Add(slide, deck.Images.Add(png), CompressionDecks.Inches(1, 1, 4, 3));
                break;
        }

        return deck;
    }

    /// <summary>A picture with what makes compression visible: soft areas, sharp edges, thin lines and fine texture.</summary>
    private static RgbaImage Photo(int width, int height, bool transparent)
    {
        var image = new RgbaImage(width, height);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int wave = Math.Abs((((x * 3) + (y * 2)) % 600) - 300) / 6;
                int disk = ((x - 900) * (x - 900)) + ((y - 500) * (y - 500)) < 90_000 ? 90 : 0;
                int line = x % 160 < 6 || y % 200 < 6 ? 60 : 0;
                // The noise keeps the PNG image from being smaller than the one with fewer pixels.
                int texture = (((x / 8) + (y / 8)) % 2 * 12) + ((((x * 7919) ^ (y * 104_729)) >> 3) % 6);
                image[x, y] = (
                    (byte)Math.Clamp((x * 120 / width) + wave + disk - line + texture, 0, 255), (byte)Math.Clamp(60 + (y * 120 / height) + wave - line + texture, 0, 255), (byte)Math.Clamp(200 - disk - line - wave, 0, 255),
                    transparent ? (byte)Math.Clamp(x * 255 / width, 0, 255) : (byte)255);
            }
        }

        return image;
    }

    private static RgbaImage Draw(Slide slide)
    {
        using RenderedImage image = slide.RenderToImage(new RasterOptions { Dpi = Dpi, Backend = RasterBackendKind.Managed });
        RasterImage drawn = image.Pixels;
        var result = new RgbaImage(drawn.Width, drawn.Height);
        int channels = drawn.PixelFormat == PixelFormat.Rgb24 ? 3 : 4;
        for (int y = 0; y < drawn.Height; y++)
        {
            Span<byte> row = drawn.GetRowSpan(y);
            for (int x = 0; x < drawn.Width; x++)
            {
                Span<byte> pixel = row.Slice(x * channels, channels);
                result[x, y] = (pixel[0], pixel[1], pixel[2], channels == 3 ? (byte)255 : pixel[3]);
            }
        }

        return drawn.PixelFormat == PixelFormat.Rgba32Premultiplied ? RgbaImage.FromPremultiplied(result.Width, result.Height, result.Pixels).Over(255) : result.Over(255);
    }

    private static byte[] Save(Presentation presentation)
    {
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Pptx, new SaveOptions { Layout = RenderingLayoutServices.Default });
        return stream.ToArray();
    }
}
