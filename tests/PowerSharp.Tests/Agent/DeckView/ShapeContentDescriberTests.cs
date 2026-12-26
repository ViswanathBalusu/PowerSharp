// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Charts;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;
using PowerSharp.Tests.Formats.Pptx.Media;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.Media.Models;
using PowerSharp.Tests.Shapes;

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

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DataRow(DetailLevel.Content)]
    [DataRow(DetailLevel.Layout)]
    [DataRow(DetailLevel.Style)]
    public void ASlideWithEveryKind_MatchesTheGolden(DetailLevel detail)
    {
        using Presentation deck = EveryKind();
        Slide slide = deck.Slides[0];

        CollectionAssert.AreEquivalent(Enum.GetValues<ShapeKind>(), slide.Shapes.Shapes.Select(static shape => shape.Kind).Distinct().ToArray(), "The slide has every kind.");
        var options = new DescribeOptions(detail, [ElementRef.Of(slide)], IncludeHidden: true);
        using var view = JsonDocument.Parse(deck.Describe(options).Deck.ToString());
        string text = view.RootElement.GetProperty("slides")[0].GetRawText();
        foreach (string id in Regex.Matches(text, "/node:([0-9]+)", RegexOptions.CultureInvariant).Select(static match => match.Groups[1].Value).Distinct().ToArray())
        {
            // A new diagram gives its nodes random numbers.
            text = text.Replace(id, "0", StringComparison.Ordinal);
        }

        Snapshot.Match(text, detail.ToString().ToLowerInvariant(), ".json");
    }

    // The kinds that only a file has are read from one; the others are added to its first slide.
    private static Presentation EveryKind()
    {
        byte[] package = LegacyDiagramMappingTests.Deck("<v:group id=\"_x0000_s1026\" editas=\"venn\"/>");
        Presentation deck = ObjectDecks.Load(ObjectDecks.WithShapes(package, CameraFeedMappingTests.Picture("cameo")));
        ShapeCollection shapes = deck.Slides[0].Shapes.Shapes;
        Rect2D box = ShapeViews.Box(10, 10, 100, 50);

        shapes.AddAutoShape(PresetShape.Rectangle, box).ClickAction = Hyperlink.ToUrl("https://example.com/");
        shapes.AddTextBox(box, "text").IsHidden = true;
        var group = new GroupShape();
        shapes.Add(group);
        group.Shapes.AddAutoShape(PresetShape.Ellipse, box).IsDecorative = true;
        _ = shapes.AddConnector(ConnectorRouting.Straight, ConnectorEndpoint.At(default), ConnectorEndpoint.At(new(box.Width, box.Height)));
        _ = shapes.AddPicture(deck.Images.Add(ObjectDecks.Png).Reference, box);
        _ = shapes.AddAudio(new byte[3], box, "audio/wav");
        _ = shapes.AddVideo(new byte[3], box, "video/mp4");
        _ = shapes.AddTable(2, 2, box);
        _ = shapes.AddChart(ChartType.ClusteredColumn, box);
        _ = shapes.AddSmartArt(box);
        _ = shapes.AddOleObject(new OleEmbeddingRequest(new byte[] { 1 }, "a.txt"), box);
        _ = shapes.AddSlideZoom(deck.Slides[1], box);
        _ = shapes.AddSectionZoom(deck.Sections[1], box);
        _ = shapes.AddSummaryZoom([deck.Sections[0], deck.Sections[1]], box);
        using (var model = new MemoryStream(AddModel3DTests.Glb("[-1,-1,-1]", "[1,1,1]")))
        {
            _ = shapes.AddModel3D(model, box);
        }

        shapes.Add(new InkShape(UnknownShapeTests.NewTarget()));
        shapes.Add(new InkActionsShape(UnknownShapeTests.NewTarget(), UnknownShapeTests.NewUnknownElement()));
        foreach (Shape unknown in UnknownShapeTests.NewUnknownKinds())
        {
            shapes.Add(unknown);
        }

        foreach (Shape shape in shapes.ToArray())
        {
            shape.Name = "Name of " + shape.Kind;
            shape.AltText = "About " + shape.Kind;
            shape.AltTextTitle = "Title of " + shape.Kind;
        }

        return deck;
    }
}
