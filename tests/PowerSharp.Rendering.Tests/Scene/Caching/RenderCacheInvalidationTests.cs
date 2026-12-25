// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Rendering.Caching;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Caching;

/// <summary>What a change makes a store of pages forget, and that its pages are those of a fresh build (T24.22.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-263")]
[Requirement("FR-SCN-264")]
public sealed class RenderCacheInvalidationTests
{
    private const int Slides = 20;

    [TestMethod]
    public void AChange_RebuildsThePagesThatShowIt()
    {
        using Presentation presentation = PersistentDeck.Create(Slides);
        SlideLayout second = presentation.Layouts[2];
        for (int i = 0; i < 5; i++)
        {
            presentation.Slides[i].Layout = second;
        }

        var store = new MemoryRenderCacheStore();
        AssertBuilds(Slides, "at first");
        AssertBuilds(0, "unchanged");

        ((AutoShape)presentation.Slides[7].Shapes.Shapes[0]).TextBody!.SetText("Changed");
        AssertBuilds(1, "a slide");

        _ = TestSceneEnvironment.AddBox(second.Shapes.Shapes, "new", 5, 5);
        AssertBuilds(5, "a layout");

        _ = TestSceneEnvironment.AddBox(presentation.Masters[0].Shapes.Shapes, "new", 9, 9);
        AssertBuilds(Slides, "the master");

        presentation.Masters[0].Theme.Colors.Accent1 = Primitives.Colors.ColorSpec.FromSrgb(1, 2, 3);
        AssertBuilds(Slides, "the theme");
        AssertBuilds(Slides, "the options", new RenderOptions { Structure = StructureMode.Tagged });
        AssertBuilds(Slides, "the options of color", new RenderOptions { ColorMode = OutputColorMode.Grayscale });
        AssertBuilds(0, "nothing");

        // The numbers of the slides change with the place, and the first slide is gone.
        presentation.Slides.Remove(presentation.Slides[0]);
        AssertBuilds(Slides - 1, "the numbers");

        void AssertBuilds(int expected, string what, RenderOptions? options = null)
        {
            List<ScenePage> pages = PersistentDeck.Build(presentation, store, out RenderCacheStage? stage, options);
            Assert.AreEqual(expected, stage!.Builds, what);
            PersistentDeck.AssertSame(PersistentDeck.Build(presentation, options: options), pages);
        }
    }

    // The shapes of the master are drawn once for all pages, also in a new session with a changed slide.
    [TestMethod]
    public void AChangedSlide_TakesTheContentOfItsMasterFromTheStore()
    {
        using Presentation presentation = PersistentDeck.Create(2);
        var store = new MemoryRenderCacheStore();
        _ = PersistentDeck.Build(presentation, store);
        foreach (Slide slide in presentation.Slides)
        {
            ((AutoShape)slide.Shapes.Shapes[0]).TextBody!.SetText("Changed");
        }

        List<ScenePage> pages = PersistentDeck.Build(presentation, store, out RenderCacheStage? stage);
        Assert.AreEqual(2, stage!.Builds);
        Assert.IsGreaterThan(0, stage.Hits);
        PersistentDeck.AssertSame(PersistentDeck.Build(presentation), pages);
    }

    [TestMethod]
    public void NotesPagesAndMasters_AreBuilt()
    {
        using Presentation presentation = PersistentDeck.Create(2);
        var store = new MemoryRenderCacheStore();
        var options = new RenderOptions { PageLayout = new NotesPageLayout() };
        PersistentDeck.AssertSame(PersistentDeck.Build(presentation, options: options), PersistentDeck.Build(presentation, store, out RenderCacheStage? stage, options));
        Assert.IsNull(stage);
        Assert.AreEqual(0, store.Count);
    }
}
