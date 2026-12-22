// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Threading.Tasks;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Caching;

/// <summary>What the pages of a session share (T24.08.03, FR-SCN-262).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SessionCachesTests
{
    private static readonly int[] s_keys = [1, 2, 1, 3, 2, 1, 3];
    private static readonly string[] s_values = ["value 1", "value 2", "value 1", "value 3", "value 2", "value 1", "value 3"];

    [TestMethod]
    [Requirement("FR-SCN-262")]
    public void ATextOnTenSlides_IsLaidOutOnce()
    {
        using var scene = new TestSceneEnvironment(slides: 10) { Fonts = TestFonts.Provider };
        foreach (Slide slide in scene.Presentation.Slides)
        {
            TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "text").TextBody!.SetText("The same text");
        }

        using RenderSession session = scene.NewSession();
        BuildAll(session);

        Assert.AreEqual(1, session.Caches.TextLayouts.Misses);
        Assert.AreEqual(9, session.Caches.TextLayouts.Hits);
    }

    [TestMethod]
    [Requirement("FR-SCN-262")]
    public void EqualRectangles_AreEvaluatedOnce()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        for (int i = 0; i < 100; i++)
        {
            _ = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box", x: i, y: i);
        }

        using RenderSession session = scene.NewSession();
        BuildAll(session);

        Assert.AreEqual(1, session.Caches.Outlines.Builds);
        Assert.AreEqual(99, session.Caches.Outlines.Hits);
    }

    [TestMethod]
    [Requirement("FR-SCN-262")]
    public void EightThreads_ShareTheCaches()
    {
        using var scene = new TestSceneEnvironment(slides: 64) { Fonts = TestFonts.Provider };
        _ = TestSceneEnvironment.AddBox(scene.Presentation.Masters[0].Shapes.Shapes, "shared");
        foreach (Slide slide in scene.Presentation.Slides)
        {
            AutoShape shape = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "text", width: 100 + (slide.Index % 4));
            shape.TextBody!.SetText("Text " + (slide.Index % 4));
        }

        using RenderSession session = scene.NewSession();
        PageRef[] pages = [.. session.GetPages(PageSelection.AllSlides)];
        string[] parallel = new string[pages.Length];
        _ = Parallel.For(0, pages.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i => parallel[i] = TestSceneEnvironment.Text(session.BuildPage(pages[i])));
        using RenderSession alone = scene.NewSession();

        CollectionAssert.AreEqual(pages.Select(page => TestSceneEnvironment.Text(alone.BuildPage(page))).ToArray(), parallel);
        Assert.AreEqual(1, session.Caches.SharedSubLists.Builds);

        // The box of the master is as large as one of the four sizes.
        Assert.AreEqual(4, session.Caches.Outlines.Builds);
    }

    [TestMethod]
    [Requirement("FR-SCN-262")]
    public void Dispose_ClearsTheCaches()
    {
        using var scene = new TestSceneEnvironment(slides: 2) { Fonts = TestFonts.Provider };
        _ = TestSceneEnvironment.AddBox(scene.Presentation.Masters[0].Shapes.Shapes, "shared");
        TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "text").TextBody!.SetText("Text");
        RenderSession session = scene.NewSession();
        BuildAll(session);
        Assert.AreEqual(1, session.Caches.TextLayouts.Count);
        Assert.AreNotEqual(0, session.Caches.Outlines.Count);

        session.Dispose();

        Assert.AreEqual(0, session.Caches.TextLayouts.Count);
        Assert.AreEqual(0, session.Caches.Outlines.Count);
        Assert.AreEqual(0, session.Caches.SharedSubLists.Count);
    }

    [TestMethod]
    [Requirement("FR-SCN-262")]
    public void ASmallBudget_KeepsResultsRight()
    {
        var cache = new BoundedCache<int, string>(maxEntries: 2);

        string[] values = [.. s_keys.Select(key => cache.GetOrAdd(key, () => "value " + key))];

        CollectionAssert.AreEqual(s_values, values);
        Assert.AreEqual(2, cache.Count);
        Assert.AreEqual(1, cache.Hits);
        Assert.AreEqual(6, cache.Builds);
    }

    [TestMethod]
    public void AFailedValue_IsMadeAgain()
    {
        var cache = new BoundedCache<int, SizeF>(maxEntries: 2);

        _ = Assert.ThrowsExactly<System.FormatException>(() => cache.GetOrAdd(1, static () => throw new System.FormatException()));

        Assert.AreEqual(new SizeF(1, 2), cache.GetOrAdd(1, static () => new SizeF(1, 2)));
        Assert.AreEqual(1, cache.Builds);
    }

    private static void BuildAll(RenderSession session)
    {
        foreach (PageRef page in session.GetPages(PageSelection.AllSlides))
        {
            _ = session.BuildPage(page);
        }
    }
}
