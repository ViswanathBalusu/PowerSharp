// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.Docs;

/// <summary>Compiles and runs the code of <c>docs/guide/shapes-and-geometry.md</c> (T09.27.02) and checks that the page is in step with it.</summary>
[TestClass]
[Requirement("IR-SHP-012")]
public sealed partial class ShapeGuideSnippetTests
{
    [TestMethod]
    public void GuideProgram_Runs()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        ShapeCollection shapes = slide.Shapes.Shapes;
        AutoShape start = shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(Length.FromInches(1), Length.FromInches(2), Length.FromInches(2), Length.FromInches(1)), "Start");
        start.Name = "Start";
        start.AltText = "The first step";
        AutoShape decision = shapes.AddAutoShape(PresetShape.FlowChartDecision, new Rect2D(Length.FromInches(5), Length.FromInches(2), Length.FromInches(2), Length.FromInches(1)), "Ready?");
        Shape? found = slide.Shapes.FindById(start.Id);

        Assert.AreSame(start, found);

        shapes.SendToBack(decision);
        shapes.BringForward(decision, ZOrderStep.OnePosition);

        Assert.AreEqual(1, decision.ZIndex);

        start.Transform = start.Transform! with { Rotation = Angle.FromDegrees(90) };
        ShapeFrame frame = start.GetEffectiveFrame().Value;
        Rect2D before = frame.Bounds;
        Rect2D after = start.GetSlideBounds(BoundsKind.RotatedFrame);
        start.Transform = start.Transform with { Rotation = null };

        Assert.AreEqual(Length.FromInches(2), before.Width);
        Assert.AreEqual(Length.FromInches(1), after.Width);
        Assert.AreEqual(Length.FromInches(2), after.Height);

        AutoShape left = shapes.AddAutoShape(PresetShape.Ellipse, new Rect2D(Length.FromInches(1), Length.FromInches(4), Length.FromInches(1), Length.FromInches(1)));
        AutoShape right = shapes.AddAutoShape(PresetShape.Ellipse, new Rect2D(Length.FromInches(3), Length.FromInches(4), Length.FromInches(1), Length.FromInches(1)));
        GroupShape group = slide.Shapes.Group([left, right]);
        DeclaredGroupTransform space = group.Transform!;
        group.Transform = space with { Extent = new Size2D(space.Extent!.Value.Width * 2, space.Extent.Value.Height * 2) };
        Rect2D doubled = left.GetSlideBounds();
        UngroupResult parts = slide.Shapes.Ungroup(group);
        UngroupDrops lost = parts.Dropped;

        Assert.AreEqual(Length.FromInches(2), doubled.Width);
        Assert.AreEqual(UngroupDrops.None, lost);
        Assert.AreEqual(Length.FromInches(2), left.GetSlideBounds().Width);

        start.Geometry = PresetGeometry.Create(PresetShape.RoundRectangle);
        var rounded = (PresetGeometry)start.Geometry;
        AdjustmentInfo corner = rounded.DescribeAdjustments()[0];
        start.Geometry = rounded.WithAdjustment(corner.Name, 40_000);

        Assert.AreEqual(40_000L, ((PresetGeometry)start.Geometry).GetAdjustment("adj"));

        CustomGeometry flag = CustomGeometry.CreateBuilder()
            .BeginPath(Length.FromInches(2), Length.FromInches(1))
            .MoveTo(Length.Zero, Length.Zero)
            .LineTo(Length.FromInches(2), Length.Zero)
            .LineTo(Length.FromInches(1.5), Length.FromInches(0.5))
            .LineTo(Length.FromInches(2), Length.FromInches(1))
            .LineTo(Length.Zero, Length.FromInches(1))
            .Close()
            .EndPath()
            .AddConnectionSite(Length.Zero, Length.FromInches(0.5), Angle.FromDegrees(180))
            .Build();
        decision.Geometry = flag;

        Assert.AreEqual(flag, decision.Geometry);

        AutoShape drop = shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(Length.FromInches(8), Length.FromInches(4), Length.FromInches(1), Length.FromInches(1)));
        drop.Geometry = CustomGeometry.FromSvgPathData("M50 0 C80 40 90 55 90 70 A40 30 0 0 1 10 70 C10 55 20 40 50 0 Z", new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, 100, 100) });
        string path = SvgPathWriter.ToSvgPathData(drop.Geometry, Length.FromInches(1), Length.FromInches(1));
        var star = PresetGeometry.Create(PresetShape.Star5).ToCustomGeometry(Length.FromInches(1), Length.FromInches(1));

        Assert.StartsWith("M", path);
        Assert.HasCount(1, star.Paths);

        Connector arrow = shapes.AddConnector(ConnectorRouting.Elbow, ConnectorEndpoint.To(start, 3), ConnectorEndpoint.To(decision, 0));
        Connector line = shapes.AddLine(new Point2D(Length.FromInches(1), Length.FromInches(6)), new Point2D(Length.FromInches(9), Length.FromInches(6)));
        ConnectionEnd glued = arrow.Start!.Value;

        Assert.AreEqual(start.Id, glued.ShapeId);
        Assert.IsNull(line.Start);

        presentation.ConnectorUpdate = ConnectorUpdate.Reroute;
        decision.Transform = decision.Transform! with { Offset = new Point2D(Length.FromInches(5), Length.FromInches(3)) };
        arrow.Reroute();

        Assert.AreEqual(decision.Id, arrow.End!.Value.ShapeId);

        slide.Shapes.Align([left, right, drop], ShapeAlignment.Middle, new AlignOptions { RelativeTo = AlignReference.KeyShape, KeyShape = left });
        slide.Shapes.Distribute([left, right, drop], DistributeDirection.Horizontal, new DistributeOptions { Spacing = Length.FromInches(0.5) });

        Rect2D middle = right.GetSlideBounds();
        Assert.AreEqual(left.GetSlideBounds().Center.Y, middle.Center.Y);
        Assert.AreEqual(Length.FromInches(0.5), middle.Left - left.GetSlideBounds().Right);
    }

    [TestMethod]
    public void GuideCode_IsTheCodeThatThisTestCompiles()
    {
        var compiled = File.ReadAllLines(RepositoryFiles.Path("tests/PowerSharp.Tests/Docs/ShapeGuideSnippetTests.cs")).Select(static line => line.Trim()).ToHashSet(StringComparer.Ordinal);
        string[] blocks = [.. CodeBlock().Matches(File.ReadAllText(RepositoryFiles.Path("docs/guide/shapes-and-geometry.md"))).Select(static match => match.Groups[1].Value)];

        Assert.HasCount(10, blocks);
        foreach (string line in blocks.SelectMany(static block => block.Split('\n')).Select(static line => line.Trim()))
        {
            Assert.IsTrue(line.Length == 0 || compiled.Contains(line), "The guide has a line that the test does not compile: " + line);
        }
    }

    [GeneratedRegex("```csharp\r?\n(.*?)```", RegexOptions.Singleline)]
    private static partial Regex CodeBlock();
}
