// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Testing;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Testing.Visual.Pages;

/// <summary>
/// The pages of the visual suites of the PDF and XPS exporters (T27.24.01, T28.12.01), drawn with the managed rasterizer: the decks of the visual corpus and the conformance scenes of the
/// display list. The XPS tests compile this file too.
/// </summary>
internal static partial class VisualPages
{
    /// <summary>The resolution of RR-PDF-001 and RR-XPS-001.</summary>
    public const int Dpi = 150;

    // The corpus has thousands of slides, so each deck gives some, evenly spread.
    private const int SlidesPerDeck = 10;
    private const string FeatureTag = "feature:";
    private const string ReferenceSuffix = "-reference";

    /// <summary>Gets the decks of the visual corpus that are in the cache; the test is inconclusive when there are none.</summary>
    public static IReadOnlyList<CorpusFile> RequireDecks()
    {
        CorpusFile[] files = [.. Corpus.Corpus.Default.Files.SelectMany(static file => file.Tags)
            .Where(static tag => tag.StartsWith(FeatureTag, StringComparison.Ordinal) && tag.EndsWith(ReferenceSuffix, StringComparison.Ordinal))
            .Select(static tag => tag[..^ReferenceSuffix.Length]).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .SelectMany(static feature => Corpus.Corpus.Query(feature)).Where(static file => file.IsCached && file.Format == "pptx").DistinctBy(static file => file.Id)];
        if (files.Length == 0)
        {
            Assert.Inconclusive("The corpus cache has no deck of the visual corpus. Run: " + Corpus.Corpus.FetchCommand);
        }

        return files;
    }

    /// <summary>Gets the one-based numbers of the slides that are compared, with the first and the last slide.</summary>
    public static int[] Sample(int slides)
    {
        return slides <= SlidesPerDeck ? [.. Enumerable.Range(1, slides)] : [.. Enumerable.Range(0, SlidesPerDeck).Select(i => 1 + (i * (slides - 1) / (SlidesPerDeck - 1)))];
    }

    /// <summary>Gets the rendering options of both sides: the fonts of the test set and a fixed time.</summary>
    public static RenderOptions Rendering(RenderOptions options)
    {
        return options with { Fonts = TestFonts.Options, Time = new TestClock() };
    }

    /// <summary>Draws a slide.</summary>
    /// <param name="deck">The deck.</param>
    /// <param name="number">The one-based number of the slide.</param>
    public static RgbaImage Draw(Presentation deck, int number)
    {
        int width = (int)Math.Round(deck.SlideSize.Width.ToPoints() * Dpi / 72);
        using RenderedImage image = deck.RenderPages(PageSelection.Slides(number - 1), new RasterOptions { Width = width }, Rendering(new RenderOptions())).Single();
        RasterImage pixels = image.Pixels;
        Assert.AreEqual(PixelFormat.Rgba32, pixels.PixelFormat);
        var copy = new RgbaImage(pixels.Width, pixels.Height);
        for (int y = 0; y < pixels.Height; y++)
        {
            pixels.GetRowSpan(y)[..(4 * pixels.Width)].CopyTo(copy.Pixels.AsSpan(4 * pixels.Width * y));
        }

        return copy;
    }

    /// <summary>Creates a deck with what the conformance scenes do not have: emoji, text that a picture fills, an EMF and a WMF.</summary>
    public static Presentation CreateFixture()
    {
        var deck = Presentation.Create();
        for (int i = 0; i < 3; i++)
        {
            deck.Slides.Add(deck.Layouts[^1]).Shapes.Shapes.Clear();
        }

        AddText(deck.Slides[0], "Launch \U0001F680 done \U0001F44D\U0001F600", Fill.Solid(ColorSpec.FromSrgb(0x20, 0x30, 0x60)));
        using var picture = RasterImage.Create(64, 64, PixelFormat.Rgb24);
        for (int y = 0; y < picture.Height; y++)
        {
            Span<byte> row = picture.GetRowSpan(y);
            for (int x = 0; x < picture.Width; x++)
            {
                row[3 * x] = (byte)(x * 3);
                row[(3 * x) + 1] = (byte)(y * 3);
                row[(3 * x) + 2] = 128;
            }
        }

        using var file = new MemoryStream();
        picture.Encode(file, new PngEncoderOptions());
        AddText(deck.Slides[1], "FILLED", new PictureFill(new Blip(deck.Images.Add(file.ToArray()).Reference), RelativeRect.None, new StretchMode(RelativeRect.None)));
        _ = deck.Slides[2].Shapes.Shapes.AddPicture(deck.Images.Add(TestMetafile.Create()).Reference, Box(60, 80, 400, 200), PictureFit.Stretch);
        _ = deck.Slides[2].Shapes.Shapes.AddPicture(deck.Images.Add(TestMetafile.CreateWmf()).Reference, Box(500, 80, 400, 200), PictureFit.Stretch);
        return deck;
    }

