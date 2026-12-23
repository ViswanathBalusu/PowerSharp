// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Building;

/// <summary>The work for a page grows with its content, not faster (FR-SCN-514, T24.19.05). Work is counted, not timed, so the result does not depend on the computer.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-514")]
public sealed class LinearScalingTests
{
    private const int GlyphsPerShape = 10;
    private const double MaxGrowth = 2.2;

    [TestMethod]
    [Timeout(60_000)]
    [DataRow(false)]
    [DataRow(true)]
    public void TwiceTheShapesAndGlyphs_IsAtMost2Point2TimesTheWork(bool isGrouped)
    {
        // What the first page prepares once for all is not work of the page.
        _ = Measure(10, isGrouped);
        (string Name, long Count)[] before = Measure(1_000, isGrouped);
        foreach (int shapes in new[] { 2_000, 4_000 })
        {
            (string Name, long Count)[] now = Measure(shapes, isGrouped);
            for (int i = 0; i < now.Length; i++)
            {
                Assert.IsGreaterThan(0, before[i].Count, before[i].Name);
                Assert.IsLessThanOrEqualTo(MaxGrowth, (double)now[i].Count / before[i].Count, $"{now[i].Name}: {before[i].Count} for {shapes / 2} shapes, {now[i].Count} for {shapes}");
            }

            before = now;
        }
    }

    private static (string Name, long Count)[] Measure(int shapes, bool isGrouped)
    {
        using var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
        ShapeCollection target = scene.Presentation.Slides[0].Shapes.Shapes;
        if (isGrouped)
        {
            var group = new GroupShape();
            target.Add(group);
            target = group.Shapes;
        }

        var text = new StringBuilder();
        for (int i = 0; i < shapes; i++)
        {
            // Every text is another one, so that each has a layout of its own.
            _ = text.Clear().Append(System.Globalization.CultureInfo.InvariantCulture, $"{i:D10}");
            TestSceneEnvironment.AddBox(target, "box", x: i % 80 * 8, y: i / 80 * 8, width: 120, height: 20)
                .EnsureTextBody().Paragraphs[0].AppendRun(text.ToString(), new RunProperties { Latin = new TextFont(TestFonts.DefaultRegularFamily) });
        }

        using RenderSession session = scene.NewSession(new RenderOptions { MaxDegreeOfParallelism = 1 });
        PageRef page = session.GetPages(PageSelection.AllSlides)[0];
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        ScenePage built = session.BuildPage(page);
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;

        int glyphs = 0;
        for (int i = 0; i < built.DisplayList.Resources.GlyphRuns.Count; i++)
        {
            glyphs += ((GlyphRun)built.DisplayList.Resources.GlyphRuns[new GlyphRunId(i)]).GlyphCount;
        }

        Assert.AreEqual(shapes * GlyphsPerShape, glyphs);
        Assert.HasCount(shapes, built.Texts);
        SceneWorkCounters work = session.Caches.Work;
        return
        [
            ("emitter calls", work.EmitterCalls),
            ("cache lookups", work.CacheLookups),
            ("metric insertions", work.MetricInsertions),
            ("glyph run emissions", work.GlyphRunEmissions),
            ("commands", built.DisplayList.CommandCount),
            ("allocated bytes", allocated),
        ];
    }
}
