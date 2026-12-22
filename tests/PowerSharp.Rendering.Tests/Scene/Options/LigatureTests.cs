// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Text;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Tests.Scene.Options;

/// <summary>
/// The ligature switch (T24.12.03, FR-SCN-365). The PowerPoint profile draws no Latin ligature at all, so the switch is shown on the typographic
/// profile, which shapes the ffi ligature of Noto Sans.
/// </summary>
[TestClass]
public sealed class LigatureTests
{
    [TestMethod]
    [DataRow(false, 4)]
    [DataRow(true, 6)]
    public void Office_HasTheLigatureOnlyWhenLigaturesAreOn(bool disabled, int glyphs)
    {
        TextLayout layout = TextLayoutEngine.Layout(Input(), TestFonts.Provider, Options(disabled));

        Assert.AreEqual(glyphs, layout.GlyphRuns.Sum(static run => run.Run.GlyphCount));
    }

    [TestMethod]
    public void CachedLayouts_DifferByTheSwitch()
    {
        var cache = new TextLayoutCache();
        TextLayoutInput input = Input();

        TextLayout on = cache.GetOrLayout(input, TestFonts.Provider, Options(disabled: false));
        TextLayout off = cache.GetOrLayout(input, TestFonts.Provider, Options(disabled: true));

        Assert.AreNotSame(on, off);
        Assert.AreSame(off, cache.GetOrLayout(input, TestFonts.Provider, Options(disabled: true)));
    }

    private static TextLayoutOptions Options(bool disabled)
    {
        return SessionFonts.LayoutOptions(new RenderOptions { DisableLigatures = disabled }) with { Compatibility = LayoutCompatibility.Typographic };
    }

    private static TextLayoutInput Input()
    {
        var style = new LayoutRunStyle
        {
            Fonts = new FontSlotRequests(new(TestFonts.DefaultRegularFamily), new(TestFonts.DefaultRegularFamily), new(TestFonts.DefaultRegularFamily)),
            SizePt = 20,
            Language = "en-US",
        };
        var paragraph = new LayoutParagraph(new LayoutParagraphStyle(), [new LayoutInline.Text("office", style, 0, 6)], style, null, 0);
        return new TextLayoutInput { TextRectangle = new(400, 100), Box = new TextBoxSettings(), Paragraphs = [paragraph] };
    }
}
