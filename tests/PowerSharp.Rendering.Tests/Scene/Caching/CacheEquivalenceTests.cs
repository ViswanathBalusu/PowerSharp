// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Debug;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Tests.Scene.Caching;

/// <summary>Caches never change a page (T24.08.04, FR-SCN-264).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CacheEquivalenceTests
{
    [TestMethod]
    [Requirement("FR-SCN-264")]
    [DataRow("Layouts")]
    [DataRow("Fields")]
    [DataRow("ColorMaps")]
    [DataRow("Styles")]
    [DataRow("Limits")]
    public void Pages_AreTheSameWithAndWithoutCaches(string deck)
    {
        using Presentation presentation = CreateDeck(deck);
        RenderOptions[] variants =
        [
            new RenderOptions(),
            new RenderOptions { Structure = StructureMode.Tagged, ColorMode = OutputColorMode.Grayscale },
            new RenderOptions { Limits = new SceneLimits { MaxShapesPerPage = 6, MaxCommandsPerPage = 60 } },
        ];
        foreach (RenderOptions options in variants)
        {
            using var cached = RenderSession.Create(presentation, options, TestFonts.Provider);
            using var uncached = RenderSession.Create(presentation, options, TestFonts.Provider, builder: null, CacheSwitch.Disabled);
            PageRef[] pages = [.. cached.GetPages(PageSelection.AllSlides)];
            List<ScenePage> cold = Build(cached, pages);

            AssertSame(cold, Build(uncached, pages), "without caches");
            AssertSame(cold, Build(cached, pages), "with warm caches");
            Assert.AreEqual(0, uncached.Caches.Outlines.Count + uncached.Caches.TextLayouts.Count + uncached.Caches.SharedSubLists.Count);
        }
    }

    private static List<ScenePage> Build(RenderSession session, PageRef[] pages)
    {
        return [.. pages.Select(page => session.BuildPage(page))];
    }

    private static void AssertSame(List<ScenePage> expected, List<ScenePage> actual, string how)
    {
        for (int i = 0; i < expected.Count; i++)
        {
            Assert.IsNull(DisplayListComparer.FindFirstDifference(expected[i].DisplayList, actual[i].DisplayList), $"Page {i} {how}");
            Assert.AreEqual(TestSceneEnvironment.Text(expected[i]), TestSceneEnvironment.Text(actual[i]), $"Page {i} {how}");
        }
    }

    // The decorations of the built-in template stay: they are what pages share.
    private static Presentation CreateDeck(string name)
    {
        var presentation = Presentation.Create();
        SlideMaster master = presentation.Masters[0];
        foreach (SlideLayout layout in presentation.Layouts)
        {
            foreach (AutoShape placeholder in presentation.Slides.Add(layout).Shapes.Shapes.OfType<AutoShape>())
            {
                placeholder.TextBody?.SetText("Text on " + layout.Name);
            }
        }

        switch (name)
        {
            case "Fields":
                _ = TestSceneEnvironment.AddBox(master.Shapes.Shapes, "below", 10, 10);
                AutoShape number = TestSceneEnvironment.AddBox(master.Shapes.Shapes, "number", 20, 20);
                number.TextBody!.Paragraphs[0].AppendField(FieldType.SlideNumber);
                _ = TestSceneEnvironment.AddBox(master.Shapes.Shapes, "above", 30, 30);
                break;
            case "ColorMaps":
                _ = TestSceneEnvironment.AddBox(master.Shapes.Shapes, "themed");
                foreach (Slide slide in presentation.Slides.Where(static slide => slide.Index % 2 == 1))
                {
                    ColorMap map = master.ColorMap.Clone();
                    map.Accent1 = ThemeColorSlot.Accent4;
                    slide.ColorMapOverride = map;
                }

                break;
            case "Styles":
                AutoShape gradient = TestSceneEnvironment.AddBox(master.Shapes.Shapes, "gradient", 10, 10, 200, 100);
                gradient.Format.Fill = new GradientFill([new GradientStop(Ratio.Zero, ColorSpec.FromScheme(SchemeColor.Accent1)), new GradientStop(Ratio.One, ColorSpec.FromSrgb(255, 255, 255))], null, null, TileFlip.None, null);
                gradient.Format.Effects = new EffectList(Glow: new Glow(ColorSpec.FromScheme(SchemeColor.Accent2), Length.FromPoints(8)));
                gradient.TextBody!.SetText("Text on every slide");
                AutoShape pattern = TestSceneEnvironment.AddBox(master.Shapes.Shapes, "pattern", 300, 10, 200, 100);
                pattern.Format.Fill = new PatternFill(PresetPattern.DarkDownwardDiagonal, ColorSpec.FromSrgb(255, 0, 0), ColorSpec.FromSrgb(255, 255, 255));
                pattern.TextBody!.SetText("WordArt");
                pattern.TextBody.Properties.Warp = new TextWarp(TextWarpPreset.Wave1);
                break;
            case "Limits":
                for (int i = 0; i < 5; i++)
                {
                    _ = TestSceneEnvironment.AddBox(master.Shapes.Shapes, "box", 10 * i, 10 * i);
                }

                break;
            default:
                break;
        }

        return presentation;
    }
}
