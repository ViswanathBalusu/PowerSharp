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

/// <summary>The Content fields of shapes (FR-SHP-440), which <c>ContentContributor</c> writes.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-440")]
[Requirement("TR-SHP-013")]
public sealed class ShapeContentDescriberTests
{
    [TestMethod]
    public void EveryShape_HasItsKindNameAndAlternativeText_AndAGroupItsChildren()
    {
        (Presentation deck, Slide slide) = ShapeViews.NewSlide();
        using (deck)
        {
            AutoShape box = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, ShapeViews.Box(10, 10, 100, 50));
            box.Name = "Box";
            box.AltText = "a box";
            box.AltTextTitle = "Title";
            box.ClickAction = Hyperlink.ToUrl("https://example.com/");
            Connector line = slide.Shapes.Shapes.AddConnector(ConnectorRouting.Elbow, ConnectorEndpoint.At(new Point2D(Length.Zero, Length.Zero)), ConnectorEndpoint.At(new Point2D(Length.FromPoints(50), Length.FromPoints(50))));
            var group = new GroupShape { Name = "Group" };
            slide.Shapes.Shapes.Add(group);
            AutoShape child = group.Shapes.AddAutoShape(PresetShape.Ellipse, ShapeViews.Box(20, 20, 30, 30));
            child.IsDecorative = true;

            JsonElement view = ShapeViews.Shape(deck, box, DetailLevel.Content);
            JsonElement grouped = ShapeViews.Shape(deck, group, DetailLevel.Content);

            Assert.AreEqual("autoShape", view.GetProperty("kind").GetString());
            Assert.AreEqual("Box", view.GetProperty("name").GetString());
            Assert.AreEqual("a box", view.GetProperty("altText").GetString());
            Assert.AreEqual("Title", view.GetProperty("altTitle").GetString());
            Assert.AreEqual("url", view.GetProperty("hyperlink").GetProperty("action").GetString());
            Assert.AreEqual("connector", ShapeViews.Shape(deck, line, DetailLevel.Content).GetProperty("kind").GetString());
            Assert.AreEqual("group", grouped.GetProperty("kind").GetString());
            Assert.IsTrue(grouped.GetProperty("children")[0].GetProperty("decorative").GetBoolean());
        }
    }
}
