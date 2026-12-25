// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.SmartArt;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Operations.SmartArt;

/// <summary>Refresh and conversion with the layout engine (T18.25.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-319")]
public sealed class SmartArtDrawingOperationTests
{
    [TestMethod]
    public void Conversion_LaysTheDiagramOutIntoAGroupWithTheTextOfTheNodes()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        var bounds = new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(6), Length.FromInches(4));
        SmartArtFrame frame = slide.Shapes.Shapes.AddSmartArt(bounds, SmartArtLayout.BasicBlockList, new SmartArtCreateOptions { Nodes = [new("Plan"), new("Build")] });
        string reference = ElementRef.Of(frame).ToString();
        ApplyOptions options = ApplyOptions.Default with { Layout = RenderingLayoutServices.Default };

        ApplyResult result = presentation.Apply([new ConvertSmartArtToShapesOperation { Target = reference }], options);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        GroupShape group = slide.Shapes.Shapes.OfType<GroupShape>().Single();
        Assert.AreEqual(reference, ElementRef.Of(group).ToString());
        Assert.IsNotEmpty(group.Shapes);
        Assert.HasCount(group.Shapes.Count, result.Operations[0].Created);
    }
}
