// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Defaults;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;
using DrawnPageKind = PowerSharp.Graphics.PageKind;

namespace PowerSharp.Rendering.Tests.Scene.Handouts;

/// <summary>Handout page enumeration and the handout master on them (T24.11.01, FR-SCN-003, 075, 320, SR-SCN-005, 008).</summary>
[TestClass]
[Requirement("RR-DOM-008")]
[Requirement("RR-DOM-009")]
public sealed class HandoutCompositionTests
{
    private static readonly string[] s_items = ["Header", "Footer", "DateTime", "SlideNumber"];

    [TestMethod]
    public void SevenSlidesSixPerPage_GiveTwoNumberedPages()
    {
        using TestSceneEnvironment scene = CreateDeck(7, out HandoutMaster master, out List<string> drawn);
        using RenderSession session = scene.NewSession(new RenderOptions { PageLayout = new HandoutPageLayout() });

        IReadOnlyList<PageRef> pages = session.GetPages(PageSelection.AllSlides);
        ScenePage[] built = [.. pages.Select(page => session.BuildPage(page))];

        Assert.AreEqual(2, pages.Count);
        Assert.AreEqual("1,2", string.Join(',', built.Select(page => page.DisplayList.Info.Label)));
        Assert.AreEqual(DrawnPageKind.HandoutPage, built[0].DisplayList.Info.Kind);
        Assert.AreEqual(scene.Presentation.NotesSize.Width.ToPoints(), built[0].DisplayList.PageSize.Width, 0.01);
        Assert.AreEqual(ElementRef.Of(master), pages[0].Source);
        Assert.AreEqual(
            "plain 1|Header 1|Footer 1|DateTime 1|SlideNumber 1|plain 2|Header 2|Footer 2|DateTime 2|SlideNumber 2",
            string.Join('|', drawn));
    }

    [TestMethod]
    [DataRow(HandoutKind.One, 7)]
    [DataRow(HandoutKind.Two, 4)]
    [DataRow(HandoutKind.Three, 3)]
    [DataRow(HandoutKind.FourVertical, 2)]
    [DataRow(HandoutKind.NineHorizontal, 1)]
    public void PageCount_IsSlidesBySlotsRoundedUp(HandoutKind kind, int expected)
    {
        using var scene = new TestSceneEnvironment(slides: 8);
        scene.Presentation.Slides[3].Hidden = true;
        using RenderSession session = scene.NewSession(new RenderOptions { PageLayout = new HandoutPageLayout { Kind = kind } });

        Assert.AreEqual(expected, session.GetPages(PageSelection.AllSlides).Count);
    }

    [TestMethod]
    public void DisabledItems_AreNotDrawn()
    {
        using TestSceneEnvironment scene = CreateDeck(1, out HandoutMaster master, out List<string> drawn);
        master.HeaderFooter = new HeaderFooterFlags(SlideNumber: false, Header: false);

        Build(scene, new HandoutPageLayout());

        Assert.AreEqual("plain 1|Footer 1|DateTime 1", string.Join('|', drawn));
    }

    [TestMethod]
    public void OwnPageSize_AndMasterBackground_AreUsed()
    {
        using TestSceneEnvironment scene = CreateDeck(1, out HandoutMaster master, out _);
        master.Background.Properties = new BackgroundProperties(Fill.Solid(ColorSpec.FromSrgb(255, 0, 0)));
        var size = new Size2D(Length.FromPoints(300), Length.FromPoints(400));

        ScenePage page = Build(scene, new HandoutPageLayout { PageSize = size });

        Assert.AreEqual(new SizeF(300, 400), page.DisplayList.PageSize);
        Assert.Contains("background rgba(1 0 0 1)", TestSceneEnvironment.Text(page));
    }

    [TestMethod]
    public void WithoutHandoutMaster_PagesAreBlankAndThePresentationIsNotChanged()
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        long version = scene.Presentation.Version;

        ScenePage page = Build(scene, new HandoutPageLayout());

        Assert.DoesNotContain("BeginElement", TestSceneEnvironment.Text(page));
        Assert.IsNull(scene.Presentation.HandoutMaster);
        Assert.AreEqual(version, scene.Presentation.Version);
    }

    private static ScenePage Build(TestSceneEnvironment scene, HandoutPageLayout layout)
    {
        using RenderSession session = scene.NewSession(new RenderOptions { PageLayout = layout });
        return session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]);
    }

    // A handout master with one plain shape, the four header and footer placeholders and a body placeholder.
    private static TestSceneEnvironment CreateDeck(int slides, out HandoutMaster master, out List<string> drawn)
    {
        List<string> log = [];
        SceneComponents components = SceneComponents.Default with
        {
            Fill = new TestPart(element => log.Add($"{element.Shape.Name} {element.Page.Fields.SlideNumber}")),
            Text = TestPart.Nothing,
            Line = TestPart.Nothing,
        };
        var scene = new TestSceneEnvironment(slides) { Builder = new SceneBuilder(components) };
        master = DefaultTemplate.EnsureHandoutMaster(scene.Presentation);
        master.Shapes.Shapes.Clear();
        _ = TestSceneEnvironment.AddBox(master.Shapes.Shapes, "plain");
        foreach (string name in s_items.Append("Body"))
        {
            TestSceneEnvironment.AddBox(master.Shapes.Shapes, name).Placeholder = new Placeholder(Enum.Parse<PlaceholderType>(name));
        }

        drawn = log;
        return scene;
    }
}
