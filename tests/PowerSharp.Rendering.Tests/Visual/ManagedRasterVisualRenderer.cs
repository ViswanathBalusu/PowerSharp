// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Graphics.Debug;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Visual;

namespace PowerSharp.Rendering.Tests.Visual;

/// <summary>
/// Draws the slides, notes pages and handouts of presentations for the visual harness with the managed raster backend (T25.15.01): the whole page, antialiased, eight bits per channel in sRGB,
/// with a fixed clock (RR-TST-001, RR-TST-002).
/// </summary>
/// <param name="find">Gives the presentation of a corpus ID, or <see langword="null"/>. The renderer does not own it.</param>
/// <param name="options">How pages are built; the fonts are what a test chooses, <see cref="PowerSharp.Testing.Fonts.TestFonts.Options"/> unless the baseline comes from elsewhere.</param>
internal sealed class ManagedRasterVisualRenderer(Func<string, Presentation?> find, RenderOptions options) : IPageRenderer
{
    // The font substitution of the text engine; the resolver reports it once for each family and session.
    private const string FontSubstituted = "PS1203";

    private Built? _last;

    public bool CanRender(VisualPage page)
    {
        return page.PageKind is "slide" or "notes" or "handout" && find(page.Corpus) is not null;
    }

    public RgbaImage Render(VisualPage page, VisualSettings settings)
    {
        return Build(page, settings).Image;
    }

    public string? GetDisplayList(VisualPage page, VisualSettings settings)
    {
        return Build(page, settings).DisplayList;
    }

    public IReadOnlyList<PageElement> GetElements(VisualPage page, VisualSettings settings)
    {
        return Build(page, settings).Elements;
    }

    public IReadOnlyList<string> GetMissingFonts(VisualPage page, VisualSettings settings)
    {
        return Build(page, settings).MissingFonts;
    }

    /// <summary>Copies the pixels of an image, which are straight already.</summary>
    internal static RgbaImage Copy(RasterImage image)
    {
        Assert.AreEqual(PixelFormat.Rgba32, image.PixelFormat);
        RgbaImage copy = new(image.Width, image.Height);
        for (int y = 0; y < image.Height; y++)
        {
            image.GetRowSpan(y)[..(4 * image.Width)].CopyTo(copy.Pixels.AsSpan(4 * image.Width * y));
        }

        return copy;
    }

    // The harness asks for the scene, the picture and the elements of one page after each other.
    private Built Build(VisualPage page, VisualSettings settings)
    {
        if (_last is { } last && last.Page == page && last.Settings == settings)
        {
            return last;
        }

        Presentation presentation = find(page.Corpus) ?? throw new InvalidOperationException($"There is no presentation {page.Corpus}.");
        var sink = new RecordingDiagnosticsSink();
        RenderOptions own = options with
        {
            Diagnostics = sink,
            Time = new TestClock(),
            PageLayout = page.PageKind switch
            {
                "notes" => options.PageLayout as NotesPageLayout ?? new NotesPageLayout(),
                "handout" => options.PageLayout as HandoutPageLayout ?? new HandoutPageLayout(),
                _ => SlidePageLayout.Default,
            },
            ColorMode = settings.ColorMode switch
            {
                "grayscale" => OutputColorMode.Grayscale,
                "black-white" => OutputColorMode.BlackAndWhite,
                _ => OutputColorMode.Color,
            },
        };
        using var session = RenderSession.Create(presentation, own);
        IReadOnlyList<PageRef> pages = session.GetPages(PageSelection.AllSlides with { IncludeHidden = true });
        if (page.PageIndex > pages.Count)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"{page.Corpus} has {pages.Count} pages of the kind {page.PageKind}."));
        }

        ScenePage scene = session.BuildPage(pages[page.PageIndex - 1]);
        var backend = new ManagedRasterBackend(new RasterBackendOptions { ImageMaterializer = session.ImageMaterializer, Diagnostics = sink });
        using RenderedImage image = backend.Render(scene.DisplayList, new RasterOptions { Width = settings.Width });
        float scale = image.Width / scene.DisplayList.PageSize.Width;
        PageElement[] elements = [.. scene.Metrics.Elements.Select(element => Place(element, scale))];
        string[] missing = [.. sink.Diagnostics
            .Where(static diagnostic => diagnostic.Code.ToString() == FontSubstituted)
            .Select(static diagnostic => diagnostic.Arguments.First(static argument => argument.Key == "requested").Value)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];
        return _last = new Built(page, settings, Copy(image.Pixels), DisplayListTextWriter.ToText(scene.DisplayList), elements, missing);
    }

    private static PageElement Place(ElementMetrics element, float scale)
    {
        int left = Pixel(Math.Floor(element.VisualBounds.Left * scale));
        int top = Pixel(Math.Floor(element.VisualBounds.Top * scale));
        return new PageElement(element.Ref.ToString(), left, top, Pixel(Math.Ceiling(element.VisualBounds.Right * scale)) - left, Pixel(Math.Ceiling(element.VisualBounds.Bottom * scale)) - top);

        // Far enough outside of every image, and the differences still fit.
        static int Pixel(double value)
        {
            return (int)Math.Clamp(value, -1_000_000, 1_000_000);
        }
    }

    private sealed record Built(VisualPage Page, VisualSettings Settings, RgbaImage Image, string DisplayList, IReadOnlyList<PageElement> Elements, IReadOnlyList<string> MissingFonts);
}
