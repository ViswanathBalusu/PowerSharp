// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.Formats;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Visual;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Rendering.Tests.Visual;

/// <summary>What a score of a fixture belongs to.</summary>
internal enum ScoreScope
{
    /// <summary>The whole page.</summary>
    Page,

    /// <summary>Every top-level shape that is not a label, with a margin for its shadow or its depth.</summary>
    Shape,
}

/// <summary>
/// A deck that a test makes, with committed pictures of its pages and, once somebody drew it with PowerPoint, the comparison with those. <c>corpus/visual/generated-decks.json</c> has an
/// entry for each deck; its <c>reference</c> is the tag of the archive of PowerPoint's pictures in the corpus, or null while there is none. With <c>POWERSHARP_VISUAL_OUT</c> set the deck is
/// written to that folder, for PowerPoint to open.
/// </summary>
/// <param name="Name">The name in the manifest and of the expected pictures.</param>
/// <param name="Folder">The folder of the test below <c>Visual</c>.</param>
/// <param name="Create">Makes the deck.</param>
/// <param name="MinimumSsim">The least similarity with PowerPoint that the requirement asks for.</param>
internal sealed record VisualFixture(string Name, string Folder, Func<Presentation> Create, double MinimumSsim)
{
    /// <summary>The names of shapes that only explain the others start with this.</summary>
    public const string Label = "label";

    private const string Manifest = "corpus/visual/generated-decks.json";

    /// <summary>Gets what the least similarity applies to.</summary>
    public ScoreScope Scope { get; init; } = ScoreScope.Page;

    /// <summary>Gets the kind of the pages: <c>slide</c>, <c>notes</c> or <c>handout</c>.</summary>
    public string PageKind { get; init; } = "slide";

    /// <summary>Gets how the pages are made, when their kind has more than one way.</summary>
    public PageLayoutOptions? Layout { get; init; }

    /// <summary>Gets the width of the committed pictures.</summary>
    public int Width { get; init; } = 960;

    /// <summary>Gets how far around a shape its picture goes, in points.</summary>
    public double Margin { get; init; } = 12;

    /// <summary>Gets the standard deviation of the blur of both pictures before a comparison with PowerPoint, in pixels at 1280 pixels a slide.</summary>
    public double Blur { get; init; }

    /// <summary>Gets how much more or less ink a shape may have than in PowerPoint, as a share, or <see langword="null"/> when nothing asks for it.</summary>
    public double? InkTolerance { get; init; }

    /// <summary>Gets how the names of the shapes start that are not compared with PowerPoint.</summary>
    public string? Ignored { get; init; }

    /// <summary>Loads the deck from the file that PowerPoint would open.</summary>
    public Presentation Load()
    {
        using Presentation deck = Create();
        using var stream = new MemoryStream();
        deck.Save(stream, DocumentFormat.Pptx);
        if (Environment.GetEnvironmentVariable("POWERSHARP_VISUAL_OUT") is { Length: > 0 } folder)
        {
            File.WriteAllBytes(Path.Combine(folder, Name + ".pptx"), stream.ToArray());
        }

        return Presentation.Load(stream.ToArray());
    }

    /// <summary>Draws a page with the fonts of the test set.</summary>
    public RgbaImage Render(Presentation deck, int page)
    {
        return Render(deck, page, Width, new RenderOptions { Fonts = TestFonts.Options });
    }

    /// <summary>Compares a page with its committed picture.</summary>
    public void AssertExpected(int page)
    {
        using Presentation deck = Load();
        ExpectedPictures.AssertMatches(Folder, string.Create(CultureInfo.InvariantCulture, $"{Name}-{page}"), Render(deck, page));
    }

    /// <summary>
    /// Compares every page with PowerPoint's picture of it. PowerPoint drew with the fonts of its computer, so this uses the installed ones. Without pictures the test is inconclusive.
    /// </summary>
    public void AssertLooksAsInPowerPoint(TestContext context)
    {
        Entry entry = Entries().Single(entry => entry.Name == Name);
        if (entry.Reference is not { } reference)
        {
            Assert.Inconclusive($"{Name}: no reference. Nobody drew the deck with PowerPoint yet; {Manifest} says how.");
            return;
        }

        using Presentation deck = Load();
        List<Score> scores = [];
        for (int page = 1; page <= entry.Pages; page++)
        {
            RgbaImage expected = ExpectedPictures.Decode(PowerPointRenders.ReferencePng(reference, page));
            scores.AddRange(Compare(deck, page, expected, Render(deck, page, expected.Width, new RenderOptions())));
        }

        IReadOnlyList<string> faults = Faults(scores, out string report);
        context.WriteLine(report);
        Assert.IsEmpty(faults, report);
    }

    /// <summary>Lists the faults of a page that is compared with another picture of it, the worst first.</summary>
    /// <param name="deck">The deck, for the places of its shapes.</param>
    /// <param name="page">The number of the page.</param>
    /// <param name="expected">The picture to compare with.</param>
    /// <param name="actual">The page.</param>
    /// <param name="report">The ten worst scores.</param>
    public IReadOnlyList<string> Faults(Presentation deck, int page, RgbaImage expected, RgbaImage actual, out string report)
    {
        return Faults(Compare(deck, page, expected, actual), out report);
    }

