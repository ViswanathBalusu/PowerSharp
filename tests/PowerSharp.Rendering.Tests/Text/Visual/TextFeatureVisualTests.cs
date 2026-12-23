// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Tests.Visual;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Visual;

namespace PowerSharp.Rendering.Tests.Text.Visual;

/// <summary>
/// Hyperlinks, highlight, empty paragraphs of lists, fields, gradient text and empty placeholders against PowerPoint (spec 11 TR-TXT-016). The deck and the renders come from
/// <c>corpus/visual/text/New-TextFeatureDeck.ps1</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-TXT-016")]
[Requirement("RR-TXT-002")]
[Requirement("RR-TXT-009")]
[Requirement("RR-TXT-015")]
public sealed class TextFeatureVisualTests
{
    private const string Feature = "text-visual-features";
    private const int SlideCount = 7;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void Slides_MeetTheThresholdsOfTheHarness()
    {
        using Presentation deck = PowerPointRenders.Deck(Feature);
        Assert.AreEqual(SlideCount, deck.Slides.Count);
        using var folder = new TestTempDirectory();
        var baselines = BaselineStore.Open(folder.Path, Path.Combine(folder.Path, "store"));
        VisualSettings settings = new(PowerPointRenders.Width, 96, "color");
        VisualPage[] pages = [.. Enumerable.Range(1, SlideCount).Select(static number => new VisualPage("team-authored/" + Feature, "slide", number))];
        foreach (VisualPage page in pages)
        {
            baselines.Record(new BaselineEntry
            {
                Corpus = page.Corpus,
                PageKind = page.PageKind,
                PageIndex = page.PageIndex,
                Renderer = BaselineManifest.PowerPoint,
                RendererVersion = "16.0",
                RendererBuild = "20625",
                Settings = settings,
                Sha256 = baselines.PutImage(PowerPointRenders.ReferencePng(Feature, page.PageIndex)),
            });
        }

        string output = Path.Combine(TestContext.TestRunResultsDirectory ?? folder.Path, "text-visual");
        VisualResults results = new VisualHarness(baselines, [new SlideRenderer(deck)], new VisualHarnessOptions { Settings = settings, OutputDirectory = output }).Run(pages);

        string scores = string.Join("; ", results.Pages.Select(static page => $"{page.Page} {page.Baselines[0].Metrics}{page.Message}"));
        TestContext.WriteLine(scores);
        Assert.IsTrue(results.Pages.All(static page => page.Baselines is [{ Kind: "truth", Metrics: not null }]), scores);
        Assert.IsTrue(results.Passed, string.Join(" ", results.SubsetFailures) + " " + scores);
    }

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    [DataRow(1, DisplayName = "plain text")]
    [DataRow(2, DisplayName = "hyperlinks")]
    [DataRow(3, DisplayName = "highlight")]
    [DataRow(4, DisplayName = "empty paragraphs of a list")]
    [DataRow(5, DisplayName = "fields")]
    [DataRow(6, DisplayName = "gradient text")]
    [DataRow(7, DisplayName = "empty placeholders")]
    public void EveryWord_LooksAsInPowerPoint(int number)
    {
        using Presentation deck = PowerPointRenders.Deck(Feature);

        IReadOnlyList<TextInkWord> words = TextInk.Compare(PowerPointRenders.Reference(Feature, number), null, PowerPointRenders.Render(deck.Slides[number - 1]), null);

        IReadOnlyList<string> faults = PowerPointRenders.FindTextFaults(words, PowerPointRenders.MedianTextLimits);
        Assert.IsEmpty(faults, string.Join('\n', faults));
    }

    // The comparison must be able to fail: each of these is a fault that a reader would see.
    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    [DataRow(1, "size")]
    [DataRow(1, "bold")]
    [DataRow(1, "font")]
    [DataRow(1, "color")]
    [DataRow(2, "color")]
    [DataRow(3, "highlight")]
    [DataRow(4, "size")]
    [DataRow(6, "color")]
    public void AFault_IsFound(int number, string fault)
    {
        using Presentation deck = PowerPointRenders.Deck(Feature);
        Slide slide = deck.Slides[number - 1];
        foreach (RunProperties run in slide.Shapes.Shapes.OfType<AutoShape>().Where(static shape => shape.TextBody is not null).SelectMany(static shape => shape.TextBody!.Paragraphs).SelectMany(static paragraph => paragraph.Runs).Select(static run => run.Properties))
        {
            switch (fault)
            {
                case "size":
                    run.Size = run.Size is { } size ? Length.FromPoints(size.ToPoints() + 1) : null;
                    break;
                case "bold":
                    run.Bold = run.Bold != true;
                    break;
                case "font":
                    run.Latin = new TextFont("Verdana");
                    break;
                case "highlight":
                    run.Highlight = null;
                    break;
                default:
                    run.Fill = Fill.Solid(ColorSpec.FromSrgb(0xC0, 0x40, 0x00));
                    run.ClickHyperlink = null;
                    break;
            }
        }

        IReadOnlyList<TextInkWord> words = TextInk.Compare(PowerPointRenders.Reference(Feature, number), null, PowerPointRenders.Render(slide), null);

        Assert.IsNotEmpty(PowerPointRenders.FindTextFaults(words, PowerPointRenders.MedianTextLimits));
    }

    private sealed class SlideRenderer(Presentation deck) : IPageRenderer
    {
        public bool CanRender(VisualPage page)
        {
            return page.PageKind == "slide";
        }

        public RgbaImage Render(VisualPage page, VisualSettings settings)
        {
            return PowerPointRenders.Render(deck.Slides[page.PageIndex - 1]);
        }
    }
}
