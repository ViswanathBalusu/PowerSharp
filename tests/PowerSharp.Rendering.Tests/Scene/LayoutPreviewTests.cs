// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene;

/// <summary>Previews of layouts and masters (T07.22.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class LayoutPreviewTests
{
    [TestMethod]
    [Requirement("RR-DOM-010")]
    public void PromptsOfLayoutsAndMasters_AreDrawnOnlyWhenAskedFor()
    {
        using var scene = new TestSceneEnvironment { Fonts = TestFonts.Provider };
        SlideLayout layout = scene.Presentation.Layouts[0];
        (SlideBase Page, string Prompt)[] pages = [(layout, "Add a title"), (scene.Presentation.Masters[0], "Title style")];

        foreach ((SlideBase page, string prompt) in pages)
        {
            Assert.IsTrue(page.Shapes.Shapes.OfType<AutoShape>().Any(static shape => shape.Placeholder is not null && shape.TextBody is not null), "The page has no placeholder with a prompt.");
            string hidden = TestSceneEnvironment.Text(scene.Build(page));
            string shown = TestSceneEnvironment.Text(scene.Build(page, new RenderOptions { ShowPlaceholderPrompts = true }));

            Assert.AreNotEqual(hidden, shown);
            Assert.IsFalse(hidden.Contains(prompt, System.StringComparison.Ordinal), hidden);
            Assert.IsTrue(shown.Contains(prompt, System.StringComparison.Ordinal), shown);
        }
    }

    [TestMethod]
    [Requirement("RR-DOM-011")]
    public void GuidesAndComments_AreNeverDrawn()
    {
        using var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
        Slide slide = scene.Presentation.Slides[0];
        string before = TestSceneEnvironment.Text(scene.BuildSlide(0));

        CommentAuthor author = scene.Presentation.CommentAuthors.Add("Ada", "A");
        _ = slide.Comments.Add(author, "A remark that is not part of the page");
        _ = scene.Presentation.Masters[0].Guides.Add(DrawingGuideOrientation.Vertical, Primitives.Length.FromPoints(100));

        Assert.AreEqual(before, TestSceneEnvironment.Text(scene.BuildSlide(0)));
    }
}
