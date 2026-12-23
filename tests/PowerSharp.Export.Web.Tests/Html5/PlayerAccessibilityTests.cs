// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Animation;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Html5;

/// <summary>Buttons, keys, focus and announcements of the player (T30.16.03). axe-core is an npm package outside the allow-list, so the roles, names, order and sizes are checked here.</summary>
[TestClass]
[TestCategory(TestCategories.Slow)]
public sealed class PlayerAccessibilityTests
{
    private const string Place = "location.hash.slice(1)";
    private const string Focus = "(e=>e.dataset.do||e.id||e.className||e.tagName)(document.activeElement)";

    public required TestContext TestContext { get; set; }

    private CancellationToken Ct => TestContext.CancellationToken;

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-170")]
    public async Task Controls_AreButtonsWithNamesAndRoom()
    {
        using Presentation deck = Html5Deck.Create(1, 1);
        await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck), Ct);

        Assert.AreEqual("Previous,Play,Next,Restart,Full screen", await page.EvalAsync("[...document.querySelectorAll('.ps-bar button')].map(b=>b.ariaLabel).join()", Ct));
        Assert.AreEqual("true", await page.EvalAsync("[...document.querySelectorAll('.ps-bar button')].every(b=>{const r=b.getBoundingClientRect();return r.width>=24&&r.height>=24&&r.bottom<=innerHeight;})", Ct));
        Assert.AreEqual("1 / 2 true null", await page.EvalAsync("document.querySelector('.ps-counter').textContent+' '+document.querySelector('[data-do=previous]').ariaDisabled+' '+document.querySelector('.ps-show').ariaHidden", Ct));
        await page.ClickAsync("[data-do=next]", Ct);
        Assert.AreEqual("slide=2&step=0 2 / 2 true", await page.EvalAsync(Place + "+' '+document.querySelector('.ps-counter').textContent+' '+document.querySelector('[data-do=next]').ariaDisabled", Ct));
        await page.ClickAsync("[data-do=restart]", Ct);
        Assert.AreEqual("slide=1&step=0", await page.EvalAsync(Place, Ct));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-170")]
    public async Task Tab_ReachesTheControlsInTheirOrder()
    {
        using Presentation deck = Html5Deck.Create(1);
        await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck), Ct);
        Assert.AreEqual("ps-show", await page.EvalAsync(Focus, Ct));
        var seen = new List<string>();
        for (int i = 0; i < 5; i++)
        {
            await page.KeyAsync("Tab", Ct);
            seen.Add(await page.EvalAsync(Focus + "+(getComputedStyle(document.activeElement).outlineStyle==='none'?'!':'')", Ct));
        }

        CollectionAssert.AreEqual((string[])["previous", "play", "next", "restart", "full"], seen, string.Join(",", seen));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-171")]
    public async Task Keys_WorkWhileTheFocusIsInThePlayer()
    {
        using Presentation deck = Html5Deck.Create(1, 1, 1, 1);
        string markup = Html5Deck.Export(deck).Replace("<main", "<input id=\"outside\"><main", StringComparison.Ordinal);
        await using BrowserPage page = await BrowserPage.OpenAsync(markup, Ct);
        (string Key, int Slide)[] all =
        [
            ("ArrowRight", 2), (" ", 3), ("PageDown", 4), ("ArrowLeft", 3), ("Backspace", 2), ("PageUp", 1), ("n", 2), ("p", 1), ("End", 4), ("Home", 1), ("Enter", 2), ("4", 2), ("Enter", 4), ("9", 4), ("Enter", 4), ("x", 4), ("1", 4), ("Enter", 1),
        ];
        foreach ((string key, int slide) in all)
        {
            await page.KeyAsync(key, Ct);
            Assert.AreEqual(string.Create(CultureInfo.InvariantCulture, $"slide={slide}&step=0"), await page.EvalAsync(Place, Ct), "after " + key);
        }

        // The key belongs to a button that has the focus.
        _ = await page.EvalAsync("document.querySelector('[data-do=restart]').focus()", Ct);
        await page.KeyAsync("ArrowRight", Ct);
        await page.KeyAsync("Enter", Ct);
        Assert.AreEqual("slide=1&step=0", await page.EvalAsync(Place, Ct));

        _ = await page.EvalAsync("document.getElementById('outside').focus()", Ct);
        await page.KeyAsync("ArrowRight", Ct);
        await page.KeyAsync("n", Ct);
        Assert.AreEqual("slide=1&step=0", await page.EvalAsync(Place, Ct));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-171")]
    public async Task WithoutKeyboard_KeysDoNothing()
    {
        using Presentation deck = Html5Deck.Create(1, 1);
        await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck, new Html5ExportOptions { Player = new Html5PlayerOptions { Keyboard = false, HashNavigation = false } }), Ct);
        await page.KeyAsync("ArrowRight", Ct);
        Assert.AreEqual(" 1 / 2", await page.EvalAsync(Place + "+' '+document.querySelector('.ps-counter').textContent", Ct));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-172")]
    [Requirement("FR-WEB-173")]
    public async Task ASlide_IsToldOnceWithItsTitle()
    {
        using Presentation deck = Html5Deck.Create(2, 1);
        deck.Slides[0].Shapes.Shapes[0].Name = "<img src=x onerror=alert(1)>";
        _ = Html5Deck.Add(deck, 0, 0, Html5Deck.s_fadeIn);
        await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck), Ct);
        _ = await page.EvalAsync("window.told=[];new MutationObserver(()=>told.push(document.querySelector('.ps-status').textContent)).observe(document.querySelector('.ps-status'),{childList:true});''", Ct);

        await page.KeyAsync("ArrowRight", Ct);
        await page.TickAsync(500, Ct);
        Assert.AreEqual(string.Empty, await page.EvalAsync("told.join()", Ct));
        await page.KeyAsync("ArrowRight", Ct);
        Assert.AreEqual("Slide 2 of 2: Slide 2|polite", await page.EvalAsync("told.join()+'|'+document.querySelector('.ps-status').ariaLive", Ct));
    }

    // What has the focus on a slide that goes does not take it along.
    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-173")]
    public async Task TheFocus_DoesNotStayInASlideThatIsGone()
    {
        using Presentation deck = Html5Deck.Create(1, 1);
        deck.Slides[0].Shapes.Shapes[0].ClickAction = Hyperlink.NextSlide;
        await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck), Ct);
        await page.KeyAsync("Tab", Ct);
        Assert.AreEqual("A", await page.EvalAsync("document.activeElement.tagName", Ct));
        await page.KeyAsync("Enter", Ct);
        Assert.AreEqual("slide=2&step=0 ps-show", await page.EvalAsync(Place + "+' '+" + Focus, Ct));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-176")]
    [DataRow("#slide=2&step=1", "slide=2&step=1")]
    [DataRow("#slide=2&step=99", "slide=2&step=1")]
    [DataRow("#slide=2", "slide=2&step=0")]
    [DataRow("#slide-2", "slide=2&step=0")]
    [DataRow("#slide=99&step=0", "slide=1&step=0")]
    [DataRow("#slide=1e9&step=<script>", "slide=1&step=0")]
    [DataRow("#constructor", "slide=1&step=0")]
    public async Task TheAddress_HasThePlace(string hash, string expected)
    {
        using Presentation deck = Html5Deck.Create(1, 1);
        _ = Html5Deck.Add(deck, 1, 0, Html5Deck.s_appear);
        await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck), Ct, hash: hash);
        string length = await page.EvalAsync("history.length", Ct);
        Assert.AreEqual(expected, await page.EvalAsync(Place, Ct));
        await page.KeyAsync("ArrowLeft", Ct);
        await page.KeyAsync("ArrowRight", Ct);
        Assert.AreEqual(length, await page.EvalAsync("history.length", Ct));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [Requirement("FR-WEB-176")]
    public async Task AChangeOfTheAddress_MovesTheShow()
    {
        using Presentation deck = Html5Deck.Create(1, 1, 1);
        await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck), Ct);
        Assert.AreEqual("3 / 3", await page.EvalAsync("new Promise(done=>{addEventListener('hashchange',()=>done(document.querySelector('.ps-counter').textContent));location.hash='#slide=3';})", Ct));
    }
}
