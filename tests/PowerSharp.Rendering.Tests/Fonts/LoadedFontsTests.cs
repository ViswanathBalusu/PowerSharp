// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Builder;
using PowerSharp.Charts;
using PowerSharp.Diffing;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Rendering.Caching;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Lint;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Tests.Fonts;

/// <summary>T24.01.09: layout and rendering use <see cref="LoadOptions.Fonts"/> when a call names no fonts, and the fonts of the call when it does. The fonts of the tests differ in the width of their characters.</summary>
[TestClass]
public sealed class LoadedFontsTests
{
    private const string Family = "Loaded Test";

    private static readonly byte[] s_deck = CreateDeck();

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-LYT-401")]
    public void Session_OptionsWithoutFonts_UsesTheFontsOfTheLoad()
    {
        using var presentation = Presentation.Load(s_deck, With(500));

        using var session = RenderSession.Create(presentation);
        using var given = RenderSession.Create(presentation, new RenderOptions { Fonts = Fonts(1000) });

        Assert.AreEqual(500, Advance(session.FontProvider));
        Assert.AreSame(presentation.LoadedFonts, session.Options.Fonts);
        Assert.AreEqual(1000, Advance(given.FontProvider));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-LYT-401")]
    public async Task Load_EveryEntryPoint_KeepsTheFonts()
    {
        LoadOptions options = With(500);
        using var memory = Presentation.Load(s_deck, options);
        using var stream = Presentation.Load(new MemoryStream(s_deck), options);
        using Presentation asynchronous = await Presentation.LoadAsync(new MemoryStream(s_deck), options);
        using var unnamed = Presentation.Load(s_deck);

        Assert.AreSame(options.Fonts, memory.LoadedFonts);
        Assert.AreSame(options.Fonts, stream.LoadedFonts);
        Assert.AreSame(options.Fonts, asynchronous.LoadedFonts);
        Assert.AreSame(FontOptions.Default, unnamed.LoadedFonts);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-LYT-401")]
    public void MeasureText_TwoDecksWithTheirFonts_AreMeasuredWithTheirOwn()
    {
        using var narrow = Presentation.Load(s_deck, With(500));
        using var wide = Presentation.Load(s_deck, With(1000));

        // Twice, so that a layout kept from the other deck would show.
        for (int i = 0; i < 2; i++)
        {
            Assert.AreEqual(1, Lines(narrow, null));
            Assert.AreEqual(2, Lines(wide, null));
        }

        using var other = FontProvider.Create(Fonts(1000));
        Assert.AreEqual(2, Lines(narrow, new MeasureOptions { Fonts = other }));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-LYT-401")]
    public void BuildPage_TwoDecksAndOneStore_DoNotShareAPage()
    {
        var store = new MemoryRenderCacheStore();
        var options = new RenderOptions { Cache = store };
        using var narrow = Presentation.Load(s_deck, With(500));
        using var wide = Presentation.Load(s_deck, With(1000));

        UInt128 first = Hash(narrow, options);
        UInt128 second = Hash(wide, options);

        Assert.AreNotEqual(first, second);
        Assert.AreEqual(first, Hash(narrow, options));
        Assert.AreEqual(second, Hash(narrow, options with { Fonts = Fonts(1000) }));
        Assert.AreEqual(second, Hash(narrow, new RenderOptions { Fonts = Fonts(1000) }));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-LYT-401")]
    public void TextFitAndLint_DeckWithItsFonts_MeasureWithThem()
    {
        using var narrow = Presentation.Load(s_deck, With(500));
        using var wide = Presentation.Load(s_deck, With(1000));
        var fit = (ITextOverflowProbe)RenderingLayoutServices.Default.TextFit!;

        // The box is one line high.
        Assert.IsFalse(fit.Overflows(Shape(narrow), default));
        Assert.IsTrue(fit.Overflows(Shape(wide), default));

        using var lint = new LayoutMeasurement();
        Assert.AreEqual(500, Advance(lint.GetFonts(narrow)));
        Assert.AreEqual(1000, Advance(lint.GetFonts(wide)));
        Assert.IsFalse(lint.MeasureSlide(narrow.Slides[0], default).Elements.Any(static element => element.Text is { OverflowPoints: > 0 }));
        Assert.IsTrue(lint.MeasureSlide(wide.Slides[0], default).Elements.Any(static element => element.Text is { OverflowPoints: > 0 }));

        using var given = new LayoutMeasurement(new RenderOptions { Fonts = Fonts(500) });
        Assert.AreEqual(500, Advance(given.GetFonts(wide)));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-LYT-401")]
    public void ChartLayout_OptionsWithoutFonts_UsesTheFontsOfTheLoad()
    {
        FontOptions fonts = Fonts(500);
        using var presentation = Presentation.Load(s_deck, new LoadOptions { Fonts = fonts });

        Assert.AreEqual(500, Advance(ChartLayoutCache.GetFonts(null, presentation)));
        Assert.AreEqual(500, Advance(ChartLayoutCache.GetFonts(FontOptions.Default, presentation)));
        Assert.AreEqual(1000, Advance(ChartLayoutCache.GetFonts(Fonts(1000), presentation)));
        Assert.AreSame(SharedFonts.Of(fonts), SharedFonts.Of(presentation));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-LYT-401")]
    public void Copy_DeckWithItsFonts_KeepsThem()
    {
        using var presentation = Presentation.Load(s_deck, With(500));

        using Presentation copy = InMemoryCopy.Of(presentation);
        using MergeResult merged = Presentation.Merge(presentation, presentation, presentation);

        Assert.AreSame(presentation.LoadedFonts, copy.LoadedFonts);
        Assert.AreSame(presentation.LoadedFonts, merged.Merged!.LoadedFonts);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-LYT-401")]
    public void Session_FontOfTheLoadThatCannotBeRead_IsReportedToItsSink()
    {
        var sink = new CollectingDiagnosticsSink();
        FontOptions fonts = Fonts(500);
        using var presentation = Presentation.Load(s_deck, new LoadOptions { Fonts = fonts with { Sources = fonts.Sources with { MemoryFonts = [.. fonts.Sources.MemoryFonts, new byte[16]] } } });

        using var session = RenderSession.Create(presentation, new RenderOptions { Diagnostics = sink });

        Assert.AreEqual(500, Advance(session.FontProvider));
        Assert.Contains(static found => found.Code.ToString() == "PS1201", sink.Diagnostics);
    }

    private static byte[] CreateDeck()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        AutoShape box = slide.Shapes.Shapes.AddTextBox(FitTestDeck.Bounds(100, 100, 150, 24), "ten chars.");
        TextBody body = box.TextBody!;
        body.Properties.InsetLeft = body.Properties.InsetTop = body.Properties.InsetRight = body.Properties.InsetBottom = Length.Zero;
        FitTestDeck.SetSize(body, 20);
        EmbeddingTestFont.SetFont(body, Family);
        return EmbeddingTestFont.Save(presentation);
    }

    private static LoadOptions With(ushort advance)
    {
        return new LoadOptions { Fonts = Fonts(advance) };
    }

    private static FontOptions Fonts(ushort advance)
    {
        return new FontOptions { Sources = new FontSources { IncludeSystemFonts = false, MemoryFonts = [EmbeddingTestFont.Create(Family, advance)] }, DefaultRegularFont = Family };
    }

    private static Shape Shape(Presentation presentation)
    {
        return presentation.Slides[0].Shapes.Shapes.Single(static shape => shape is AutoShape { TextBody.Paragraphs: [{ Items.Count: > 0 }, ..] });
    }

    // The box is 150 pt wide: the text takes one line when a character has 10 pt, and two when it has 20 pt.
    private static int Lines(Presentation presentation, MeasureOptions? options)
    {
        return ((AutoShape)Shape(presentation)).TextBody!.MeasureText(options).Paragraphs[0].LineCount;
    }

    private static UInt128 Hash(Presentation presentation, RenderOptions options)
    {
        using var session = RenderSession.Create(presentation, options);
        return session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]).DisplayList.ContentHash;
    }

    private static int Advance(IFontProvider fonts)
    {
        return fonts.Resolve(new FontRequest(Family)).Face is FontFace face && face.TryGetGlyph('a', out ushort glyph) ? face.GetGlyphMetrics(glyph).Advance : 0;
    }
}
