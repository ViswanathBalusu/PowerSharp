// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Rendering.Export;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Transitions;

namespace PowerSharp.Export.Web.Tests.Html5;

/// <summary>Less motion, sounds and videos, and the panel with notes (T30.16.04).</summary>
[TestClass]
[TestCategory(TestCategories.Slow)]
public sealed class PlayerMotionTests
{
    private const string Running = "document.querySelector('.ps-stage').getAnimations({subtree:true}).length";
    private const string Place = "location.hash.slice(1)";

    public required TestContext TestContext { get; set; }

    private CancellationToken Ct => TestContext.CancellationToken;

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-174")]
    [DataRow(true, "0 0")]
    [DataRow(false, "1 2")]
    public async Task AViewerWhoWantsLessMotion_SeesTheEndStates(bool respects, string expected)
    {
        using Presentation deck = Html5Deck.Create(1, 1);
        _ = Html5Deck.Add(deck, 0, 0, Html5Deck.s_flyIn);
        deck.Slides[1].GetOrCreateTransition().Set(TransitionKind.Push);
        string markup = Html5Deck.Export(deck, new Html5ExportOptions { Player = new Html5PlayerOptions { RespectReducedMotion = respects } });
        await using BrowserPage page = await BrowserPage.OpenAsync(markup, Ct, isReduced: true);

        // The flight has two tracks on one layer: whether it shows, and where it is.
        await page.KeyAsync("ArrowRight", Ct);
        string first = await page.EvalAsync(Running + ">0?1:0", Ct);
        if (respects)
        {
            Assert.AreEqual("visible", await page.EvalAsync("getComputedStyle(document.querySelector('[data-layer]')).visibility", Ct));
        }

        await page.TickAsync(500, Ct);
        await page.KeyAsync("ArrowRight", Ct);
        Assert.AreEqual(expected, first + " " + await page.EvalAsync(Running, Ct));
        Assert.AreEqual("slide=2&step=0", await page.EvalAsync(Place, Ct));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-177")]
    public async Task Media_WaitForTheViewer()
    {
        using Presentation deck = Html5Deck.Create(0, 0);
        AudioFrameOf(deck, 0);
        string markup = Html5Deck.Export(deck);
        await using BrowserPage page = await BrowserPage.OpenAsync(markup, Ct);
        Assert.DoesNotContain("autoplay", markup[..markup.IndexOf("<script", StringComparison.Ordinal)]);
        _ = await page.EvalAsync("window.calls=[];for(const n of ['play','pause'])HTMLMediaElement.prototype[n]=function(){calls.push(n);return Promise.resolve();};''", Ct);

        // The slide asked for the sound at its start; it comes with the first thing that the viewer does.
        Assert.AreEqual(string.Empty, await page.EvalAsync("calls.join()", Ct));
        await page.KeyAsync("x", Ct);
        Assert.AreEqual("play", await page.EvalAsync("calls.join()", Ct));
        await page.KeyAsync("ArrowRight", Ct);
        Assert.AreEqual("play,pause", await page.EvalAsync("calls.join()", Ct));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-182")]
    public async Task ThePanel_HasTheNotesOfTheSlide()
    {
        using Presentation deck = Html5Deck.Create(1, 1);
        deck.Slides[0].EnsureNotes().Text = "First <b>note</b>";
        deck.Slides[1].EnsureNotes().Text = "Second";
        string markup = Html5Deck.Export(deck, new Html5ExportOptions { Notes = new HtmlNotesOptions(HtmlSidePlacement.Below, HtmlSidePlacement.None, true) });
        await using BrowserPage page = await BrowserPage.OpenAsync(markup, Ct);
        const string Shown = "(p=>p.hidden?'closed':p.querySelectorAll('.ps-notes').length+(p.textContent.includes('First <b>note</b>')?' first':'')+(p.textContent.includes('Second')?' second':''))(document.querySelector('.ps-panel'))";

        Assert.AreEqual("closed", await page.EvalAsync(Shown, Ct));
        await page.KeyAsync("s", Ct);
        Assert.AreEqual("1 first", await page.EvalAsync(Shown, Ct));
        await page.KeyAsync("ArrowRight", Ct);
        Assert.AreEqual("1 second", await page.EvalAsync(Shown, Ct));
        await page.ClickAsync("[data-do=notes]", Ct);
        Assert.AreEqual("closed 2", await page.EvalAsync(Shown + "+' '+document.querySelectorAll('.ps-slide .ps-notes').length", Ct));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-182")]
    public void WithoutNotes_NothingSaysThatThereAreSome()
    {
        using Presentation deck = Html5Deck.Create(1);
        deck.Slides[0].EnsureNotes().Text = "Secret";
        string page = Html5Deck.Export(deck);
        Assert.DoesNotContain("Secret", page);
        Assert.DoesNotContain("data-do=\"notes\"", page);
    }

    private static void AudioFrameOf(Presentation deck, int slide)
    {
        Shape sound = deck.Slides[slide].Shapes.Shapes.AddAudio(new byte[] { 1 }, HtmlDeck.Box(100, 100, 20, 20), "audio/mpeg");
        if (deck.Slides[slide].Timing?.MainSequence.Effects.Count is null or 0)
        {
            _ = deck.Slides[slide].GetOrCreateTiming().MainSequence.AddEffect(sound, EffectPresets.Resolve(EffectType.MediaPlay), EffectTrigger.AfterPrevious);
        }
    }
}
