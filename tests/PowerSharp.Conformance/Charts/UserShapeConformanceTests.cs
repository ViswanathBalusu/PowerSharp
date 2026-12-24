// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;

namespace PowerSharp.Conformance.Charts;

/// <summary>T16.15.05: the drawing that the first user shape of a chart makes is valid.</summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
[Requirement("SR-CHM-111")]
public sealed class UserShapeConformanceTests
{
    [TestMethod]
    public void TheFirstUserShapes_AreValid()
    {
        using var presentation = Presentation.Create();
        ChartFrame frame = presentation.Slides.Add(presentation.Masters[0].Layouts.Single(static layout => layout.Name == "Blank")).Shapes.Shapes
            .AddChart(ChartType.ClusteredColumn, new Rect2D(Length.FromPoints(50), Length.FromPoints(50), Length.FromPoints(400), Length.FromPoints(300)));
        ChartUserShapes drawing = frame.Chart.GetOrCreateUserShapes();
        AutoShape note = drawing.Shapes.AddTextBox(default, "Best quarter");
        drawing.SetAnchor(note, new ChartShapeAnchor(ChartShapeAnchorKind.RelativeSize, 0.1, 0.1, 0.4, 0.2, null, null));
        AutoShape ring = drawing.Shapes.AddAutoShape(PresetShape.Ellipse, default);
        ring.AltText = "The best quarter";
        drawing.SetAnchor(ring, new ChartShapeAnchor(ChartShapeAnchorKind.AbsoluteSize, 0.5, 0.5, null, null, Length.FromPoints(30), Length.FromPoints(20)));
        Connector line = drawing.Shapes.AddLine(new Point2D(Length.FromPoints(200), Length.FromPoints(60)), new Point2D(Length.FromPoints(100), Length.FromPoints(150)));
        drawing.SetAnchor(line, new ChartShapeAnchor(ChartShapeAnchorKind.RelativeSize, 0.25, 0.2, 0.5, 0.5, null, null));

        byte[] file = ChartScenarios.Save(presentation);

        SchemaAssert.Valid(file);
        using var again = Presentation.Load(new System.IO.MemoryStream(file));
        Assert.HasCount(3, ChartScenarios.ChartOf(again).UserShapes!.Shapes);
    }
}
