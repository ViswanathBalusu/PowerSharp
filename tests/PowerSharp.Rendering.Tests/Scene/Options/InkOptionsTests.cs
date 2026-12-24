// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Objects;
using PowerSharp.Rendering.Tests.Scene.Objects;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Options;

/// <summary><c>Ink.HideInk</c> on every kind of page (T24.12.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-362")]
public sealed class InkOptionsTests
{
    // Each ink has a pen of its own width, and nothing else on the pages is a stroke of one of them.
    private const float OnSlide = 3;
    private const float InGroup = 4;
    private const float OnLayout = 5;
    private const float OnMaster = 6;

    private static readonly RenderOptions s_hidden = new() { Ink = new InkRenderOptions(HideInk: true) };

    [TestMethod]
    [DataRow(ScenePageKind.Slide, new[] { OnSlide, InGroup, OnLayout, OnMaster })]
    [DataRow(ScenePageKind.Layout, new[] { OnLayout, OnMaster })]
    [DataRow(ScenePageKind.Master, new[] { OnMaster })]
    [DataRow(ScenePageKind.NotesPage, new[] { OnSlide, InGroup, OnLayout, OnMaster })]
    [DataRow(ScenePageKind.HandoutPage, new[] { OnSlide, InGroup, OnLayout, OnMaster })]
    public void Ink_IsDrawnOnEveryPageKind_AndHiddenOnEach(ScenePageKind kind, float[] expected)
    {
        using TestSceneEnvironment scene = Create();

        CollectionAssert.AreEquivalent(expected, Pens(Build(scene, kind, new RenderOptions())));
        Assert.IsEmpty(Pens(Build(scene, kind, s_hidden)));
    }

    /// <summary>One session draws the slide first, whose content the other pages then take from its cache.</summary>
    [TestMethod]
    public void ACachedSlide_IsHiddenOnTheNotesPageToo()
    {
        using TestSceneEnvironment scene = Create();
        using RenderSession session = scene.NewSession(s_hidden);
        PageRef slide = Page(scene, ScenePageKind.Slide);

        Assert.IsEmpty(Pens(session.BuildPage(slide)));
        Assert.IsEmpty(Pens(session.BuildPage(slide with { Kind = ScenePageKind.NotesPage })));
        Assert.IsEmpty(Pens(session.BuildPage(slide)));
    }

    private static TestSceneEnvironment Create()
    {
        var scene = new TestSceneEnvironment(slides: 1);
        Slide slide = scene.Presentation.Slides[0];
        _ = AddInk(slide.Shapes.Shapes, OnSlide);
        GroupShape outer = slide.Shapes.Group([TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "a"), AddInk(slide.Shapes.Shapes, InGroup)]);
        outer.Name = "group";
        _ = AddInk(slide.Layout!.Shapes.Shapes, OnLayout);
        _ = AddInk(slide.Layout.Master!.Shapes.Shapes, OnMaster);
        return scene;
    }

    private static InkShape AddInk(ShapeCollection shapes, float width)
    {
        return shapes.AddInk([ObjectTestScene.Trace(ObjectTestScene.Brush(width), (10, 10, null), (90, 40, null))]);
    }

    private static ScenePage Build(TestSceneEnvironment scene, ScenePageKind kind, RenderOptions options)
    {
        if (kind == ScenePageKind.HandoutPage)
        {
            using RenderSession handouts = scene.NewSession(options with { PageLayout = new HandoutPageLayout { Kind = HandoutKind.One } });
            return handouts.BuildPage(handouts.GetPages(PageSelection.AllSlides).Single());
        }

        using RenderSession session = scene.NewSession(options);
        return session.BuildPage(Page(scene, kind));
    }

    private static PageRef Page(TestSceneEnvironment scene, ScenePageKind kind)
    {
        Slide slide = scene.Presentation.Slides[0];
        return kind switch
        {
            ScenePageKind.Layout => new PageRef(kind, scene.Presentation.Layouts.ToList().IndexOf(slide.Layout!), ElementRef.Of(slide.Layout!)),
            ScenePageKind.Master => new PageRef(kind, 0, ElementRef.Of(slide.Layout!.Master!)),
            _ => new PageRef(kind, 0, ElementRef.Of(slide)),
        };
    }

    // The widths of the pens on a page, the lists that it draws included.
    private static float[] Pens(ScenePage page)
    {
        var found = new List<float>();
        DisplayList list = page.DisplayList;
        Visit(list.Commands, list.Payloads);
        return [.. found.Where(static width => width is OnSlide or InGroup or OnLayout or OnMaster)];

        void Visit(ReadOnlySpan<Command> commands, CommandPayloads payloads)
        {
            foreach (Command command in commands)
            {
                if (command.Opcode == Opcode.StrokePath)
                {
                    found.Add(list.Resources.Strokes[command.AsStrokePath().Stroke].Width);
                }
                else if (command.Opcode == Opcode.DrawList)
                {
                    SubList drawn = list.Resources.SubLists[command.AsDrawList(payloads).SubList];
                    Visit(drawn.Commands, drawn.Payloads);
                }
            }
        }
    }
}
