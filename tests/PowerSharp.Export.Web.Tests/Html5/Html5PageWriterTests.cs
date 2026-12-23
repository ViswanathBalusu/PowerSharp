// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Animation;
using PowerSharp.Rendering.Export;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Transitions;

namespace PowerSharp.Export.Web.Tests.Html5;

/// <summary>The page of the HTML5 export (T30.17.01).</summary>
[TestClass]
public sealed partial class Html5PageWriterTests
{
    // Texts that end elements, attributes, scripts, styles and comments.
    private const string Evil = "</script><script>window.evil=1</script>\"'><img src=x onerror=\"window.evil=2\"><!--]]></style>${window.evil=3}";

    public required TestContext TestContext { get; set; }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-WEB-160")]
    public void ASingleFile_NeedsNoOther()
    {
        using Presentation deck = CreateDeck();
        string page = Html5Deck.Export(deck, null, out WebExportResult result);

        // Everything that names a resource is a fragment, a data URL or a namespace.
        foreach (Match match in ReferencePattern().Matches(page[..page.LastIndexOf("<script>", StringComparison.Ordinal)]))
        {
            string address = match.Groups[1].Value;
            Assert.IsTrue(address.StartsWith('#') || address.StartsWith("data:", StringComparison.Ordinal) || address.StartsWith("https://example.org/", StringComparison.Ordinal), address);
        }

        Assert.IsEmpty(result.Files.Where(static file => file != "index.html"));
        Assert.AreEqual("html5", result.Summary.Format);
        HtmlDeck.AssertAllowed(page, result.ContentSecurityPolicy);
        Assert.Contains("default-src 'none'", result.ContentSecurityPolicy);
        Assert.DoesNotContain("unsafe-inline", result.ContentSecurityPolicy);
        Assert.DoesNotContain("unsafe-eval", result.ContentSecurityPolicy);

        // The policy holds for everything after it.
        Assert.IsLessThan(page.IndexOf("<style", StringComparison.Ordinal), page.IndexOf("http-equiv=\"Content-Security-Policy\"", StringComparison.Ordinal));
        Assert.Contains("http-equiv=\"Content-Security-Policy\"", page);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-WEB-160")]
    public void WithFiles_ThePageRefersToThem()
    {
        using Presentation deck = CreateDeck();
        _ = deck.Slides[0].Shapes.Shapes.AddAudio(new byte[] { 1 }, HtmlDeck.Box(0, 0, 20, 20), "audio/mpeg");
        var output = new MemoryExportOutput();
        WebExportResult result = deck.SaveAsHtml5(output, new Html5ExportOptions { Rendering = HtmlDeck.Hermetic(), Resources = HtmlResourceMode.Link, Player = new Html5PlayerOptions { ExternalScript = true } });

        CollectionAssert.AreEquivalent(output.Files.Keys.ToArray(), result.Files.ToArray());
        Assert.IsGreaterThan(2, result.Files.Count);
        string page = Encoding.UTF8.GetString(output.Files["index.html"].Span);
        foreach (string file in result.Files.Where(static file => file != "index.html"))
        {
            Assert.Contains("\"" + file + "\"", page);
        }

        Assert.DoesNotContain("Content-Security-Policy", page);
    }

    [TestMethod]
    [TestCategory(TestCategories.Determinism)]
    public void TwoExports_AreTheSame()
    {
        using Presentation deck = CreateDeck();
        Assert.AreEqual(Html5Deck.Export(deck), Html5Deck.Export(deck));
    }

    // SR-WEB-040 and following: a deck cannot put script or markup into the page, and none of its links runs one.
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("SR-WEB-040")]
    [Requirement("TR-WEB-013")]
    public async Task AHostileDeck_StaysText()
    {
        CancellationToken ct = TestContext.CancellationToken;
        using Presentation deck = HtmlDeck.Create([Evil, "A"], [Evil]);
        deck.Properties.Core.Title = Evil;
        ShapeCollection shapes = deck.Slides[0].Shapes.Shapes;
        shapes[0].Name = Evil;
        shapes[0].AltText = Evil;
        shapes[1].ClickAction = Hyperlink.ToUrl("javascript:window.evil=4", allowUnsafeScheme: true) with { Tooltip = Evil };
        deck.Slides[1].Shapes.Shapes[0].ClickAction = Hyperlink.ToUrl("data:text/html," + Evil, allowUnsafeScheme: true);
        deck.Slides[0].EnsureNotes().Text = Evil;
        InteractiveSequence sequence = deck.Slides[0].GetOrCreateTiming().AddInteractiveSequence(shapes[0]);
        _ = sequence.AddEffect(shapes[1], Html5Deck.s_fadeIn, EffectTrigger.OnClick);
        _ = Html5Deck.Add(deck, 0, 0, Html5Deck.s_fadeIn);

        string markup = Html5Deck.Export(deck, new Html5ExportOptions { Notes = new HtmlNotesOptions(HtmlSidePlacement.Below, HtmlSidePlacement.None, true) });
        Assert.DoesNotContain("javascript:", markup);
        Assert.AreEqual(2, Regex.Count(markup, "<script"));
        await using BrowserPage page = await BrowserPage.OpenAsync(markup, ct);
        foreach (string key in (string[])["s", "ArrowRight", "ArrowRight", "ArrowLeft", "Home"])
        {
            await page.KeyAsync(key, ct);
            await page.TickAsync(500, ct);
        }

        await page.ClickAsync(".ps-current .ps-trigger", ct);
        const string Foreign = "document.querySelectorAll('img,iframe,object,embed,script:not([type]):not(:last-of-type),[onerror],[onclick],[onload],a[href^=javascript],a[href^=data]').length";
        Assert.AreEqual("undefined 0", await page.EvalAsync("typeof window.evil+' '+" + Foreign, ct));
        Assert.AreEqual(Evil, await page.EvalAsync("document.querySelector('.ps-trigger').ariaLabel", ct));
    }

