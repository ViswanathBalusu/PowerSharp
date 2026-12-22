// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Formatting;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Tests.Scene.Notes;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Handouts;

/// <summary>Slides on handouts and notes pages are the commands of the slide pages (T24.11.04, FR-SCN-326, RR-SCN-009).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class HandoutSubListTests
{
    [TestMethod]
    [Requirement("FR-SCN-326")]
    [Requirement("RR-SCN-009")]
    public void Slots_HaveTheContentOfTheSlidePages()
    {
        using TestSceneEnvironment scene = CreateDeck();
        using RenderSession session = scene.NewSession(new RenderOptions { PageLayout = new HandoutPageLayout { Kind = HandoutKind.Two } });

        ScenePage handout = session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]);

        DisplayList list = handout.DisplayList;
        SubListId[] slots = [.. handout.Commands(Opcode.DrawList).Select(command => command.AsDrawList(list.Payloads).SubList)];
        Assert.HasCount(2, slots);
        for (int i = 0; i < slots.Length; i++)
        {
            DisplayList slide = scene.BuildSlide(i).DisplayList;
            SubList drawn = list.Resources.SubLists[slots[i]];
            Assert.AreEqual(NotesPageTests.ContentOf(slide, slide.Commands, slide.Payloads), NotesPageTests.ContentOf(list, drawn.Commands, drawn.Payloads));

            // Alone on a page, both have the same hash.
            Assert.AreEqual(HashOf(slide), HashOf(session.BuildPage(SlidePage(scene, i)).DisplayList));
        }

        Assert.IsEmpty(handout.Commands(Opcode.DrawImage));
    }

    /// <summary>Notes pages of the same session, which the kind of the page asks for, show the slides too.</summary>
    [TestMethod]
    [Requirement("FR-SCN-326")]
    public void ASession_BuildsEverySlideOnce()
    {
        using TestSceneEnvironment scene = CreateDeck();
        using RenderSession session = scene.NewSession(new RenderOptions { PageLayout = new HandoutPageLayout() });

        for (int i = 0; i < 2; i++)
        {
            _ = session.BuildPage(SlidePage(scene, i));
            _ = session.BuildPage(SlidePage(scene, i) with { Kind = ScenePageKind.NotesPage });
        }

        _ = session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]);

        Assert.AreEqual(2, session.Caches.SharedSubLists.SlideBuilds);
        Assert.AreEqual(4, session.Caches.SharedSubLists.SlideHits);
    }

    /// <summary>Only sessions with notes pages or handouts need a slide twice; and a page with tags is not what a handout shows.</summary>
    [TestMethod]
    public void OtherSlidePages_AreNotKept()
    {
        using TestSceneEnvironment scene = CreateDeck();
        foreach (RenderOptions options in (RenderOptions[])[new(), new() { PageLayout = new HandoutPageLayout(), Structure = StructureMode.Tagged }])
        {
            using RenderSession session = scene.NewSession(options);
            _ = session.BuildPage(SlidePage(scene, 0));

            Assert.AreEqual(0, session.Caches.SharedSubLists.SlideBuilds);
        }
    }

    private static PageRef SlidePage(TestSceneEnvironment scene, int index)
    {
        return new PageRef(ScenePageKind.Slide, index, ElementRef.Of(scene.Presentation.Slides[index]));
    }

    private static UInt128 HashOf(DisplayList list)
    {
        var builder = new DisplayListBuilder(list.PageSize, list.Info, null);
        builder.DrawList(builder.ImportSubList(list), System.Numerics.Matrix3x2.Identity);
        return builder.Build().ContentHash;
    }

    private static TestSceneEnvironment CreateDeck()
    {
        var scene = new TestSceneEnvironment(slides: 2) { Fonts = TestFonts.Provider };
        foreach (Slide slide in scene.Presentation.Slides)
        {
            AutoShape box = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "box", 20 + (30 * slide.Index), 20);
            box.Format.Fill = Fill.Solid(ColorSpec.FromSrgb((byte)(100 * slide.Index), 0, 0));
            box.EnsureTextBody().SetText("Text " + slide.Number);
        }

        return scene;
    }
}
