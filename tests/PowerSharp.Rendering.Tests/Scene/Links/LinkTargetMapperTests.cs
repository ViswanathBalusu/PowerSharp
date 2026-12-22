// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Tests.Scene.Links;

[TestClass]
public sealed class LinkTargetMapperTests
{
    [TestMethod]
    [DataRow("http://example.com/a")]
    [DataRow("https://example.com/a?b=1#c")]
    [DataRow("ftp://example.com/f")]
    [DataRow("file:///c:/a.txt")]
    public void Map_ExternalTarget_IsAUri(string url)
    {
        Assert.AreEqual(new UriLinkTarget(url), Map(Hyperlink.ToUrl(url)).Target);
    }

    [TestMethod]
    public void Map_Mail_IsAnEmailWithItsSubject()
    {
        Assert.AreEqual(new EmailLinkTarget("a@example.com", "Hi there"), Map(Hyperlink.ToUrl("mailto:a@example.com?cc=b&subject=Hi%20there")).Target);
        Assert.AreEqual(new EmailLinkTarget("a@example.com", null), Map(Hyperlink.ToUrl("MAILTO:a@example.com")).Target);
    }

    [TestMethod]
    public void Map_ShowJumps_AreNamedActions()
    {
        Assert.AreEqual(new NamedLinkTarget(LinkAction.NextPage), Map(Hyperlink.NextSlide).Target);
        Assert.AreEqual(new NamedLinkTarget(LinkAction.PreviousPage), Map(Hyperlink.PreviousSlide).Target);
        Assert.AreEqual(new NamedLinkTarget(LinkAction.FirstPage), Map(Hyperlink.FirstSlide).Target);
        Assert.AreEqual(new NamedLinkTarget(LinkAction.LastPage), Map(Hyperlink.LastSlide).Target);
        Assert.AreEqual(new NamedLinkTarget(LinkAction.EndShow), Map(Hyperlink.EndShow).Target);
        Assert.AreEqual(new NamedLinkTarget(LinkAction.PreviousPage), Map(Hyperlink.LastViewedSlide).Target);
    }

    [TestMethod]
    public void Map_File_IsTheUriOfTheFile()
    {
        Assert.AreEqual(new UriLinkTarget("docs/a.pdf"), Map(Hyperlink.OpenFile("docs/a.pdf")).Target);
    }

    [TestMethod]
    public void Map_ProgramMacroAndOle_AreDroppedWithPs2407()
    {
        foreach (Hyperlink link in new[] { Hyperlink.RunProgram("a.exe"), Hyperlink.RunMacro("m"), Hyperlink.InvokeOleVerb(1) })
        {
            LinkMapping mapping = Map(link);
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
        Assert.AreEqual(new UriLinkTarget("javascript:alert(1)"), LinkTargetMapper.Map(link, [], allowScriptLinks: true).Target);
        Assert.IsNull(LinkTargetMapper.Map(Hyperlink.ToUrl("vbscript:x", allowUnsafeScheme: true), [], allowScriptLinks: true).Target);
    }

    [TestMethod]
    public void Resolve_SlideJump_IsThePageOrPs2406ForAHiddenSlide()
    {
        SceneLinkTarget? second = null;
        SceneLinkTarget? hidden = null;
        TestSceneEnvironment? environment = null;
        var components = new SceneComponents
        {
            Overlay = new TestStage(page =>
            {
                Presentation presentation = environment!.Presentation;
                IReadOnlyList<PageRef> pages = PageEnumerator.GetPages(page.Snapshot, page.Request.Caches, PageSelection.AllSlides);
                second = LinkTargetMapper.Resolve(Hyperlink.ToSlide(presentation.Slides[2]), pages, page, "slide:x");
                hidden = LinkTargetMapper.Resolve(Hyperlink.ToSlide(presentation.Slides[1]), pages, page, "slide:x");
            }),
        };
        using var scene = new TestSceneEnvironment(slides: 3) { Builder = new SceneBuilder(components) };
        environment = scene;
        scene.Presentation.Slides[1].Hidden = true;

        _ = scene.BuildSlide(0);

        Assert.AreEqual(new PageLinkTarget(1), second);
        Assert.IsNull(hidden);
        scene.Sink.AssertCodes("PS2406");
    }

    [TestMethod]
    public void MapClick_IgnoresTheHoverLink()
    {
        using var scene = new TestSceneEnvironment();
        AutoShape box = TestSceneEnvironment.AddBox(scene.AddSlide().Shapes.Shapes, "a");
        box.HoverAction = Hyperlink.NextSlide;
        Assert.AreEqual(default, LinkTargetMapper.MapClick(box, [], allowScriptLinks: false));

        box.ClickAction = Hyperlink.EndShow with { Tooltip = "t", EndSounds = true };
        Assert.AreEqual(new NamedLinkTarget(LinkAction.EndShow), LinkTargetMapper.MapClick(box, [], allowScriptLinks: false).Target);
    }

    private static LinkMapping Map(Hyperlink link)
    {
        return LinkTargetMapper.Map(link, [], allowScriptLinks: false);
    }
}
