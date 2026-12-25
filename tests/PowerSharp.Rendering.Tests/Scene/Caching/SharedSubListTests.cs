// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Tests.Scene.Caching;

/// <summary>What pages share of their master and layout (T24.08.02, FR-SCN-260, FR-SCN-261, RR-SCN-008).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SharedSubListTests
{
    [TestMethod]
    [Requirement("FR-SCN-260")]
    public void FiftySlides_BuildEachListOnce()
    {
        using TestSceneEnvironment scene = CreateDeck(slides: 50, out SlideMaster master);
        _ = TestSceneEnvironment.AddBox(master.Shapes.Shapes, "on the master");
        _ = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Layout!.Shapes.Shapes, "on the layout");
        using RenderSession session = scene.NewSession();

        ScenePage[] pages = [.. session.GetPages(PageSelection.AllSlides).Select(page => session.BuildPage(page))];

        Assert.AreEqual(2, session.Caches.SharedSubLists.Builds);
        Assert.AreEqual(98, session.Caches.SharedSubLists.Hits);
        foreach (ScenePage page in pages)
        {
            Assert.HasCount(2, page.Commands(Opcode.DrawList));
            CollectionAssert.AreEqual(ListOf(pages[0], 0).Commands.ToArray(), ListOf(page, 0).Commands.ToArray());
            CollectionAssert.AreEqual(ListOf(pages[0], 1).Commands.ToArray(), ListOf(page, 1).Commands.ToArray());
        }
    }

    /// <summary>A shape with a field is drawn on every page, in its place between the shared ones.</summary>
    [TestMethod]
    [Requirement("FR-SCN-260")]
    [DataRow(false)]
    [DataRow(true)]
    public void AShapeWithAField_IsNotShared(bool inGroup)
    {
        using TestSceneEnvironment scene = CreateDeck(slides: 2, out SlideMaster master);
        _ = TestSceneEnvironment.AddBox(master.Shapes.Shapes, "below");
        ShapeCollection target = inGroup ? AddGroup(master.Shapes.Shapes).Shapes : master.Shapes.Shapes;
        AutoShape number = TestSceneEnvironment.AddBox(target, "number");
        number.TextBody!.Paragraphs[0].AppendField(FieldType.SlideNumber);
        _ = TestSceneEnvironment.AddBox(master.Shapes.Shapes, "above");
        using RenderSession session = scene.NewSession();

        ScenePage[] pages = [.. session.GetPages(PageSelection.AllSlides).Select(page => session.BuildPage(page))];

        string element = "BeginElement";
        string own = inGroup ? element + " " + element : element;
        foreach (ScenePage page in pages)
        {
            string[] order = [.. page.DisplayList.Commands.ToArray().Select(static command => command.Opcode).Where(static opcode => opcode is Opcode.DrawList or Opcode.BeginElement).Select(static opcode => opcode.ToString())];
            Assert.AreEqual($"DrawList {own} DrawList", string.Join(' ', order));
        }

        Assert.AreEqual(2, session.Caches.SharedSubLists.Builds);
    }

    [TestMethod]
    [Requirement("FR-SCN-261")]
    public void ColorMapOverrides_HaveListsOfTheirOwn()
    {
        using TestSceneEnvironment scene = CreateDeck(slides: 4, out SlideMaster master);
        _ = TestSceneEnvironment.AddBox(master.Shapes.Shapes, "themed");
        for (int i = 2; i < 4; i++)
        {
            ColorMap inverted = master.ColorMap.Clone();
            inverted.Accent1 = i == 2 ? ThemeColorSlot.Accent2 : ThemeColorSlot.Accent3;
            scene.Presentation.Slides[i].ColorMapOverride = inverted;
        }

        using RenderSession session = scene.NewSession();
        foreach (PageRef page in session.GetPages(PageSelection.AllSlides))
        {
            _ = session.BuildPage(page);
        }

        Assert.AreEqual(3, session.Caches.SharedSubLists.Builds);
        Assert.AreEqual(1, session.Caches.SharedSubLists.Hits);
    }

    /// <summary>The content of a master is hashed once for several sessions, and a change of what is shared or of the theme of a slide shows in the next one.</summary>
    [TestMethod]
    [Requirement("NFR-DLS-001")]
    public void SessionsAfterAChange_DrawTheChangedContent()
    {
        using TestSceneEnvironment scene = CreateDeck(slides: 2, out SlideMaster master);
        AutoShape box = TestSceneEnvironment.AddBox(master.Shapes.Shapes, "on the master");
        box.Format.Fill = Fill.Solid(ColorSpec.FromScheme(SchemeColor.Accent1));
        Slide slide = scene.Presentation.Slides[0];
        Command[] first = Build();
        CollectionAssert.AreEqual(first, Build());

        _ = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "on the slide");
        CollectionAssert.AreEqual(first, Build());

        AutoShape second = TestSceneEnvironment.AddBox(master.Shapes.Shapes, "also on the master");
        Assert.IsGreaterThan(first.Length, Build().Length);

        master.Shapes.Shapes.Remove(box);
        master.Shapes.Shapes.Remove(second);
        Assert.IsEmpty(Build());

        Command[] Build()
        {
            using RenderSession session = scene.NewSession();
            ScenePage page = session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]);
            return page.Commands(Opcode.DrawList).Length == 0 ? [] : [.. ListOf(page, 0).Commands.ToArray()];
        }
    }

    /// <summary>Every page with a shared shape reports what is wrong with it.</summary>
    [TestMethod]
    public void Diagnostics_AreReportedForEachPage()
    {
        using var broken = new TestSceneEnvironment(slides: 3)
        {
            Builder = new SceneBuilder(SceneComponents.Default with { Fill = new TestPart(static _ => throw new System.FormatException("test")) }),
        };
        _ = TestSceneEnvironment.AddBox(broken.Presentation.Masters[0].Shapes.Shapes, "fails");
        using RenderSession session = broken.NewSession();

        foreach (PageRef page in session.GetPages(PageSelection.AllSlides))
        {
            _ = session.BuildPage(page);
        }

        Assert.AreEqual(1, session.Caches.SharedSubLists.Builds);
        CollectionAssert.AreEqual(new int?[] { 0, 1, 2 }, broken.Sink.Diagnostics.Where(static diagnostic => diagnostic.Code.Value == "PS2414").Select(static diagnostic => diagnostic.Location?.PageIndex).ToArray());
    }

    /// <summary>The shapes of a list count for the page; when they do not fit, the page draws what does.</summary>
    [TestMethod]
    [Requirement("FR-SCN-048")]
    public void TheShapeLimit_CountsSharedShapes()
    {
        using TestSceneEnvironment scene = CreateDeck(slides: 1, out SlideMaster master);
        for (int i = 0; i < 3; i++)
        {
            _ = TestSceneEnvironment.AddBox(master.Shapes.Shapes, "master");
            _ = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "slide");
        }

        ScenePage four = scene.BuildSlide(0, new RenderOptions { Limits = new SceneLimits { MaxShapesPerPage = 4 } });
        scene.Sink.AssertCount("PS2409", 1);
        ScenePage two = scene.BuildSlide(0, new RenderOptions { Limits = new SceneLimits { MaxShapesPerPage = 2 } });

        Assert.HasCount(1, four.Commands(Opcode.DrawList));
        Assert.HasCount(1, four.Commands(Opcode.BeginElement));
        Assert.IsEmpty(two.Commands(Opcode.DrawList));
        Assert.HasCount(2, two.Commands(Opcode.BeginElement));
        scene.Sink.AssertCount("PS2409", 2);
    }

    private static SubList ListOf(ScenePage page, int index)
    {
        return page.DisplayList.Resources.SubLists[page.Commands(Opcode.DrawList)[index].AsDrawList(page.DisplayList.Payloads).SubList];
    }

    private static GroupShape AddGroup(ShapeCollection shapes)
    {
        var group = new GroupShape();
        shapes.Add(group);
        return group;
    }

    private static TestSceneEnvironment CreateDeck(int slides, out SlideMaster master)
    {
        var scene = new TestSceneEnvironment(slides);
        master = scene.Presentation.Masters[0];
        return scene;
    }
}
