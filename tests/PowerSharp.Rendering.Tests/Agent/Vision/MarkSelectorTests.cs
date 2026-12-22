// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Pictures;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Vision;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Vision;

/// <summary>Which elements get marks (T38.05.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-172")]
public sealed class MarkSelectorTests
{
    [TestMethod]
    [DataRow(MarkScope.TopLevelShapes, "back,group,picture")]
    [DataRow(MarkScope.AllShapes, "back,group,one,two,picture")]
    [DataRow(MarkScope.TextShapes, "back,two")]
    [DataRow(MarkScope.PicturesAndFrames, "picture")]
    public void AScope_ListsItsElementsInDrawingOrder(MarkScope scope, string expected)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Slide slide = scene.Presentation.Slides[0];
        VisionScene.AddBox(slide, "back", 0, 0, 900, 500).TextBody!.SetText("Back");
        AutoShape one = VisionScene.AddBox(slide, "one", 100, 100, 100, 100);
        AutoShape two = VisionScene.AddBox(slide, "two", 150, 150, 100, 100);
        two.TextBody!.SetText("Two");
        slide.Shapes.Group([one, two]).Name = "group";
        slide.Shapes.Shapes.AddPicture(scene.Presentation.Images.Add(OnePixel).Reference, TestSceneEnvironment.Box(500, 100, 80, 80)).Name = "picture";

        // Neither what is outside of the slide nor what is hidden is in the image.
        _ = VisionScene.AddBox(slide, "outside", 2000, 100, 100, 100);
        VisionScene.AddBox(slide, "hidden", 300, 300, 100, 100).IsHidden = true;

        MarkMap map = scene.Render(new VisionRenderOptions { MarkScope = scope, MaxLongEdge = 400 }).Marks;

        var names = slide.Shapes.Descendants().ToDictionary(ElementRef.Of, static shape => shape.Name);
        Assert.AreEqual(expected, string.Join(',', map.Entries.Select(entry => names[entry.Ref])));
        CollectionAssert.AreEqual(Enumerable.Range(1, map.Entries.Count).ToArray(), map.Entries.Select(static entry => entry.Mark).ToArray());
    }

    // A PNG of one pixel.
    private static byte[] OnePixel { get; } = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
}
