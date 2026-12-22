// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Tags;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Tests.Scene.Links;

[TestClass]
public sealed class LinkTargetMapperTests
{
    private static readonly OutputPages s_noPages = new(static () => [], static _ => []);

    [TestMethod]
    [DataRow("http://example.com/a")]
    [DataRow("https://example.com/a?b=1#c")]
    [DataRow("ftp://example.com/f")]
    [DataRow("file:///c:/a.txt")]
    public void Map_ExternalTarget_IsAUri(string url)
    {
        Assert.AreEqual(LinkTarget.ToUri(url), Map(Hyperlink.ToUrl(url)).Target);
    }

    [TestMethod]
    public void Map_Mail_IsAnEmailWithItsSubject()
    {
        Assert.AreEqual(LinkTarget.ToEmail("a@example.com", "Hi there"), Map(Hyperlink.ToUrl("mailto:a@example.com?cc=b&subject=Hi%20there")).Target);
        Assert.AreEqual(LinkTarget.ToEmail("a@example.com", null), Map(Hyperlink.ToUrl("MAILTO:a@example.com")).Target);
    }

    [TestMethod]
    public void Map_ShowJumps_AreNamedActions()
    {
        Assert.AreEqual(LinkTarget.ToAction(NamedAction.NextPage), Map(Hyperlink.NextSlide).Target);
        Assert.AreEqual(LinkTarget.ToAction(NamedAction.PreviousPage), Map(Hyperlink.PreviousSlide).Target);
        Assert.AreEqual(LinkTarget.ToAction(NamedAction.FirstPage), Map(Hyperlink.FirstSlide).Target);
        Assert.AreEqual(LinkTarget.ToAction(NamedAction.LastPage), Map(Hyperlink.LastSlide).Target);
        Assert.AreEqual(LinkTarget.ToAction(NamedAction.EndShow), Map(Hyperlink.EndShow).Target);
        Assert.AreEqual(LinkTarget.ToAction(NamedAction.PreviousPage), Map(Hyperlink.LastViewedSlide).Target);
    }

    [TestMethod]
    public void Map_File_IsTheUriOfTheFile()
    {
        Assert.AreEqual(LinkTarget.ToUri("docs/a.pdf"), Map(Hyperlink.OpenFile("docs/a.pdf")).Target);
    }

    [TestMethod]
    public void Map_ProgramMacroAndOle_AreDroppedWithPs2407()
    {
        foreach (Hyperlink link in new[] { Hyperlink.RunProgram("a.exe"), Hyperlink.RunMacro("m"), Hyperlink.InvokeOleVerb(1) })
        {
            MappedLink mapping = Map(link);
            Assert.IsNull(mapping.Target);
            Assert.AreEqual("PS2407", mapping.Dropped!.Code.ToString());
        }
    }

    [TestMethod]
    public void Map_MediaAndNoAction_AreNoLink()
    {
        Assert.AreEqual(default, Map(Hyperlink.StartStopMedia));
        Assert.AreEqual(default, Map(Hyperlink.None));
    }

    [TestMethod]
    public void Map_Script_IsKeptOnlyWhenAllowed()
    {
        var link = Hyperlink.ToUrl("javascript:alert(1)", allowUnsafeScheme: true);

        Assert.AreEqual("PS2407", Map(link).Dropped!.Code.ToString());
        Assert.AreEqual(LinkTarget.ToUri("javascript:alert(1)"), LinkTargetMapper.MapLink(link, s_noPages, allowScriptLinks: true).Target);
        Assert.IsNull(LinkTargetMapper.MapLink(Hyperlink.ToUrl("vbscript:x", allowUnsafeScheme: true), s_noPages, allowScriptLinks: true).Target);
    }

    [TestMethod]
    public void Resolve_SlideJump_IsThePageOrPs2406ForAHiddenSlide()
    {
        LinkTarget? second = null;
        LinkTarget? hidden = null;
        TestSceneEnvironment? environment = null;
        var components = new SceneComponents
        {
            Overlay = new TestStage(page =>
            {
                Presentation presentation = environment!.Presentation;
                second = LinkTargetMapper.Resolve(Hyperlink.ToSlide(presentation.Slides[2]), page, "slide:x");
                hidden = LinkTargetMapper.Resolve(Hyperlink.ToSlide(presentation.Slides[1]), page, "slide:x");
            }),
        };
        using var scene = new TestSceneEnvironment(slides: 3) { Builder = new SceneBuilder(components) };
        environment = scene;
        scene.Presentation.Slides[1].Hidden = true;

        _ = scene.BuildSlide(0);

        Assert.AreEqual(LinkTarget.ToPage(1), second);
        Assert.IsNull(hidden);
        scene.Sink.AssertCodes("PS2406");
    }

    [TestMethod]
    public void MapClick_IgnoresTheHoverLink()
    {
        using var scene = new TestSceneEnvironment();
        AutoShape box = TestSceneEnvironment.AddBox(scene.AddSlide().Shapes.Shapes, "a");
        box.HoverAction = Hyperlink.NextSlide;
        Assert.AreEqual(default, LinkTargetMapper.MapClick(box, s_noPages, allowScriptLinks: false));

        box.ClickAction = Hyperlink.EndShow with { Tooltip = "t", EndSounds = true };
        Assert.AreEqual(LinkTarget.ToAction(NamedAction.EndShow, "t"), LinkTargetMapper.MapClick(box, s_noPages, allowScriptLinks: false).Target);
    }

    private static MappedLink Map(Hyperlink link)
    {
        return LinkTargetMapper.MapLink(link, s_noPages, allowScriptLinks: false);
    }
}
