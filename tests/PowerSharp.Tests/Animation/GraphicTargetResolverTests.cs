// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Animation;
using PowerSharp.Tests.Formats.Pptx.Charts;

namespace PowerSharp.Tests.Animation;

/// <summary>Finding the parts of charts and diagrams (T20.06.03).</summary>
[TestClass]
[Requirement("FR-ANI-092")]
[Requirement("FR-ANI-094")]
[Requirement("FR-ANI-095")]
[Requirement("FR-ANI-097")]
public sealed class GraphicTargetResolverTests
{
    private const string Points = "<c:val><c:numLit><c:ptCount val=\"3\"/><c:pt idx=\"0\"><c:v>1</c:v></c:pt><c:pt idx=\"2\"><c:v>3</c:v></c:pt></c:numLit></c:val>";

    [TestMethod]
    [DataRow(null, null, TargetResolutionStatus.Resolved, null)]
    [DataRow(0, null, TargetResolutionStatus.Resolved, 0)]
    [DataRow(4, null, TargetResolutionStatus.Resolved, 1)]
    [DataRow(4, 2, TargetResolutionStatus.Resolved, 1)]
    [DataRow(null, 2, TargetResolutionStatus.Resolved, null)]
    [DataRow(1, null, TargetResolutionStatus.MissingSeries, null)]
    [DataRow(4, 3, TargetResolutionStatus.MissingCategory, null)]
    [DataRow(null, 3, TargetResolutionStatus.MissingCategory, null)]
    public void AChartElement_HasItsSeriesAndCategory(int? series, int? category, TargetResolutionStatus status, int? position)
    {
        // The second series has the index 4, as one has when the series between them were removed.
        string bars = Series(0) + Series(4);
        using Presentation presentation = new ChartDeck { PlotArea = "<c:layout/><c:barChart><c:barDir val=\"col\"/>" + bars + ChartDeck.AxisIds + "</c:barChart>" + ChartDeck.Axes }.Load();
        Slide slide = presentation.Slides[0];
        var chart = (PowerSharp.Charts.ChartFrame)slide.Shapes.FindById(7)!;

        TargetResolution found = new ShapeTarget(7, new ChartElementSubTarget(series, category, ChartBuildStep.PointInSeries)).Resolve(slide);

        Assert.AreEqual((status, 7u), (found.Status, found.Shape!.Id));
        Assert.AreEqual(status == TargetResolutionStatus.Resolved, found.Problem is null);
        Assert.AreEqual(status == TargetResolutionStatus.Resolved ? category : null, found.CategoryIndex);
        if (position is { } expected)
        {
            Assert.AreSame(chart.Chart.Series[expected], found.Series);
        }
        else
        {
            Assert.IsNull(found.Series);
        }
    }

    private static string Series(int index)
    {
        return "<c:ser><c:idx val=\"" + index + "\"/><c:order val=\"" + index + "\"/>" + Points + "</c:ser>";
    }

    [TestMethod]
    public void ADiagramElement_HasItsNode()
    {
        using Presentation presentation = AnimationDeck.Create();
        Slide slide = presentation.Slides[0];
        var bounds = new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(4), Length.FromInches(2));
        SmartArtFrame frame = slide.Shapes.Shapes.AddSmartArt(bounds, options: new SmartArtCreateOptions { Nodes = [new("a"), new("b"), new("c")] });

        foreach (SmartArtNode node in frame.Diagram.Nodes)
        {
            TargetResolution found = new ShapeTarget(frame.Id, new DiagramElementSubTarget(Guid.Parse(node.ModelId), DiagramBuildStep.Shape)).Resolve(slide);
            Assert.AreSame(node, found.Node);

            // PowerPoint names the presentation point that shows the node.
            SmartArtConnection shown = frame.Diagram.Data.GetConnectionsFrom(node.ModelId).First(static connection => connection.Type == ConnectionType.PresentationOf);
            Assert.AreSame(node, new ShapeTarget(frame.Id, new DiagramElementSubTarget(Guid.Parse(shown.DestinationId))).Resolve(slide).Node);
        }

        Assert.IsTrue(new ShapeTarget(frame.Id, new DiagramElementSubTarget(Guid.Empty, DiagramBuildStep.Background)).Resolve(slide).IsResolved);
        TargetResolution missing = new ShapeTarget(frame.Id, new DiagramElementSubTarget(Guid.NewGuid())).Resolve(slide);
        Assert.AreEqual((TargetResolutionStatus.MissingNode, frame.Id), (missing.Status, missing.Shape!.Id));
    }

    [TestMethod]
    public void OtherShapes_HaveNoSuchParts()
    {
        using Presentation presentation = TargetDeck.Create();
        Slide slide = presentation.Slides[0];

        Assert.AreEqual(TargetResolutionStatus.MissingSeries, new ShapeTarget(2, new ChartElementSubTarget(null, null)).Resolve(slide).Status);
        Assert.AreEqual(TargetResolutionStatus.MissingNode, new ShapeTarget(2, new DiagramElementSubTarget(Guid.Empty)).Resolve(slide).Status);
    }

    [TestMethod]
    public void AnOleChartElement_KeepsItsKindAndLevel()
    {
        var element = new OleChartSubTarget(OleChartElementKind.PointInCategory, 3);

        Assert.AreEqual((OleChartElementKind.PointInCategory, 3u), (element.Kind, element.Level));
    }
}
