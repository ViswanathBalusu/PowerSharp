// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Animation;
using PowerSharp.Export.Web.Html5;
using PowerSharp.Rendering.Export;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Transitions;

namespace PowerSharp.Export.Web.Tests.Html5;

/// <summary>Steps, time, triggers and links of the player (T30.16.01), with a clock that the tests move.</summary>
[TestClass]
[TestCategory(TestCategories.Slow)]
public sealed class PlayerStepTests
{
    // The slide and step that the address has, and what is shown of the first shape of the first slide.
    private const string Place = "location.hash.slice(1)";

    public required TestContext TestContext { get; set; }

    private CancellationToken Ct => TestContext.CancellationToken;

    private static string Opacity(Presentation deck, int slide, int shape)
    {
        string layer = string.Create(CultureInfo.InvariantCulture, $"a{slide + 1}-{deck.Slides[slide].Shapes.Shapes[shape].Id}");
        return "(()=>{const s=getComputedStyle(document.querySelector('[data-layer=\"" + layer + "\"]'));return s.visibility==='hidden'?'hidden':String(Math.round(s.opacity*100)/100);})()";
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-169")]
    public async Task Keys_StepThroughTheEffectsAndTheSlides()
    {
        using Presentation deck = Html5Deck.Create(2, 1);
        _ = Html5Deck.Add(deck, 0, 0, Html5Deck.s_fadeIn);
        _ = Html5Deck.Add(deck, 0, 1, Html5Deck.s_fadeIn, EffectTrigger.AfterPrevious);
        await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck), Ct);
        string first = Opacity(deck, 0, 0);
        string second = Opacity(deck, 0, 1);
        Assert.AreEqual("slide=1&step=0 hidden", await page.EvalAsync(Place + "+' '+" + first, Ct));

        await page.KeyAsync("ArrowRight", Ct);
        await page.TickAsync(250, Ct);
        Assert.AreEqual("slide=1&step=1 0.5 hidden", await page.EvalAsync(Place + "+' '+" + first + "+' '+" + second, Ct));
        await page.TickAsync(500, Ct);
        Assert.AreEqual("1 0.5", await page.EvalAsync(first + "+' '+" + second, Ct));

        // A step that is still running ends at once, and the show goes on.
        await page.KeyAsync("ArrowRight", Ct);
        Assert.AreEqual("slide=2&step=0 block none", await page.EvalAsync(Place + "+' '+[...document.querySelectorAll('.ps-slide')].reverse().map(s=>getComputedStyle(s).display).join(' ')", Ct));

