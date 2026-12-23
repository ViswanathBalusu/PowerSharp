// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Text;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Tests.Text;

/// <summary>The cache of text layouts (T12.14.03, FR-LYT-413).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TextLayoutCacheTests
{
    [TestMethod]
    [Requirement("FR-LYT-413")]
    public void TheSameInput_IsLaidOutOnce()
    {
        using FontProvider fonts = Provider();
        var cache = new TextLayoutCache();

        // Each call builds its own records and lists, as each frame builds its input again.
        TextLayout first = cache.GetOrLayout(Input(), fonts);
        TextLayout second = cache.GetOrLayout(Input(), fonts, new TextLayoutOptions());

        Assert.AreSame(first, second);
        Assert.AreEqual((1L, 1L, 1), (cache.Hits, cache.Misses, cache.Count));
    }

    [TestMethod]
    [Requirement("FR-LYT-413")]
    [DataRow("text")]
    [DataRow("style")]
    [DataRow("tab")]
    [DataRow("size")]
    [DataRow("box")]
    [DataRow("warp")]
    [DataRow("options")]
    [DataRow("provider")]
    public void AChangeOfAPartOfTheKey_Misses(string part)
    {
        using FontProvider fonts = Provider();
        using FontProvider other = Provider();
        var cache = new TextLayoutCache();
        TextLayout first = cache.GetOrLayout(Input(), fonts);

        TextLayout second = cache.GetOrLayout(
            Input(part),
            part == "provider" ? other : fonts,
            part == "options" ? new TextLayoutOptions { DisableLigatures = true } : null);

        Assert.AreNotSame(first, second);
        Assert.AreEqual(2L, cache.Misses);
    }

    [TestMethod]
    [Requirement("FR-LYT-413")]
    public void TheLeastRecentlyUsedLayoutGoesFirst()
    {
        using FontProvider fonts = Provider();
        var cache = new TextLayoutCache(maxEntries: 2);
        TextLayout plain = cache.GetOrLayout(Input(), fonts);
        _ = cache.GetOrLayout(Input("text"), fonts);
        _ = cache.GetOrLayout(Input(), fonts);
        _ = cache.GetOrLayout(Input("style"), fonts);

        Assert.AreEqual(2, cache.Count);
        Assert.AreSame(plain, cache.GetOrLayout(Input(), fonts));
        _ = cache.GetOrLayout(Input("text"), fonts);
        Assert.AreEqual(4L, cache.Misses);
    }

    [TestMethod]
    [Requirement("FR-LYT-414")]
    public void Clear_ForgetsTheLayouts()
    {
        using FontProvider fonts = Provider();
        var cache = new TextLayoutCache();
        TextLayout first = cache.GetOrLayout(Input(), fonts);

        cache.Clear();

        Assert.AreEqual(0, cache.Count);
        Assert.AreNotSame(first, cache.GetOrLayout(Input(), fonts));
        Assert.AreEqual((0L, 2L), (cache.Hits, cache.Misses));
    }

    private static FontProvider Provider()
    {
        var options = new FontOptions();
        return FontProvider.Create(options with { Sources = options.Sources with { IncludeSystemFonts = false } });
    }

    private static TextLayoutInput Input(string part = "")
    {
        var slot = new FontSlotRequest("Arial");
        var style = new LayoutRunStyle { Fonts = new FontSlotRequests(slot, slot, slot), Language = "en-US", SizePt = part == "style" ? 20 : 18 };
        var paragraph = new LayoutParagraphStyle { TabStops = [new LayoutTabStop(part == "tab" ? 50 : 40, LayoutTabAlignment.Left)] };
        var run = new LayoutInline.Text(part == "text" ? "a\tc" : "a\tb", style, 0, 3);
        return new TextLayoutInput
        {
            TextRectangle = new SizeF(part == "size" ? 200 : 100, 50),
            Box = new TextBoxSettings
            {
                Wrap = part != "box",
                Warp = new LayoutWarp("textPlain", [new KeyValuePair<string, string>("adj", part == "warp" ? "val 1" : "val 0")]),
            },
            Paragraphs = [new LayoutParagraph(paragraph, [run], style, null, 0)],
        };
    }
}