    /// <summary>Gets the conformance scenes, all of them, and how each is compared; see <see cref="SceneViews"/>.</summary>
    /// <param name="report">Receives the resolution and the reason of the scenes that are not drawn at <see cref="Dpi"/>.</param>
    public static IEnumerable<(ConformanceSceneInfo Info, SceneView View)> Scenes(ViewerReport report)
    {
        foreach (ConformanceSceneInfo info in ConformanceScenes.All)
        {
            SceneView view = SceneViews.Of(info.Name);
            if (view.Dpi != Dpi)
            {
                string pictures = view.Enlarge == 1 ? string.Empty : FormattableString.Invariant($", pictures of {view.Enlarge} times the pixels");
                report.Note(info.Name, FormattableString.Invariant($"{view.Dpi} DPI{pictures}: {view.Reason}"));
            }

            yield return (info, view);
        }
    }

    /// <summary>Loads a conformance scene.</summary>
    /// <param name="info">The entry of the scene.</param>
    /// <param name="blobs">Receives the pictures of the scene.</param>
    /// <param name="enlarge">How many pixels each pixel of the pictures becomes in both directions. The pictures look the same, but less is left for the resampling of a viewer.</param>
    /// <param name="files">Receives the files of the pictures, for an export that takes them from a deck.</param>
    /// <remarks>The scenes give the bounds of their layers in the space around the layer, but the hint is in page space, so an export would cut the layers. They are left out.</remarks>
    public static DisplayList Load(ConformanceSceneInfo info, BlobStore blobs, int enlarge = 1, ICollection<byte[]>? files = null)
    {
        ConformanceScene scene = ConformanceScenes.Load(info.Name);
        string text = DisplayListTextWriter.ToText(scene.List);
        foreach ((BlobId id, ReadOnlyMemory<byte> asset) in scene.Assets)
        {
            byte[] file = enlarge != 1 && text.Contains(id + " format Png", StringComparison.Ordinal) ? TestPng.Write(Enlarge(TestPng.Read(asset.Span), enlarge)) : asset.ToArray();
            files?.Add(file);
            text = text.Replace(id.ToString(), blobs.Add(file).ToString(), StringComparison.Ordinal);
        }

        if (enlarge != 1)
        {
            text = PictureSize().Replace(text, match => string.Join(' ', match.Value.Split(' ').Select(word => int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? (value * enlarge).ToString(CultureInfo.InvariantCulture) : word)));
        }

        bool cutsLayers = info.Category == "composite" && !info.Name.Contains("glyphs", StringComparison.Ordinal);
        return cutsLayers || enlarge != 1 ? DisplayListTextReader.Read(cutsLayers ? LayerBounds().Replace(text, "$1") : text) : scene.List;
    }

    /// <summary>Gets the reader of the pictures of a scene.</summary>
    public static ImageMaterializer Pictures(BlobStore blobs)
    {
        return new ImageMaterializer(new ImageMaterializerOptions { Blobs = blobs, Rasterizer = new ManagedRasterBackend(), PlaceholderForUndecodable = false });
    }

    /// <summary>Draws a display list over white.</summary>
    public static RgbaImage Draw(DisplayList list, ImageMaterializer pictures, int dpi = Dpi)
    {
        var backend = new ManagedRasterBackend(new RasterBackendOptions { ImageMaterializer = pictures });
        using RasterIsland island = backend.Render(IslandRequest.ForPage(list, new RectangleF(0, 0, list.PageSize.Width, list.PageSize.Height), dpi), CancellationToken.None);
        int row = 4 * island.PixelSize.Width;
        byte[] pixels = new byte[row * island.PixelSize.Height];
        for (int y = 0; y < island.PixelSize.Height; y++)
        {
            island.Image.Pixels.Slice(y * island.Image.Stride, row).CopyTo(pixels.AsSpan(y * row));
        }

        return RgbaImage.FromPremultiplied(island.PixelSize.Width, island.PixelSize.Height, pixels).Over(255);
    }

    private static RgbaImage Enlarge(RgbaImage picture, int factor)
    {
        var result = new RgbaImage(picture.Width * factor, picture.Height * factor);
        for (int y = 0; y < result.Height; y++)
        {
            for (int x = 0; x < result.Width; x++)
            {
                picture.Pixels.AsSpan(4 * (((y / factor) * picture.Width) + (x / factor)), 4).CopyTo(result.Pixels.AsSpan(4 * ((y * result.Width) + x)));
            }
        }

        return result;
    }

    private static void AddText(Slide slide, string text, Fill fill)
    {
        AutoShape shape = slide.Shapes.Shapes.AddTextBox(Box(60, 80, 840, 300), "text");
        shape.TextBody!.Paragraphs[0].RemoveItemAt(0);
        _ = shape.TextBody.Paragraphs[0].AppendRun(text, new RunProperties { Size = Length.FromPoints(80), Bold = true, Fill = fill });
    }

    private static Rect2D Box(double x, double y, double width, double height)
    {
        return new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(width), Length.FromPoints(height));
    }

    [GeneratedRegex(@"^(\s*PushLayer .*) bounds \([^)]*\)", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex LayerBounds();

    [GeneratedRegex(@"(?<=format Png )size \d+ \d+(?: dpi \d+ \d+)?", RegexOptions.CultureInvariant)]
    private static partial Regex PictureSize();
}