    private List<string> Faults(IReadOnlyList<Score> scores, out string report)
    {
        Score[] sorted = [.. scores.OrderBy(static score => score.Ssim)];
        report = $"{Name}, the worst:\n{string.Join('\n', sorted.Take(10))}";
        return [.. sorted.Where(score => score.Ssim < MinimumSsim || (InkTolerance is { } tolerance && Math.Abs(score.Ink - 1) > tolerance)).Select(static score => score.ToString())];
    }

    /// <summary>Gets the similarity of a page, or of each of its shapes.</summary>
    internal IReadOnlyList<Score> Compare(Presentation deck, int page, RgbaImage expected, RgbaImage actual)
    {
        Assert.AreEqual((expected.Width, expected.Height), (actual.Width, actual.Height));
        double sigma = Blur * expected.Width / 1280;
        (RgbaImage smoothExpected, RgbaImage smoothActual) = Blur > 0 ? (GaussianBlur.Apply(expected, sigma), GaussianBlur.Apply(actual, sigma)) : (expected, actual);
        if (Scope == ScoreScope.Page)
        {
            return [new Score($"page {page}", PowerSharp.Testing.Imaging.Ssim.Compute(smoothExpected, smoothActual), Ink(actual) / Ink(expected))];
        }

        List<Score> scores = [];
        foreach (Shape shape in Shapes(deck, page).Where(shape => Ignored is null || !shape.Name.StartsWith(Ignored, StringComparison.Ordinal)))
        {
            (int x, int y, int width, int height) = Area(deck, shape, expected);
            scores.Add(new Score(
                $"page {page}, {shape.Name}",
                PowerSharp.Testing.Imaging.Ssim.Compute(smoothExpected.Crop(x, y, width, height), smoothActual.Crop(x, y, width, height)),
                Ink(actual.Crop(x, y, width, height)) / Ink(expected.Crop(x, y, width, height))));
        }

        return scores;
    }

    // How dark a picture is; the paper is white.
    private static double Ink(RgbaImage image)
    {
        return PowerSharp.Testing.Imaging.Ssim.Luma(image).Sum(static luma => 255 - luma);
    }

    /// <summary>The shapes of a slide that are not labels.</summary>
    public static IEnumerable<Shape> Shapes(Presentation deck, int page)
    {
        return deck.Slides[page - 1].Shapes.Shapes.Where(static shape => !shape.Name.StartsWith(Label, StringComparison.Ordinal));
    }

    /// <summary>The pixels of a shape with the margin, inside of the picture.</summary>
    public (int X, int Y, int Width, int Height) Area(Presentation deck, Shape shape, RgbaImage image)
    {
        double scale = image.Width / deck.SlideSize.Width.ToPoints();
        ShapeFrame frame = shape.GetEffectiveFrame().Value;
        int left = Math.Max(0, (int)((frame.Offset.X.ToPoints() - Margin) * scale));
        int top = Math.Max(0, (int)((frame.Offset.Y.ToPoints() - Margin) * scale));
        int right = Math.Min(image.Width, (int)Math.Ceiling(((frame.Offset.X + frame.Extent.Width).ToPoints() + Margin) * scale));
        int bottom = Math.Min(image.Height, (int)Math.Ceiling(((frame.Offset.Y + frame.Extent.Height).ToPoints() + Margin) * scale));
        return (left, top, right - left, bottom - top);
    }

    /// <summary>The decks of the manifest.</summary>
    public static IReadOnlyList<Entry> Entries()
    {
        using var json = JsonDocument.Parse(File.ReadAllBytes(RepositoryFiles.Path(Manifest)));
        return
        [
            .. json.RootElement.GetProperty("decks").EnumerateArray().Select(static deck => new Entry(
                deck.GetProperty("name").GetString()!, deck.GetProperty("test").GetString()!, deck.GetProperty("pages").GetInt32(), deck.GetProperty("minimumSsim").GetDouble(), deck.GetProperty("reference").GetString())),
        ];
    }

    private RgbaImage Render(Presentation deck, int page, int width, RenderOptions options)
    {
        var renderer = new ManagedRasterVisualRenderer(_ => deck, Layout is null ? options : options with { PageLayout = Layout });
        return renderer.Render(new VisualPage("powersharp-generated/" + Name, PageKind, page), new VisualSettings(width, 96, "color"));
    }

    internal sealed record Score(string Name, double Ssim, double Ink)
    {
        public override string ToString()
        {
            return string.Create(CultureInfo.InvariantCulture, $"{Name}: SSIM {Ssim:0.0000}, ink {Ink:0.00}");
        }
    }

    /// <summary>A deck of the manifest.</summary>
    /// <param name="Name">The name of the fixture.</param>
    /// <param name="Test">The class that makes it.</param>
    /// <param name="Pages">The number of its pages.</param>
    /// <param name="MinimumSsim">The least similarity with PowerPoint.</param>
    /// <param name="Reference">The tag of PowerPoint's pictures without <c>feature:</c> and <c>-reference</c>, or <see langword="null"/>.</param>
    public sealed record Entry(string Name, string Test, int Pages, double MinimumSsim, string? Reference);
}
