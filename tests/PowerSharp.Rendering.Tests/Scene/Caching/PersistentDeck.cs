// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Debug;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Caching;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Caching;

/// <summary>What the tests of the cache across sessions share: decks with text, effects, links, tables and slide numbers, and their pages.</summary>
internal static class PersistentDeck
{
    internal const string Repeated = "On every slide";

    /// <summary>Makes a deck whose slides differ in their text.</summary>
    internal static Presentation Create(int slides)
    {
        var presentation = Presentation.Create();
        SlideMaster master = presentation.Masters[0];
        AutoShape repeated = TestSceneEnvironment.AddBox(master.Shapes.Shapes, "repeated", 600, 20, 300, 60);
        repeated.TextBody!.SetText(Repeated);
        repeated.Format.Fill = Fill.Solid(ColorSpec.FromScheme(SchemeColor.Accent2));
        AutoShape number = TestSceneEnvironment.AddBox(master.Shapes.Shapes, "number", 20, 480, 60, 40);
        number.TextBody!.Paragraphs[0].AppendField(FieldType.SlideNumber);
        for (int i = 0; i < slides; i++)
        {
            Slide slide = presentation.Slides.Add(presentation.Layouts[1]);
            foreach (AutoShape placeholder in slide.Shapes.Shapes.OfType<AutoShape>())
            {
                placeholder.TextBody?.SetText("Slide of " + i);
            }

            AutoShape box = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "box", 100 + (i % 9 * 20), 300, 200, 100);
            box.Format.Fill = new GradientFill([new GradientStop(Ratio.Zero, ColorSpec.FromScheme(SchemeColor.Accent1)), new GradientStop(Ratio.One, ColorSpec.FromSrgb(255, 255, 255))], null, null, TileFlip.None, null);
            box.Format.Effects = new EffectList(Glow: new Glow(ColorSpec.FromScheme(SchemeColor.Accent2), Length.FromPoints(8)));
            box.ClickAction = Hyperlink.ToUrl("https://example.com/" + i);
            _ = slide.Shapes.Shapes.AddTable(2, 2, TestSceneEnvironment.Box(400, 300, 300, 100));
        }

        return presentation;
    }

    /// <summary>Saves and loads a deck, as another process would.</summary>
    internal static Presentation Reload(Presentation presentation)
    {
        using var file = new MemoryStream();
        presentation.Save(file, DocumentFormat.Pptx);
        return Presentation.Load(new MemoryStream(file.ToArray()));
    }

    /// <summary>Builds all pages in a session of their own.</summary>
    internal static List<ScenePage> Build(Presentation presentation, IRenderCacheStore? store, out RenderCacheStage? stage, RenderOptions? options = null, IFontProvider? fonts = null)
    {
        using var session = RenderSession.Create(presentation, (options ?? new RenderOptions()) with { Cache = store }, fonts ?? TestFonts.Provider);
        stage = session.Caches.Store;
        return [.. session.BuildPages(PageSelection.AllSlides)];
    }

    internal static List<ScenePage> Build(Presentation presentation, IRenderCacheStore? store = null, RenderOptions? options = null)
    {
        return Build(presentation, store, out _, options);
    }

    /// <summary>Pages are the same when their commands, their description and the places of their elements are.</summary>
    internal static void AssertSame(IReadOnlyList<ScenePage> expected, IReadOnlyList<ScenePage> actual)
    {
        Assert.HasCount(expected.Count, actual);
        for (int i = 0; i < expected.Count; i++)
        {
            Assert.IsNull(DisplayListComparer.FindFirstDifference(expected[i].DisplayList, actual[i].DisplayList), $"Page {i}");
            Assert.AreEqual(TestSceneEnvironment.Text(expected[i]), TestSceneEnvironment.Text(actual[i]), $"Page {i}");
            Assert.AreEqual(expected[i].Page, actual[i].Page);
            Assert.AreEqual(expected[i].DisplayList.DroppedCommandCount, actual[i].DisplayList.DroppedCommandCount);
            CollectionAssert.AreEqual(expected[i].Metrics.Elements.ToArray(), actual[i].Metrics.Elements.ToArray(), $"Page {i}");
        }
    }
}