    // The policy of the page itself stops what is not from the export.
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public async Task ThePolicyOfThePage_IsInForce()
    {
        CancellationToken ct = TestContext.CancellationToken;
        using Presentation deck = Html5Deck.Create(1);
        BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck), ct);
        const string Try = "(()=>{const s=document.createElement('script');s.textContent='window.evil=1';document.body.append(s);const b=document.createElement('button');b.setAttribute('onclick','window.evil=2');document.body.append(b);b.click();return typeof window.evil;})()";
        Assert.AreEqual("undefined", await page.EvalAsync(Try, ct));
        AssertFailedException reported = await Assert.ThrowsExactlyAsync<AssertFailedException>(async () => await page.DisposeAsync());
        Assert.Contains("Content Security Policy", reported.Message);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Options_AreChecked()
    {
        using Presentation deck = Html5Deck.Create(1);
        using var stream = new MemoryStream();
        _ = Assert.ThrowsExactly<ArgumentException>(() => deck.SaveAsHtml5(stream, new Html5ExportOptions { Player = new Html5PlayerOptions { ExternalScript = true } }));
        _ = Assert.Throws<ArgumentException>(() => deck.SaveAsHtml5(stream, new Html5ExportOptions { Player = null! }));
        _ = Assert.Throws<ArgumentException>(() => deck.SaveAsHtml5(stream, new Html5ExportOptions { Media = null! }));
        _ = Assert.Throws<ArgumentException>(() => deck.SaveAsHtml5(stream, new Html5ExportOptions { Resources = (HtmlResourceMode)9 }));
        Assert.AreEqual(0, stream.Length);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void WithoutAnimations_ThePageHasTheLastState()
    {
        using Presentation deck = CreateDeck();
        System.Text.Json.Nodes.JsonNode slide = Html5Deck.ReadData(Html5Deck.Export(deck, new Html5ExportOptions { AnimateShapes = false, AnimateTransitions = false }))["slides"]![0]!;
        Assert.AreEqual("[] null [{\"effects\":[]}] []", slide["initial"]!.ToJsonString() + " " + (slide["transition"]?.ToJsonString() ?? "null") + " " + slide["steps"]!.ToJsonString() + " " + slide["triggers"]!.ToJsonString());
    }

    // NFR-WEB-002: 50 slides in 3 s on the reference machine. The bound here only finds a change of the order.
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("NFR-WEB-002")]
    public void FiftySlides_AreFast()
    {
        using Presentation deck = Html5Deck.Create([.. Enumerable.Repeat(3, 50)]);
        for (int i = 0; i < 50; i++)
        {
            for (int k = 0; k < 3; k++)
            {
                _ = Html5Deck.Add(deck, i, k, Html5Deck.s_flyIn);
            }
        }

        _ = Html5Deck.Export(deck);
        var watch = Stopwatch.StartNew();
        string page = Html5Deck.Export(deck);
        TestContext.WriteLine($"{watch.ElapsedMilliseconds} ms, {page.Length} characters");
        Assert.IsLessThan(30_000, watch.ElapsedMilliseconds);
    }

    private static Presentation CreateDeck()
    {
        Presentation deck = Html5Deck.Create(2, 1);
        _ = Html5Deck.Add(deck, 0, 0, Html5Deck.s_flyIn);
        deck.Slides[1].GetOrCreateTransition().Set(TransitionKind.Push);
        deck.Slides[0].Shapes.Shapes[1].ClickAction = Hyperlink.ToUrl("https://example.org/");
        return deck;
    }

    [GeneratedRegex("(?: href| src| poster| xlink:href)=\"([^\"]*)\"")]
    private static partial Regex ReferencePattern();
}
