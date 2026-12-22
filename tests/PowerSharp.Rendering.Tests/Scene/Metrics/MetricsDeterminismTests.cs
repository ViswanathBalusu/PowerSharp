// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Paths;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Metrics;

/// <summary>The metrics of a page are the same however it is built (T24.16.04, FR-SCN-454).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-454")]
public sealed class MetricsDeterminismTests
{
    [TestMethod]
    public void Text_IsRoundedAndInvariant()
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        var comma = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        comma.NumberFormat.NumberDecimalSeparator = ",";
        comma.NumberFormat.NegativeSign = "~";
        CultureInfo.CurrentCulture = comma;
        try
        {
            var outline = new PathBuilder().MoveTo(new(-0.00001f, 1)).LineTo(new(1.5f, 1f / 3)).Close().ToPath();
            var element = new ElementMetrics(AgentInterface.ElementRef.Parse("slide:256/shape:2"), ElementKind.Shape, 0, new(0, 0, 1.5f, 1), new(-1, 0, 2, 1), outline, true, 0, new TextMetrics(new(0, 0, 1, 1), new(0, 0, 1, 0.5f), 0.5f, 1, 2, 12, 1));

            Assert.AreEqual(
                "0 slide:256/shape:2 Shape geometry (0 0 1.5 1) visual (-1 0 2 1) opaque off 0.5 content (0 0 1 1) available (0 0 1 0.5) overflow 0.5 1/2 size 12 scale 1 outline M0,1 L1.5,0.333251953125 Z\n",
                MetricsSerializer.ToText(new SceneMetrics([element], new(100, 100))));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [TestMethod]
    public void Pages_HaveTheSameMetricsWithAndWithoutCaches()
    {
        using var scene = new TestSceneEnvironment(slides: 3) { Fonts = TestFonts.Provider };
        AutoShape shared = TestSceneEnvironment.AddBox(scene.Presentation.Layouts[0].Shapes.Shapes, "decoration", 10, 10);
        shared.EnsureTextBody().Paragraphs[0].AppendRun("shared", new RunProperties { Latin = new TextFont(TestFonts.DefaultRegularFamily) });
        foreach (Slide slide in scene.Presentation.Slides)
        {
            TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "box", 100, 100).Format.Fill = Fill.None;
        }

        string text = AssertSame(scene.Presentation);
        Assert.AreEqual(3, text.Split(" content (").Length - 1);
    }

    [TestMethod]
    [Timeout(60_000)]
    [DataRow("conformance-text-transitional")]
    [DataRow("conformance-drawing-transitional")]
    [DataRow("table-inset-borders")]
    public void Decks_HaveTheSameMetricsWithAndWithoutCaches(string name)
    {
        CorpusFile? file = Corpus.Default.Files.FirstOrDefault(file => file.Id == "team-authored/" + name);
        if (file is not { IsCached: true })
        {
            Assert.Inconclusive("The deck is not in the corpus cache. Run: " + Corpus.FetchCommand);
        }

        using var presentation = Presentation.Load(file.CachePath);
        _ = AssertSame(presentation);
    }

    private static string AssertSame(Presentation presentation)
    {
        using var cached = RenderSession.Create(presentation, null, TestFonts.Provider);
        using var plain = RenderSession.Create(presentation, null, TestFonts.Provider, null, CacheSwitch.Disabled);
        string expected = GetText(plain);

        Assert.AreEqual(expected, GetText(plain));
        Assert.AreEqual(expected, GetText(cached));
        Assert.AreEqual(expected, GetText(cached));
        Assert.AreEqual(expected, string.Concat(cached.BuildPages(cached.GetPages(PageSelection.AllSlides), 4, default).Select(static page => MetricsSerializer.ToText(page.Metrics))));
        return expected;
    }

    private static string GetText(RenderSession session)
    {
        return string.Concat(session.GetPages(PageSelection.AllSlides).Select(page => MetricsSerializer.ToText(session.BuildPage(page).Metrics)));
    }
}
