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

/// <summary>The Full fields of shapes (FR-SHP-442, T09.16.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-442")]
[Requirement("TR-SHP-013")]
public sealed class ShapeFullDescriberTests
{
    [TestMethod]
    public void ACustomShape_IsSummarizedByCounts_AndItsFlagsAreWritten()
    {
        (Presentation deck, Slide slide) = ShapeViews.NewSlide();
        using (deck)
        {
            AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, ShapeViews.Box(0, 0, 100, 100));
            var side = Length.FromPoints(100);
            shape.Geometry = CustomGeometry.CreateBuilder()
                .BeginPath(side, side)
                .MoveTo(Length.Zero, Length.Zero)
                .LineTo(side, Length.Zero)
                .LineTo(side, side)
                .Close()
                .Build();
            shape.BlackWhiteMode = BlackWhiteMode.Gray;

            JsonElement view = ShapeViews.Shape(deck, shape, DetailLevel.Full);

            Assert.AreEqual(1, view.GetProperty("customGeometry").GetProperty("paths").GetInt32());
            Assert.AreEqual(4, view.GetProperty("customGeometry").GetProperty("segments").GetInt32());
            Assert.AreEqual(0, view.GetProperty("customGeometry").GetProperty("sites").GetInt32());
            Assert.AreEqual("custom", view.GetProperty("geometry").GetString());
            Assert.AreEqual("gray", view.GetProperty("blackWhiteMode").GetString());
            Assert.IsFalse(ShapeViews.Shape(deck, shape, DetailLevel.Layout).TryGetProperty("customGeometry", out _));
        }
    }
}
