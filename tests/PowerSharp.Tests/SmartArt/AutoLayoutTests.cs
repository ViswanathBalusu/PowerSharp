// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Tests.SmartArt;

/// <summary>The recommended layout applied (T18.31.04, FR-SMA-262).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-262")]
public sealed class AutoLayoutTests
{
    [TestMethod]
    public void AddSmartArt_UsesTheFirstRecommendation()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        SmartArtNodeSpec[] nodes = [new("A", [new("B")]), new("C")];
        var auto = new LayoutRecommendationOptions(SmartArtCategory.Process);

        (SmartArtFrame frame, LayoutRecommendation chosen) = slide.Shapes.Shapes.AddSmartArt(TextToSmartArtTests.Bounds(), nodes, auto);

        Assert.AreEqual(SmartArtLibrary.BuiltIn.RecommendLayouts(nodes, auto)[0].Layout, chosen.Layout);
        Assert.AreEqual(chosen.Layout, frame.Diagram.Layout);
        Assert.AreEqual("1 A, 2 B, 1 C", TextToSmartArtTests.Tree(frame));
    }

    [TestMethod]
    public void SetLayoutAutomatically_ChangesTheLayoutAndKeepsTheNodes()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        SmartArtFrame frame = slide.Shapes.Shapes.AddSmartArt(TextToSmartArtTests.Bounds(), SmartArtLayout.BasicBlockList, new SmartArtCreateOptions { Nodes = [new("A"), new("B")] });

        LayoutRecommendation chosen = frame.Diagram.SetLayoutAutomatically(new LayoutRecommendationOptions(SmartArtCategory.Process));

        Assert.AreEqual(SmartArtCategory.Process, SmartArtLibrary.BuiltIn.Layouts.Single(info => info.Layout == chosen.Layout).Category);
        Assert.AreEqual(chosen.Layout, frame.Diagram.Layout);
        Assert.AreEqual("1 A, 1 B", TextToSmartArtTests.Tree(frame));
    }

    [TestMethod]
    public void CategoryWithoutALayout_AddsNothing()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        int shapes = slide.Shapes.Shapes.Count;

        _ = Assert.ThrowsExactly<PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException>(
            () => slide.Shapes.Shapes.AddSmartArt(TextToSmartArtTests.Bounds(), [new SmartArtNodeSpec("A")], new LayoutRecommendationOptions(SmartArtCategory.Pyramid)));
        Assert.AreEqual(shapes, slide.Shapes.Shapes.Count);
    }
}