        // Back is the end of the slide before.
        await page.KeyAsync("ArrowLeft", Ct);
        Assert.AreEqual("slide=1&step=1 1 1", await page.EvalAsync(Place + "+' '+" + first + "+' '+" + second, Ct));
        await page.KeyAsync("ArrowLeft", Ct);
        Assert.AreEqual("slide=1&step=0 hidden hidden", await page.EvalAsync(Place + "+' '+" + first + "+' '+" + second, Ct));
        Assert.AreEqual("0", await page.EvalAsync("stageCount=document.querySelector('.ps-stage').getAnimations({subtree:true}).length", Ct));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-169")]
    public async Task AutoPlay_GoesOnAfterTheTimeOfTheSlide_AndStartsAgain()
    {
        using Presentation deck = Html5Deck.Create(1, 1);
        _ = Html5Deck.Add(deck, 0, 0, Html5Deck.s_fadeIn, ms: 400);
        deck.Slides[0].GetOrCreateTransition().AdvanceAfter = TimeSpan.FromSeconds(1);
        deck.Slides[1].GetOrCreateTransition().AdvanceAfter = TimeSpan.FromSeconds(2);
        await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck, new Html5ExportOptions { Player = new Html5PlayerOptions { AutoPlay = true, Loop = true } }), Ct);

        await page.TickAsync(900, Ct);
        Assert.AreEqual("slide=1&step=1", await page.EvalAsync(Place, Ct));
        await page.TickAsync(200, Ct);
        Assert.AreEqual("slide=2&step=0", await page.EvalAsync(Place, Ct));
        await page.TickAsync(2000, Ct);
        Assert.AreEqual("slide=1", (await page.EvalAsync(Place, Ct))[..7]);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-175")]
    public async Task AHiddenPage_StandsStill()
    {
        using Presentation deck = Html5Deck.Create(1);
        _ = Html5Deck.Add(deck, 0, 0, Html5Deck.s_fadeIn);
        await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck), Ct);
        string first = Opacity(deck, 0, 0);
        await page.KeyAsync(" ", Ct);
        await page.TickAsync(100, Ct);

        const string Hide = "Object.defineProperty(document,'hidden',{value:HIDDEN,configurable:true});document.dispatchEvent(new Event('visibilitychange'));''";
        _ = await page.EvalAsync(Hide.Replace("HIDDEN", "true", StringComparison.Ordinal), Ct);
        await page.TickAsync(1000, Ct);
        Assert.AreEqual("0.2", await page.EvalAsync(first, Ct));
        _ = await page.EvalAsync(Hide.Replace("HIDDEN", "false", StringComparison.Ordinal), Ct);
        await page.TickAsync(200, Ct);
        Assert.AreEqual("0.6", await page.EvalAsync(first, Ct));

        // The control stops it too.
        await page.ClickAsync("[data-do=play]", Ct);
        await page.TickAsync(1000, Ct);
        Assert.AreEqual("0.6 Play", await page.EvalAsync(first + "+' '+document.querySelector('[data-do=play]').ariaLabel", Ct));
        await page.ClickAsync("[data-do=play]", Ct);
        await page.TickAsync(1000, Ct);
        Assert.AreEqual("1", await page.EvalAsync(first, Ct));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-166")]
    public async Task ATrigger_IsAButtonForTheMouseAndTheKeys()
    {
        using Presentation deck = Html5Deck.Create(2);
        InteractiveSequence sequence = deck.Slides[0].GetOrCreateTiming().AddInteractiveSequence(deck.Slides[0].Shapes.Shapes[0]);
        _ = sequence.AddEffect(deck.Slides[0].Shapes.Shapes[1], Html5Deck.s_fadeIn, EffectTrigger.OnClick, new EffectOptions { Duration = TimeSpan.FromMilliseconds(500) });
        _ = sequence.AddEffect(deck.Slides[0].Shapes.Shapes[1], Html5Deck.s_fadeOut, EffectTrigger.OnClick, new EffectOptions { Duration = TimeSpan.FromMilliseconds(500) });
        string second = Opacity(deck, 0, 1);
        await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck, new Html5ExportOptions { Player = new Html5PlayerOptions { Controls = false } }), Ct);
        Assert.AreEqual("hidden", await page.EvalAsync(second, Ct));

        // The shape is at (100, 100) and 100 x 60 large.
        await page.ClickAsync(150, 130, Ct);
        await page.TickAsync(250, Ct);
        Assert.AreEqual("0.5", await page.EvalAsync(second, Ct));
        await page.TickAsync(250, Ct);
        Assert.AreEqual("1", await page.EvalAsync(second, Ct));

        // The next click is the next effect; Enter and Space work as on every button.
        await page.KeyAsync("Enter", Ct);
        await page.TickAsync(250, Ct);
        Assert.AreEqual("0.5 slide=1&step=0", await page.EvalAsync(second + "+' '+" + Place, Ct));
        await page.TickAsync(250, Ct);
        Assert.AreEqual("hidden", await page.EvalAsync(second, Ct));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-180")]
    public async Task Links_MoveTheShow()
    {
        using Presentation deck = Html5Deck.Create(3, 1, 2);
        ShapeCollection shapes = deck.Slides[0].Shapes.Shapes;
        shapes[0].ClickAction = Hyperlink.ToSlide(deck.Slides[2]);
        shapes[1].ClickAction = Hyperlink.NextSlide;
        shapes[2].ClickAction = Hyperlink.EndShow;
        deck.Slides[2].Shapes.Shapes[0].ClickAction = Hyperlink.PreviousSlide;
        _ = Html5Deck.Add(deck, 2, 1, Html5Deck.s_fadeIn);
        await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck, new Html5ExportOptions { Player = new Html5PlayerOptions { Controls = false } }), Ct);

        await page.ClickAsync(150, 130, Ct);
        Assert.AreEqual("slide=3&step=0", await page.EvalAsync(Place, Ct));
        await page.ClickAsync(150, 130, Ct);
        Assert.AreEqual("slide=2&step=0", await page.EvalAsync(Place, Ct));
        await page.KeyAsync("Home", Ct);
        await page.ClickAsync(350, 130, Ct);
        Assert.AreEqual("slide=2&step=0", await page.EvalAsync(Place, Ct));
        await page.KeyAsync("Home", Ct);
        await page.ClickAsync(550, 130, Ct);
        Assert.AreEqual("slide=3&step=1 1", await page.EvalAsync(Place + "+' '+" + Opacity(deck, 2, 1), Ct));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-169")]
    public async Task AClick_GoesOnOnlyWhereTheSlideAllowsIt()
    {
        using Presentation deck = Html5Deck.Create(1, 1);
        deck.Slides[0].GetOrCreateTransition().AdvanceOnClick = false;
        await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck), Ct);

        await page.ClickAsync(700, 300, Ct);
        Assert.AreEqual("slide=1&step=0", await page.EvalAsync(Place, Ct));
        await page.KeyAsync("PageDown", Ct);
        Assert.AreEqual("slide=2&step=0", await page.EvalAsync(Place, Ct));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-167")]
    public async Task AnEndlessEffect_RunsUntilTheNextClick()
    {
        using Presentation deck = Html5Deck.Create(2);
        Html5Deck.Add(deck, 0, 0, Html5Deck.s_spin, ms: 1000).Timing.Repeat = EffectRepeat.UntilNextClick;
        _ = Html5Deck.Add(deck, 0, 1, Html5Deck.s_appear);
        await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck), Ct);
        const string Running = "document.querySelector('.ps-stage').getAnimations({subtree:true}).some(a=>a.effect.getTiming().iterations===Infinity)";

        await page.KeyAsync("n", Ct);
        await page.TickAsync(7250, Ct);
        Assert.AreEqual("true", await page.EvalAsync(Running, Ct));
        string turned = await page.EvalAsync("getComputedStyle(document.querySelector('[data-layer]')).transform", Ct);
        Assert.StartsWith("matrix(0, 1, -1, 0", turned);
        await page.KeyAsync("n", Ct);
        Assert.AreEqual("false", await page.EvalAsync(Running, Ct));
    }

    // The other tests move the clock themselves. This one has that of the browser.
    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-169")]
    public async Task WithTheClockOfTheBrowser_AStepRunsToItsEnd()
    {
        using Presentation deck = Html5Deck.Create(1, 1);
        _ = Html5Deck.Add(deck, 0, 0, Html5Deck.s_flyIn, ms: 200);
        deck.Slides[1].GetOrCreateTransition().Set(TransitionKind.Push);
        deck.Slides[1].GetOrCreateTransition().Duration = TimeSpan.FromMilliseconds(200);
        await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck), Ct, hasClock: false);
        const string Wait = "new Promise(done=>{const look=()=>document.querySelector('.ps-stage').getAnimations({subtree:true}).length?requestAnimationFrame(look):done('over');look();})";

        await page.KeyAsync("ArrowRight", Ct);
        Assert.AreEqual("true", await page.EvalAsync("document.querySelector('.ps-stage').getAnimations({subtree:true}).length>0", Ct));
        Assert.AreEqual("over", await page.EvalAsync(Wait, Ct));
        Assert.AreEqual("1", await page.EvalAsync(Opacity(deck, 0, 0), Ct));
        await page.KeyAsync("ArrowRight", Ct);
        Assert.AreEqual("over", await page.EvalAsync(Wait, Ct));
        Assert.AreEqual("slide=2&step=0 none", await page.EvalAsync(Place + "+' '+getComputedStyle(document.getElementById('slide-1')).display", Ct));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-178")]
    public async Task TheScriptBesideThePage_DoesTheSame()
    {
        using Presentation deck = Html5Deck.Create(1, 1);
        var output = new MemoryExportOutput();
        WebExportResult result = deck.SaveAsHtml5(output, new Html5ExportOptions { Rendering = HtmlDeck.Hermetic(), Player = new Html5PlayerOptions { ExternalScript = true } });

        CollectionAssert.AreEqual((string[])["index.html", "assets/powersharp-player-1.0.0.js"], result.Files.ToArray());
        string markup = Encoding.UTF8.GetString(output.Files["index.html"].Span);
        Assert.Contains("<script src=\"assets/powersharp-player-1.0.0.js\"></script>", markup);
        Assert.Contains("script-src 'self'", result.ContentSecurityPolicy);
        await using BrowserPage page = await BrowserPage.OpenAsync(markup, Ct, files: new Dictionary<string, string> { [result.Files[1]] = Encoding.UTF8.GetString(output.Files[result.Files[1]].Span) });
        await page.KeyAsync("ArrowRight", Ct);
        Assert.AreEqual("slide=2&step=0", await page.EvalAsync(Place, Ct));
    }

    // FR-WEB-178, NFR of the size: a change of the player needs a new version and this hash.
    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-WEB-178")]
    public void TheScript_IsSmallAndTheSameForAVersion()
    {
        Assert.IsLessThanOrEqualTo(40 * 1024, PlayerScript.Utf8.Length);
        foreach (string forbidden in (string[])["eval", "Function(", "fetch", "XMLHttpRequest", "WebSocket", "sendBeacon", "import", "innerHTML", "outerHTML", "insertAdjacentHTML", "document.write", "setTimeout(\"", "localStorage", "cookie", "</"])
        {
            Assert.DoesNotContain(forbidden, PlayerScript.Text);
        }

        Assert.AreEqual("1.0.0 0f6a2d68e19d302b", PlayerScript.Version + " " + Convert.ToHexStringLower(SHA256.HashData(PlayerScript.Utf8))[..16]);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [TestCategory(TestCategories.Unit)]
    [DataRow("const a = 1; // note\nconst b = a + +c;", "const a=1;const b=a+ +c;")]
    [DataRow("/* x */ if (a) {\n  b(\"a  // b\", 'c /* d */', `e  f`);\n}", "if(a){b(\"a  // b\",'c /* d */',`e  f`);}")]
    [DataRow("x = /[/ ]\\/ {2}/.test(a) ? a / b : c / d;", "x=/[/ ]\\/ {2}/.test(a)?a/b:c/d;")]
    [DataRow("return \"\\\"  \" + a - -b;", "return\"\\\"  \"+a- -b;")]
    public void TheMinifier_KeepsTextsAndExpressions(string script, string expected)
    {
        Assert.AreEqual(expected + "\n", ScriptMinifier.Minify(script));
    }
}
