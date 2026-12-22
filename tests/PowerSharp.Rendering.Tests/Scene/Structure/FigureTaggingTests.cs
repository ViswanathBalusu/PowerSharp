// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Rendering.Tests.Scene.Pictures;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Tagging;

/// <summary>Figures, their descriptions, and artifacts (T24.15.05, FR-SCN-404, FR-SCN-405, FR-SCN-407).</summary>
[TestClass]
public sealed class FigureTaggingTests
{
    [TestMethod]
    public void Picture_IsAFigureWithItsDescription()
    {
        using TestSceneEnvironment scene = NewScene();
        Shape picture = PictureScene.AddPicture(scene, new PictureFill(new Blip(PictureScene.AddImage(scene)), mode: new StretchMode(null)));
        picture.AltText = "A lighthouse";
        picture.AltTextTitle = "Lighthouse";

        Assert.AreEqual("  Figure title=\"Lighthouse\" alt=\"A lighthouse\"\n", Dump(scene));
    }

    [TestMethod]
    public void BlankDescription_CountsAsNone()
    {
        using TestSceneEnvironment scene = NewScene();
        AddBox(scene).AltText = " ";

        Assert.AreEqual("  Figure\n", Dump(scene));
    }

    [TestMethod]
    public void DecorativeShape_IsALayoutArtifact()
    {
        using TestSceneEnvironment scene = NewScene();
        AddBox(scene).IsDecorative = true;

        Assert.AreEqual("  Artifact Layout\n", Dump(scene));
    }

    [TestMethod]
    [DataRow(PlaceholderType.Footer)]
    [DataRow(PlaceholderType.DateTime)]
    [DataRow(PlaceholderType.SlideNumber)]
    public void FooterPlaceholders_ArePaginationArtifacts(PlaceholderType type)
    {
        using TestSceneEnvironment scene = NewScene();
        AddBox(scene, "Footer").Placeholder = new Placeholder(type);

        Assert.AreEqual("  Artifact Pagination\n", Dump(scene));
    }

    [TestMethod]
    [DataRow(null, false, "  Figure alt=\"Child\"\n  P lang=\"en-US\"\n")]
    [DataRow("A chart of boxes", false, "  Figure alt=\"A chart of boxes\"\n    Artifact Layout\n    Artifact Layout\n")]
    [DataRow(null, true, "  Artifact Layout\n")]
    [DataRow("Not used", true, "  Artifact Layout\n")]
    public void Group_IsOneFigureWithADescription_AndNothingWithout(string? altText, bool isDecorative, string expected)
    {
        using TestSceneEnvironment scene = NewScene();
        AutoShape first = AddBox(scene);
        first.AltText = "Child";
        GroupShape group = scene.Presentation.Slides[0].Shapes.Group([first, AddBox(scene, "Text")]);
        group.AltText = altText;
        group.IsDecorative = isDecorative;

        Assert.AreEqual(expected, Dump(scene));
    }

    private static TestSceneEnvironment NewScene()
    {
        return new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
    }

    private static AutoShape AddBox(TestSceneEnvironment scene, string? text = null)
    {
        return scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestSceneEnvironment.Box(100, 50, 200, 100), text);
    }

    private static string Dump(TestSceneEnvironment scene)
    {
        string dump = StructureDump.Of(scene.BuildSlide(0, new RenderOptions { Structure = StructureMode.Tagged }).DisplayList);
        return dump[(dump.IndexOf('\n', StringComparison.Ordinal) + 1)..];
    }
}
