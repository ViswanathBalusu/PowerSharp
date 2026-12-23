// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Rendering.Scene;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Tests.Scene.Testing;

/// <summary>The fixtures of the group "links" (T24.25.07, TR-SCN-015): the rows of the table of spec 24 section 6.16, on a box for each hyperlink, which has its name.</summary>
internal static class LinkFixtures
{
    public static IReadOnlyList<CatalogFixture> All { get; } =
    [
        new("links", "Addresses", static scene => Boxes(
            scene.AddSlide(),
            ("http", Hyperlink.ToUrl("http://example.com/")),
            ("https", Hyperlink.ToUrl("https://example.com/") with { Tooltip = "tip" }),
            ("ftp", Hyperlink.ToUrl("ftp://example.com/a")),
            ("file", Hyperlink.ToUrl("file:///a/b.pdf")),
            ("mail", Hyperlink.ToUrl("mailto:a@example.com?subject=Hi%20there")),
            ("hlinkfile", Hyperlink.OpenFile("docs/a.pdf")))),
        new("links", "Jumps", static scene => Boxes(
            scene.AddSlide(),
            ("next", Hyperlink.NextSlide),
            ("previous", Hyperlink.PreviousSlide),
            ("first", Hyperlink.FirstSlide),
            ("last", Hyperlink.LastSlide),
            ("end", Hyperlink.EndShow),
            ("lastViewed", Hyperlink.LastViewedSlide))),
        new("links", "Slides", Slides, "PS2406"),
        new("links", "Slides_HiddenIncluded", Slides) { Options = new RenderOptions { IncludeHiddenSlides = true } },
        new("links", "Unsafe", Unsafe, "PS2407", "PS2407", "PS2407", "PS2407"),
        new("links", "Unsafe_ScriptsAllowed", Unsafe, "PS2407", "PS2407", "PS2407") { Options = new RenderOptions { AllowScriptLinks = true } },
        new("links", "WithoutTarget", static scene => Boxes(
            scene.AddSlide(),
            ("media", Hyperlink.StartStopMedia),
            ("customShow", Hyperlink.ToCustomShow(NewShow(scene), returnAfter: false)),
            ("noAction", Hyperlink.None))),
        new("links", "Regions", Regions) { HasFonts = true },
        new("links", "Regions_NoLinks", Regions) { HasFonts = true, Options = new RenderOptions { EmitLinks = false } },
    ];

    /// <summary>Links to a slide after a hidden one, to the hidden one and to one that is removed, which resets its link.</summary>
    private static Slide Slides(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        Slide hidden = scene.AddSlide();
        hidden.Hidden = true;
        Slide shown = scene.AddSlide();
        Slide removed = scene.AddSlide();
        _ = Boxes(slide, ("shown", Hyperlink.ToSlide(shown)), ("hidden", Hyperlink.ToSlide(hidden)), ("removed", Hyperlink.ToSlide(removed)));
        scene.Presentation.Slides.Remove(removed);
        return slide;
    }

    private static Slide Unsafe(TestSceneEnvironment scene)
    {
        return Boxes(
            scene.AddSlide(),
            ("script", Hyperlink.ToUrl("javascript:alert(1)", allowUnsafeScheme: true)),
            ("program", Hyperlink.RunProgram("a.exe")),
            ("macro", Hyperlink.RunMacro("m")),
            ("ole", Hyperlink.InvokeOleVerb(1)));
    }

    /// <summary>A text of two lines in a box with a link of its own, a turned shape, and a group with a link of its own on one of its children.</summary>
    private static Slide Regions(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        AutoShape text = TextFixtures.AddBox(slide, "text", 50, 50, 100, 60);
        text.ClickAction = Hyperlink.LastSlide;
        RunProperties format = TextFixtures.Format();
        format.ClickHyperlink = Hyperlink.FirstSlide;
        _ = text.TextBody!.Paragraphs[0].AppendRun("one two three", format);
        AutoShape turned = SceneDeckFactory.AddPlain(slide.Shapes.Shapes, "turned", SceneDeckFactory.Red, 200, 50);
        turned.Transform = turned.Transform! with { Rotation = Angle.FromDegrees(90) };
        turned.ClickAction = Hyperlink.EndShow;
        AutoShape child = SceneDeckFactory.AddPlain(slide.Shapes.Shapes, "child", SceneDeckFactory.Green, 350, 50);
        AutoShape other = SceneDeckFactory.AddPlain(slide.Shapes.Shapes, "other", SceneDeckFactory.Blue, 500, 150);
        GroupShape group = slide.Shapes.Group([child, other]);
        group.Name = "group";
        group.ClickAction = Hyperlink.PreviousSlide;
        child.ClickAction = Hyperlink.NextSlide;
        return slide;
    }

    private static CustomShow NewShow(TestSceneEnvironment scene)
    {
        CustomShowCollection shows = scene.Presentation.CustomShows;
        return shows.Add("show " + shows.Count, [scene.Presentation.Slides[0]]);
    }

    private static Slide Boxes(Slide slide, params ReadOnlySpan<(string Name, Hyperlink Link)> links)
    {
        for (int i = 0; i < links.Length; i++)
        {
            SceneDeckFactory.AddPlain(slide.Shapes.Shapes, links[i].Name, SceneDeckFactory.Red, 50 + (150 * i), 50).ClickAction = links[i].Link;
        }

        return slide;
    }
}
