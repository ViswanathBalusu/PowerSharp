// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt;

[TestClass]
[Requirement("FR-SMA-150")]
[Requirement("FR-SMA-151")]
public sealed class LayoutServiceTests
{
    private const string Row = """
        <layoutNode name="root"><alg type="lin"/><constrLst><constr type="w" for="ch" val="30"/><constr type="h" for="ch" val="20"/></constrLst>
        <forEach axis="ch" ptType="node"><layoutNode name="item"><alg type="tx"/><shape type="rect"/><presOf axis="self"/></layoutNode></forEach></layoutNode>
        """;

    [TestMethod]
    public void DocumentWithoutNodes_GivesAnEmptyDrawing()
    {
        using var diagram = new TestDiagram(Row, []);

        SmartArtLayoutResult result = Layout(diagram);

        Assert.IsEmpty(result.Drawing.Shapes);
        Assert.IsEmpty(result.Fit);
        Assert.IsEmpty(result.Diagnostics);
    }

    [TestMethod]
    public void Layout_DoesNotChangeTheModel()
    {
        using var diagram = new TestDiagram(Row, TestDiagram.Nodes(3));
        long version = diagram.Presentation.Version;
        SmartArtDrawing? drawing = diagram.Diagram.Drawing;

        SmartArtLayoutResult result = Layout(diagram);

        Assert.HasCount(3, result.Drawing.Shapes);
        Assert.AreEqual(version, diagram.Presentation.Version);
        Assert.AreSame(drawing, diagram.Diagram.Drawing);
    }

    [TestMethod]
    public void Shapes_BelongToThePointsOfTheModel()
    {
        using var diagram = new TestDiagram(Row, TestDiagram.Nodes(2));

        SmartArtLayoutResult result = Layout(diagram);

        string[] expected = [.. diagram.Diagram.Nodes.Select(node => diagram.Diagram.Data.GetPresentationPoints(node.ModelId).Single().ModelId)];
        Assert.AreSequenceEqual(expected, result.Drawing.Shapes.Select(static shape => shape.ModelId).ToArray());
        Assert.AreSequenceEqual(diagram.Diagram.Nodes.Select(static node => (SmartArtNodeKey?)node.Key).ToArray(), result.Fit.Select(static fit => fit.Node).ToArray());
        Assert.AreEqual(36, result.Fit[0].FontSizePt);
    }

    [TestMethod]
    public void Request_LeavesOutWhatIsNotWanted()
    {
        using var diagram = new TestDiagram(Row, TestDiagram.Nodes(2));

        SmartArtLayoutResult result = new SmartArtLayoutService(diagram.Fonts).Layout(diagram.Frame, new SmartArtLayoutRequest(ProduceDrawing: false, ReportFit: false), CancellationToken.None);

        Assert.IsEmpty(result.Drawing.Shapes);
        Assert.IsEmpty(result.Fit);
    }

    [TestMethod]
    public void Cancellation_StopsTheLayout()
    {
        using var diagram = new TestDiagram(Row, TestDiagram.Nodes(2));
        _ = Assert.ThrowsExactly<OperationCanceledException>(() => new SmartArtLayoutService(diagram.Fonts).Layout(diagram.Frame, new SmartArtLayoutRequest(), new CancellationToken(true)));
    }

    [TestMethod]
    public void MissingDefinition_IsReported()
    {
        using var diagram = new TestDiagram(Row, TestDiagram.Nodes(2));
        diagram.Diagram.Definitions = null;

        SmartArtLayoutResult result = Layout(diagram);

        Assert.IsEmpty(result.Drawing.Shapes);
        Assert.AreEqual("PS1805", result.Diagnostics.Single().Code.ToString());
    }

    [TestMethod]
    public void RenderingServices_HaveTheService()
    {
        Assert.IsNotNull(RenderingLayoutServices.Default.SmartArt);
        using var diagram = new TestDiagram(Row, []);
        Assert.IsNotNull(RenderingLayoutServices.Create(diagram.Fonts).SmartArt);
    }

    private static SmartArtLayoutResult Layout(TestDiagram diagram)
    {
        return new SmartArtLayoutService(diagram.Fonts).Layout(diagram.Frame, new SmartArtLayoutRequest(), CancellationToken.None);
    }
}
