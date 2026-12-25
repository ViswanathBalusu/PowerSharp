// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Rendering.Tests.Docs;

/// <summary>
/// Compiles and runs the code of <c>docs/guides/raster-output.md</c> (T25.19.01) and keeps its sample pictures, which are rewritten only with
/// <c>POWERSHARP_UPDATE_SNAPSHOTS=1</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class RasterOutputGuideTests
{
    [TestMethod]
    public void TheCodeOfTheGuide_IsTheCodeThatRunsHere()
    {
        GuideDocument.AssertCompiled("raster-output.md", "RasterOutputGuideTests.cs");
        GuideDocument.AssertLinks("raster-output.md");
    }

    [TestMethod]
    public void TheProgramOfTheGuide_Runs()
    {
        DirectoryInfo directory = Directory.CreateTempSubdirectory("powersharp-guide-");
        try
        {
            using Presentation presentation = Deck();
            Run(presentation, directory.FullName);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void TheSamplePictures_AreWhatTheLibraryDraws()
    {
        using Presentation presentation = Deck();
        Slide slide = presentation.Slides[0];
        foreach (RasterPixelFormat pixels in Enum.GetValues<RasterPixelFormat>())
        {
            AssertSample(slide, new RasterOptions { Width = 240, PixelFormat = pixels }, "pixels-" + pixels);
        }

        foreach (BlackWhiteConversion mode in Enum.GetValues<BlackWhiteConversion>())
        {
            AssertSample(slide, new RasterOptions { Width = 240, PixelFormat = RasterPixelFormat.Indexed1, BlackWhite = mode }, "black-white-" + mode);
        }
    }

    private static void AssertSample(Slide slide, RasterOptions options, string name)
    {
        string path = RepositoryFiles.Path("docs/guides") + "/images/raster/" + name + ".png";
        using RenderedImage image = slide.RenderToImage(options);
        byte[] drawn = image.Encode(RasterFormat.Png).ToArray();
        if (SnapshotMode.IsUpdateMode())
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, drawn);
        }

        // Compared as pixels: the bytes of a PNG depend on the zlib of the runtime.
        using var expected = RasterImage.Decode(File.ReadAllBytes(path));
        using var actual = RasterImage.Decode(drawn);
        Assert.AreEqual((expected.Width, expected.Height, expected.PixelFormat), (actual.Width, actual.Height, actual.PixelFormat), name);
        for (int y = 0; y < expected.Height; y++)
        {
            Assert.IsTrue(expected.GetRowSpan(y).SequenceEqual(actual.GetRowSpan(y)), name);
        }
    }

    private static Presentation Deck()
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
        slide.Shapes.Shapes.Clear();
        ColorSpec[] colors = [ColorSpec.FromSrgb(32, 56, 100), ColorSpec.FromSrgb(68, 114, 196), ColorSpec.FromSrgb(112, 173, 71), ColorSpec.FromSrgb(255, 192, 0), ColorSpec.FromSrgb(220, 220, 220)];
        for (int i = 0; i < colors.Length; i++)
        {
            var box = new Rect2D(Length.FromPoints(40 + (i * 180)), Length.FromPoints(80 + (i * 40)), Length.FromPoints(160), Length.FromPoints(220));
            slide.Shapes.Shapes.AddAutoShape(PresetShape.Ellipse, box).Format.Fill = Fill.Solid(colors[i]);
        }

        _ = presentation.Slides.Add(presentation.Layouts[0]);
        return presentation;
    }

    private static void Run(Presentation presentation, string folder)
    {
        // Size.
        Slide slide = presentation.Slides[0];
        using RenderedImage atDpi = slide.RenderToImage();
        using RenderedImage atScale = slide.RenderToImage(new RasterOptions { Scale = 2 });
        using RenderedImage atWidth = slide.RenderToImage(new RasterOptions { Width = 320 });
        using RenderedImage fitted = slide.RenderToImage(new RasterOptions { Width = 300, Height = 300 });
        using RenderedImage stretched = slide.RenderToImage(new RasterOptions { Width = 300, Height = 300, PreserveAspectRatio = false });
        using RenderedImage capped = slide.RenderToImage(new RasterOptions { Scale = 2, MaxLongEdge = 1000 });

        // Background.
        using RenderedImage page = slide.RenderToImage(new RasterOptions { Background = RasterBackground.Page });
        using RenderedImage clear = slide.RenderToImage(new RasterOptions { Background = RasterBackground.Transparent });
        using RenderedImage tinted = slide.RenderToImage(new RasterOptions { Background = RasterBackground.Color, BackgroundColor = new ColorF(1f, 0.95f, 0.8f, 1f) });

        // Pixel formats and black and white.
        using RenderedImage gray = slide.RenderToImage(new RasterOptions { PixelFormat = RasterPixelFormat.Gray8 });
        using RenderedImage indexed = slide.RenderToImage(new RasterOptions { PixelFormat = RasterPixelFormat.Indexed8, IndexedDither = DitherKind.Bayer8x8 });
        using RenderedImage fax = slide.RenderToImage(new RasterOptions { PixelFormat = RasterPixelFormat.Indexed1, BlackWhite = BlackWhiteConversion.Otsu });

        // File formats.
        atWidth.Save(Path.Combine(folder, "slide.png"));
        ReadOnlyMemory<byte> jpeg = atWidth.Encode(RasterFormat.Jpeg);
        using var bmp = new FileStream(Path.Combine(folder, "slide.bmp"), FileMode.Create);
        atWidth.Save(bmp, RasterFormat.Bmp);
        atWidth.Save(Path.Combine(folder, "slide.webp"));
        using RenderedImage small = slide.RenderToImage(new RasterOptions { Format = RasterFormat.WebP, JpegQuality = 80 });
        ReadOnlyMemory<byte> lossy = small.Encode();

        // One file for each slide. Its stream belongs to the caller, who closes it when the next one is asked for and after the last.
        FileStream? file = null;
        presentation.SaveAsImages(
            page =>
            {
                file?.Dispose();
                return file = File.Create(Path.Combine(folder, $"slide{page.Index + 1}.png"));
            },
            new RasterOptions { Width = 640 },
            new RenderOptions { MaxDegreeOfParallelism = 4 });
        file?.Dispose();

        // Multi-page TIFF.
        using FileStream tiff = File.Create(Path.Combine(folder, "deck.tif"));
        presentation.SaveAsTiff(tiff, new TiffOptions { Compression = TiffOutputCompression.CcittGroup4, PixelFormat = RasterPixelFormat.Indexed1 });
        using var notes = new MemoryStream();
        presentation.SaveAsTiff(notes, new TiffOptions { Render = new RenderOptions { PageLayout = new NotesPageLayout() } });
        using var handouts = new MemoryStream();
        presentation.SaveAsTiff(handouts, new TiffOptions { Render = new RenderOptions { PageLayout = new HandoutPageLayout { Kind = HandoutKind.FourHorizontal } } });

        // Backend and diagnostics.
        var sink = new CollectingDiagnosticsSink();
        using RenderedImage managed = slide.RenderToImage(new RasterOptions
        {
            Backend = RasterBackendKind.Managed,
            PixelFormat = RasterPixelFormat.Rgb24,
            BackendOptions = RasterBackendOptions.Default with { Diagnostics = sink },
        });

        Assert.AreEqual((1280, 720), (atDpi.Width, atDpi.Height));
        Assert.AreEqual((1920, 1080), (atScale.Width, atScale.Height));
        Assert.AreEqual((320, 180), (atWidth.Width, atWidth.Height));
        Assert.AreEqual((300, 169), (fitted.Width, fitted.Height));
        Assert.AreEqual((300, 300), (stretched.Width, stretched.Height));
        Assert.AreEqual((1000, 563), (capped.Width, capped.Height));
        Assert.AreEqual(RasterBackendKind.Managed, managed.Backend);
        Assert.IsGreaterThan(0, jpeg.Length + lossy.Length + (int)notes.Length + (int)handouts.Length);
    }
}
