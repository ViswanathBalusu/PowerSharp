// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Rendering.Caching;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Caching;

/// <summary>The keys of pages that other sessions, presentations and processes find (T24.22.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-261")]
[Requirement("FR-SCN-263")]
public sealed class RenderCacheKeyTests
{
    private static readonly RenderOptions s_options = new() { Cache = new MemoryRenderCacheStore() };

    private static RenderCacheKey? Key(Presentation presentation, int slide = 0, RenderOptions? options = null, IFontProvider? fonts = null, string? version = null)
    {
        return new PersistentCacheKey(new SessionSnapshot(presentation, options ?? s_options, fonts ?? TestFonts.Provider), version).ForSlide(presentation.Slides[slide]);
    }

    [TestMethod]
    public void TheSameSlideInTwoFiles_HasOneKey()
    {
        using Presentation first = PersistentDeck.Create(3);
        using Presentation second = PersistentDeck.Reload(first);
        using Presentation third = PersistentDeck.Reload(second);
        HashSet<RenderCacheKey> keys = [];
        for (int i = 0; i < 3; i++)
        {
            Assert.IsNotNull(Key(second, i));
            Assert.AreEqual(Key(second, i), Key(third, i));
            Assert.IsTrue(keys.Add(Key(second, i)!.Value));
        }
    }

    [TestMethod]
    public void AnyChange_IsAnotherKey()
    {
        using Presentation presentation = PersistentDeck.Create(1);
        RenderCacheKey? before = Key(presentation);
        Assert.IsNotNull(before);
        Assert.AreEqual(before, Key(presentation));
        Assert.AreNotEqual(before, Key(presentation, version: "another"));
        Slide slide = presentation.Slides[0];
        int number = 1;
        foreach (Action change in new Action[]
        {
            () => slide.Shapes.Shapes[0].Name = "Renamed",
            () => slide.Layout!.Shapes.Shapes[0].AltText = "Changed",
            () => presentation.Masters[0].Shapes.Shapes[^1].AltText = "Changed",
            () => presentation.Masters[0].TitleStyle.GetOrCreateLevel(0).Alignment = TextAlignment.Right,
            () => presentation.DefaultTextStyle.GetOrCreateLevel(0).Alignment = TextAlignment.Right,
            () => presentation.SetSlideSize(new SlideSize(Primitives.Length.FromPoints(700), Primitives.Length.FromPoints(500))),
            () => presentation.FirstSlideNumber = 7,
        })
        {
            change();
            RenderCacheKey? after = Key(presentation);
            Assert.IsNotNull(after);
            Assert.AreNotEqual(before, after, "Change " + number++);
            before = after;
        }
    }

    [TestMethod]
    public void AnotherFont_IsAnotherKey()
    {
        using Presentation presentation = PersistentDeck.Create(1);
        using var none = FontProvider.Create(new FontOptions { Sources = new FontSources { IncludeSystemFonts = false } });
        Assert.AreNotEqual(Key(presentation), Key(presentation, fonts: none));
    }

