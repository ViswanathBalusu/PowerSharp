// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Export;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Html5;

/// <summary>The slide in windows of any size (T30.17.03).</summary>
[TestClass]
[TestCategory(TestCategories.Slow)]
[Requirement("FR-WEB-181")]
public sealed class PlayerViewportTests
{
    // Left, top, width and height of the slide.
    private const string Box = "(r=>[r.x,r.y,r.width,r.height].map(Math.round).join(' '))(document.querySelector('.ps-current .ps-slide-box').getBoundingClientRect())";

    public required TestContext TestContext { get; set; }

    // The slides are 16 : 9.
    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [DataRow(1600, 900, "0 0 1600 900")]
    [DataRow(1600, 1200, "0 150 1600 900")]
    [DataRow(1600, 450, "400 0 800 450")]
    [DataRow(320, 640, "0 230 320 180")]
    [DataRow(3840, 2160, "0 0 3840 2160")]
    public async Task TheSlide_IsAsLargeAsTheWindowAllows(int width, int height, string expected)
    {
        using Presentation deck = Html5Deck.Create(1);
        CancellationToken ct = TestContext.CancellationToken;
        await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck, new Html5ExportOptions { Player = new Html5PlayerOptions { Controls = false } }), ct, width, height);
        Assert.AreEqual(expected, await page.EvalAsync(Box, ct));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public async Task AChangeOfTheWindow_IsFollowed_AndTheControlsStayInIt()
    {
        using Presentation deck = Html5Deck.Create(1);
        CancellationToken ct = TestContext.CancellationToken;
        await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck), ct, 1600, 900);
        await page.ResizeAsync(800, 600, ct);
        const string Wait = "new Promise(done=>requestAnimationFrame(()=>requestAnimationFrame(()=>done(''))))";
        _ = await page.EvalAsync(Wait, ct);
        Assert.AreEqual("0 800 450", string.Join(" ", (await page.EvalAsync(Box, ct)).Split(' ').Where(static (_, i) => i != 1)));
        Assert.AreEqual("true", await page.EvalAsync("(b=>b.bottom<=600&&b.top>=0&&document.querySelector('.ps-stage').getBoundingClientRect().bottom<=b.top)(document.querySelector('.ps-bar').getBoundingClientRect())", ct));
        Assert.AreEqual("true", await page.EvalAsync("document.documentElement.scrollWidth<=800&&document.documentElement.scrollHeight<=600", ct));
    }
}
