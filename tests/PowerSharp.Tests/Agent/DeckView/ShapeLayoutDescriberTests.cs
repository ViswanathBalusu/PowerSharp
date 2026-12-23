// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.DeckViewShapes;

/// <summary>The Layout fields of grouped, rotated and connected shapes (FR-SHP-441, T09.16.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-441")]
[Requirement("TR-SHP-013")]
public sealed class ShapeLayoutDescriberTests
{
    private static readonly string[] s_locks = ["noMove", "noChangeAspect"];

    [TestMethod]
    public void ARotatedShape_HasItsBoundsGeometryAdjustmentsAndLocks()
    {
        (Presentation deck, Slide slide) = ShapeViews.NewSlide();
        using (deck)
        {
            AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.RoundRectangle, ShapeViews.Box(96, 54, 192, 108));
            shape.Transform = shape.Transform! with { Rotation = Angle.FromDegrees(30) };
            shape.Locks = ShapeLockFlags.Move | ShapeLockFlags.AspectRatio;

            JsonElement view = ShapeViews.Shape(deck, shape, DetailLevel.Layout);

            Assert.AreEqual("roundRect", view.GetProperty("geometry").GetString());
            Assert.IsFalse(view.TryGetProperty("adjustments", out _), "Only values that differ from the defaults are written.");
            Assert.AreEqual(10.0, view.GetProperty("bounds").GetProperty("xPct").GetDouble());
            Assert.AreEqual(30.0, view.GetProperty("rotation").GetDouble());
            CollectionAssert.AreEquivalent(s_locks, view.GetProperty("locks").EnumerateArray().Select(static x => x.GetString()).ToArray());

            var rounded = (PresetGeometry)shape.Geometry!;
            shape.Geometry = rounded.WithAdjustment("adj", 30_000);
            Assert.AreEqual(30_000, ShapeViews.Shape(deck, shape, DetailLevel.Layout).GetProperty("adjustments").GetProperty("adj").GetInt64());
        }
    }

    [TestMethod]
    public void GroupedShapes_AreNumberedInPaintOrderOfTheSlide()
    {
        (Presentation deck, Slide slide) = ShapeViews.NewSlide();
        using (deck)
        {
            AutoShape first = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, ShapeViews.Box(0, 0, 10, 10));
            var group = new GroupShape();
            slide.Shapes.Shapes.Add(group);
            AutoShape child = group.Shapes.AddAutoShape(PresetShape.Rectangle, ShapeViews.Box(20, 0, 10, 10));
            AutoShape last = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, ShapeViews.Box(40, 0, 10, 10));

            long[] order = [.. new Shape[] { first, group, child, last }.Select(shape => ShapeViews.Shape(deck, shape, DetailLevel.Layout).GetProperty("paintOrder").GetInt64())];

            CollectionAssert.AreEqual(new long[] { 0, 1, 2, 3 }, order);
            Assert.AreEqual(0, ShapeViews.Shape(deck, child, DetailLevel.Layout).GetProperty("zOrder").GetInt64());
        }
    }

    [TestMethod]
    public void AConnectedConnector_NamesItsEndsAndItsRouting()
    {
        (Presentation deck, Slide slide) = ShapeViews.NewSlide();
        using (deck)
        {
            AutoShape left = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, ShapeViews.Box(0, 0, 50, 50));
            AutoShape right = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, ShapeViews.Box(200, 0, 50, 50));
            Connector connector = slide.Shapes.Shapes.AddConnector(ConnectorRouting.Elbow, ConnectorEndpoint.To(left, 3), ConnectorEndpoint.To(right, 1));

            JsonElement view = ShapeViews.Shape(deck, connector, DetailLevel.Layout).GetProperty("connector");

            Assert.AreEqual(ElementRef.Of(left).ToString(), view.GetProperty("start").GetProperty("ref").GetString());
            Assert.AreEqual(3, view.GetProperty("start").GetProperty("site").GetInt32());
            Assert.AreEqual(ElementRef.Of(right).ToString(), view.GetProperty("end").GetProperty("ref").GetString());
            Assert.AreEqual("elbow", view.GetProperty("routing").GetString());
        }
    }
}
