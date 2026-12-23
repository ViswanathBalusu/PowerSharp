// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.RegularExpressions;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Export.Web.Tests.Html5;

/// <summary>The groups of a slide that move on their own (T30.17.02).</summary>
[TestClass]
[Requirement("FR-WEB-161")]
public sealed partial class LayerSplitterTests
{
    public required TestContext TestContext { get; set; }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void OnlyAnimatedShapes_HaveAGroup_InTheOrderOfTheSlide()
    {
        using Presentation deck = Html5Deck.Create(3);
        _ = Html5Deck.Add(deck, 0, 2, Html5Deck.s_fadeIn);
        _ = Html5Deck.Add(deck, 0, 0, Html5Deck.s_fadeIn);

        string page = Html5Deck.Export(deck);

        ShapeCollection shapes = deck.Slides[0].Shapes.Shapes;
        CollectionAssert.AreEqual((string[])[Name(shapes[0]), Name(shapes[2])], LayerPattern().Matches(page).Select(static match => match.Groups[1].Value).ToArray());
        Assert.AreEqual(CountOf(page, "<g"), CountOf(page, "</g>"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void ASlideWithoutAnimation_IsThatOfTheStaticExport()
    {
        using Presentation deck = Html5Deck.Create(3);
        Assert.IsEmpty(LayerPattern().Matches(Html5Deck.Export(deck)));
        Assert.AreEqual(PicturePattern().Match(HtmlDeck.Export(deck)).Value, PicturePattern().Match(Html5Deck.Export(deck)).Value);
    }

    // Shapes that lie on each other, turned, half transparent, in a group and with text, look the same with groups for the animation.
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public async Task ASplitSlide_LooksLikeTheWholeOne()
    {
        CancellationToken ct = TestContext.CancellationToken;
        using Presentation deck = HtmlDeck.Create(["ABD\rFAB"]);
        ShapeCollection shapes = deck.Slides[0].Shapes.Shapes;
        for (int k = 0; k < 4; k++)
        {
            AutoShape shape = shapes.AddAutoShape(PresetShape.RoundRectangle, HtmlDeck.Box(60 + (90 * k), 60 + (50 * k), 200, 120));
            shape.Format.Fill = Fill.Solid(ColorSpec.FromSrgb((byte)(60 * k), 120, 200).WithAlpha(Primitives.Ratio.FromPercent(60)));
            shape.Transform = shape.Transform! with { Rotation = Primitives.Angle.FromDegrees(20 * k) };
        }

        var options = new Html5ExportOptions { Player = new Html5PlayerOptions { Controls = false } };
        string whole = Html5Deck.Export(deck, options);
        Paragraph(deck, 1);
        for (int k = 1; k < 5; k++)
        {
            _ = Html5Deck.Add(deck, 0, k, Html5Deck.s_spin);
        }

        string split = Html5Deck.Export(deck, options);

        // The paragraph has a group in that of its shape.
        Assert.HasCount(6, LayerPattern().Matches(split));
        RgbaImage expected = await CaptureAsync(whole, ct);
        RgbaImage actual = await CaptureAsync(split, ct);
        int differences = expected.Pixels.Zip(actual.Pixels).Count(static pair => Math.Abs(pair.First - pair.Second) > 2);
        Assert.AreEqual(0, differences);
    }

    // The slide without its script is the one after the last step.
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-160")]
    [Requirement("FR-WEB-179")]
    public async Task WithoutScript_ThePageHasTheLastStateOfEachSlide()
    {
        CancellationToken ct = TestContext.CancellationToken;
        using Presentation deck = Html5Deck.Create(3, 1);
        _ = Html5Deck.Add(deck, 0, 0, Html5Deck.s_fadeIn);
        _ = Html5Deck.Add(deck, 0, 1, Html5Deck.s_fadeOut);
        Html5Deck.Add(deck, 0, 2, Html5Deck.s_fadeIn).AfterAnimation = AfterAnimation.Dim(ColorSpec.FromSrgb(1, 2, 3));

        // The color comes with the next click.
        _ = Html5Deck.Add(deck, 0, 0, Html5Deck.s_spin);
        await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck), ct, hasScript: false);

        // The protocol still reads the page.
        const string Seen = "[...document.querySelectorAll('[data-layer]')].map(g=>getComputedStyle(g).visibility+' '+getComputedStyle(g.querySelector('path,rect')).fill).join('|')";
        Assert.AreEqual("visible rgb(0, 90, 200)|hidden rgb(40, 90, 200)|visible rgb(1, 2, 3)", await page.EvalAsync(Seen, ct));
        Assert.AreEqual("block block none", await page.EvalAsync("[...document.querySelectorAll('.ps-slide'),document.querySelector('.ps-bar')].map(e=>getComputedStyle(e).display).join(' ')", ct));
    }

    private static void Paragraph(Presentation deck, int paragraph)
    {
        _ = deck.Slides[0].GetOrCreateTiming().MainSequence.AddEffect(((AutoShape)deck.Slides[0].Shapes.Shapes[0]).TextBody!.Paragraphs[paragraph], Html5Deck.s_spin, EffectTrigger.OnClick);
    }

    private static async Task<RgbaImage> CaptureAsync(string markup, CancellationToken ct)
    {
        await using BrowserPage page = await BrowserPage.OpenAsync(markup, ct);
        return await page.CaptureAsync(ct);
    }

    private static string Name(Shape shape)
    {
        return "a1-" + shape.Id.ToString(CultureInfo.InvariantCulture);
    }

    private static int CountOf(string text, string part)
    {
        return Regex.Count(text, Regex.Escape(part) + "[ >]?");
    }

    [GeneratedRegex("<g data-layer=\"([^\"]*)\"")]
    private static partial Regex LayerPattern();

    [GeneratedRegex("<svg .*?</svg>", RegexOptions.Singleline)]
    private static partial Regex PicturePattern();
}