    // A new option has to be in the key, or it has to be here with a reason.
    [TestMethod]
    public void EveryOption_IsInTheKeyOrBarsIt()
    {
        using Presentation presentation = PersistentDeck.Create(1);
        Dictionary<string, RenderOptions> changed = new()
        {
            [nameof(RenderOptions.RenderHiddenShapes)] = s_options with { RenderHiddenShapes = true },
            [nameof(RenderOptions.ColorMode)] = s_options with { ColorMode = OutputColorMode.Grayscale },
            [nameof(RenderOptions.Limits)] = s_options with { Limits = new SceneLimits { MaxShapesPerPage = 6 } },
            [nameof(RenderOptions.Fonts)] = s_options with { Fonts = new FontOptions { UseBuiltInFallbacks = false } },
            [nameof(RenderOptions.ColorGlyphs)] = s_options with { ColorGlyphs = Enum.GetValues<ColorGlyphMode>().First(mode => mode != s_options.ColorGlyphs) },
            [nameof(RenderOptions.DisableLigatures)] = s_options with { DisableLigatures = true },
            [nameof(RenderOptions.DisableText3D)] = s_options with { DisableText3D = true },
            [nameof(RenderOptions.DisableLineEndCropping)] = s_options with { DisableLineEndCropping = true },
            [nameof(RenderOptions.PreferSvg)] = s_options with { PreferSvg = false },
            [nameof(RenderOptions.ApplyImageOrientation)] = s_options with { ApplyImageOrientation = true },
            [nameof(RenderOptions.Fields)] = s_options with { Fields = Enum.GetValues<FieldRendering>().First(fields => fields != s_options.Fields) },
            [nameof(RenderOptions.Structure)] = s_options with { Structure = StructureMode.Tagged },
            [nameof(RenderOptions.ReadingOrder)] = s_options with { ReadingOrder = Enum.GetValues<ReadingOrderMode>().First(order => order != s_options.ReadingOrder) },
            [nameof(RenderOptions.CroppedVectorsAsImages)] = s_options with { CroppedVectorsAsImages = true },
            [nameof(RenderOptions.MetafilesAsImages)] = s_options with { MetafilesAsImages = true },
            [nameof(RenderOptions.ElementMarkers)] = s_options with { ElementMarkers = ElementMarkerLevel.Word },
            [nameof(RenderOptions.TitleHeadingLevel)] = s_options with { TitleHeadingLevel = 2 },
            [nameof(RenderOptions.EmitLinks)] = s_options with { EmitLinks = false },
            [nameof(RenderOptions.AllowScriptLinks)] = s_options with { AllowScriptLinks = true },
            [nameof(RenderOptions.SlideShowSemantics)] = s_options with { SlideShowSemantics = true },
            [nameof(RenderOptions.OmitBackground)] = s_options with { OmitBackground = true },
        };
        RenderCacheKey? plain = Key(presentation);
        HashSet<RenderCacheKey?> keys = [plain];
        foreach ((string name, RenderOptions options) in changed)
        {
            Assert.IsTrue(PersistentCacheKey.Allows(options), name);
            Assert.IsTrue(keys.Add(Key(presentation, options: options)), name);
        }

        string[] bars =
        [
            nameof(RenderOptions.PageLayout), nameof(RenderOptions.Overlay), nameof(RenderOptions.Resources), nameof(RenderOptions.Diagnostics), nameof(RenderOptions.AnimationState),
            nameof(RenderOptions.Overrides), nameof(RenderOptions.RenderZoomTargetsLive), nameof(RenderOptions.RenderEmptyPlaceholders), nameof(RenderOptions.ShowPlaceholderPrompts),
            nameof(RenderOptions.Contributors),
        ];

        // How the work is done, the clock, which no page with a key reads, and the options of content that has no key.
        string[] others =
        [
            nameof(RenderOptions.Cache), nameof(RenderOptions.IncludeHiddenSlides), nameof(RenderOptions.MaxDegreeOfParallelism), nameof(RenderOptions.Progress), nameof(RenderOptions.Time),
            nameof(RenderOptions.Charts), nameof(RenderOptions.ChartLimits), nameof(RenderOptions.Ink), nameof(RenderOptions.SmartArtTagging),
        ];
        string[] all = [.. typeof(RenderOptions).GetProperties(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
            .Select(static property => property.Name).Where(static name => name != "EqualityContract")];
        CollectionAssert.AreEquivalent(all, changed.Keys.Concat(bars).Concat(others).ToArray());
    }

    [TestMethod]
    public void OptionsThatNoKeyDescribes_BarTheStore()
    {
        Assert.IsTrue(PersistentCacheKey.Allows(s_options));
        foreach (RenderOptions options in new[]
        {
            new RenderOptions(),
            s_options with { Diagnostics = new RecordingDiagnosticsSink() },
            s_options with { PageLayout = new NotesPageLayout() },
            s_options with { ShowPlaceholderPrompts = true },
            s_options with { RenderEmptyPlaceholders = true },
            s_options with { RenderZoomTargetsLive = true },
        })
        {
            Assert.IsFalse(PersistentCacheKey.Allows(options));
        }
    }

    [TestMethod]
    [DataRow("date")]
    [DataRow("slide link")]
    [DataRow("next slide")]
    [DataRow("chart")]
    public void ContentThatNoKeyDescribes_HasNone(string content)
    {
        using Presentation presentation = PersistentDeck.Create(2);
        Slide slide = presentation.Slides[0];
        AutoShape box = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "special");
        switch (content)
        {
            case "date":
                box.TextBody!.Paragraphs[0].AppendField(FieldType.DateTime);
                break;
            case "slide link":
                box.ClickAction = Hyperlink.ToSlide(presentation.Slides[1]);
                break;
            case "next slide":
                box.ClickAction = Hyperlink.NextSlide;
                break;
            default:
                _ = slide.Shapes.Shapes.AddChart(PowerSharp.Charts.ChartType.ClusteredColumn, TestSceneEnvironment.Box(0, 0, 200, 100));
                break;
        }

        Assert.IsNull(Key(presentation));
        Assert.IsNotNull(Key(presentation, 1));
    }
}
