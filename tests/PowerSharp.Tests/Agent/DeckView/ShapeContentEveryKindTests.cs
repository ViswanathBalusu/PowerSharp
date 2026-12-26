// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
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
using PowerSharp.Tests.Agent.Lint.Media;
using PowerSharp.Tests.Agent.Operations.Objects;
using PowerSharp.Tests.Formats.Pptx.Media;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Agent.DeckViewShapes;

/// <summary>Every shape kind contributes its Content fields (T09.16.01, FR-SHP-440, TR-SHP-013).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-440")]
[Requirement("TR-SHP-013")]
public sealed class ShapeContentEveryKindTests
{
    private static readonly string[] s_addedKinds = ["autoShape", "textBox", "group", "connector", "picture", "audio", "video", "table", "chart", "smartArt", "oleObject", "slideZoom", "sectionZoom", "summaryZoom", "ink"];

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void EveryKindThatCanBeAdded_HasRefKindNameAndAlternativeText()
    {
        var fixture = new ObjectFixture();
        using Presentation deck = fixture.Presentation;
        ShapeCollection shapes = fixture.Slide.Shapes.Shapes;
        Rect2D box = MediaLintDecks.Box;

        _ = shapes.AddAutoShape(PresetShape.Rectangle, box);
        _ = shapes.AddTextBox(box, "text");
        var group = new GroupShape();
        shapes.Add(group);
        _ = group.Shapes.AddAutoShape(PresetShape.Ellipse, box);
        _ = shapes.AddConnector(ConnectorRouting.Straight, ConnectorEndpoint.At(default), ConnectorEndpoint.At(new(box.Width, box.Height)));
        _ = shapes.AddPicture(deck.Images.Add(Convert.FromBase64String(ObjectFixture.Png)).Reference, box);
        _ = shapes.AddAudio(new byte[3], box, "audio/wav");
        _ = shapes.AddVideo(new byte[3], box, "video/mp4");
        _ = shapes.AddTable(2, 2, box);
        _ = shapes.AddChart(ChartType.ClusteredColumn, box);
        _ = shapes.AddSmartArt(box);
        _ = shapes.AddOleObject(new OleEmbeddingRequest(new byte[] { 1 }, "a.txt"), box);
        _ = shapes.AddSlideZoom(fixture.Other, box);
        _ = shapes.AddSectionZoom(fixture.Second, box);
        _ = shapes.AddSummaryZoom([fixture.First, fixture.Second], box);
        var ink = new InkShape(new PartReference("rId9", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/customXml", "/ppt/ink/ink1.xml", "application/inkml+xml"));
        shapes.Add(ink);

        var kinds = new List<string>();
        foreach (Shape shape in shapes.ToArray())
        {
            shape.Name = "Name of " + shape.Kind;
            shape.AltText = "About " + shape.Kind;
            shape.AltTextTitle = "Title";

            JsonElement view = ShapeViews.Shape(deck, shape, DetailLevel.Content);

            string kind = view.GetProperty("kind").GetString()!;
            kinds.Add(kind);
            Assert.AreEqual(ElementRef.Of(shape).ToString(), view.GetProperty("ref").GetString(), kind);
            Assert.AreEqual("Name of " + shape.Kind, view.GetProperty("name").GetString(), kind);
            Assert.AreEqual("About " + shape.Kind, view.GetProperty("altText").GetString(), kind);
            Assert.AreEqual("Title", view.GetProperty("altTitle").GetString(), kind);
            Assert.AreEqual(shape.Kind.ToString(), char.ToUpperInvariant(kind[0]) + kind[1..]);
            Assert.IsFalse(view.TryGetProperty("hidden", out _), kind);
        }

        CollectionAssert.AreEquivalent(
            s_addedKinds,
            kinds.Distinct().ToArray(),
            string.Join(",", kinds));
    }

    [TestMethod]
    public void AHiddenShape_IsDescribedOnlyOnRequest()
    {
        (Presentation deck, Slide slide) = ShapeViews.NewSlide();
        using (deck)
        {
            AutoShape box = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, ShapeViews.Box(10, 10, 100, 50));
            box.IsHidden = true;

            Assert.DoesNotContain("\"kind\":\"autoShape\"", deck.Describe(new DescribeOptions(DetailLevel.Content)).ToJson());
            Assert.Contains("\"hidden\":true", deck.Describe(new DescribeOptions(DetailLevel.Content, IncludeHidden: true)).ToJson());
        }
    }

    [TestMethod]
    public void TheKindsThatComeFromFiles_HaveTheirKind()
    {
        using Presentation model = MediaLintDecks.ModelDeck(withPoster: false);
        using Presentation diagram = ObjectDecks.Load(LegacyDiagramMappingTests.Deck("<v:group id=\"_x0000_s1026\" editas=\"venn\"/>"));
        using Presentation camera = ObjectDecks.Load(ObjectDecks.WithShapes(ObjectDecks.Plain(out _, out _), CameraFeedMappingTests.Picture("cameo")));

        Assert.Contains("\"kind\":\"model3D\"", model.Describe(new DescribeOptions(DetailLevel.Content)).ToJson());
        Assert.Contains("\"kind\":\"legacyDiagram\"", diagram.Describe(new DescribeOptions(DetailLevel.Content)).ToJson());
        Assert.Contains("\"kind\":\"cameraFeed\"", camera.Describe(new DescribeOptions(DetailLevel.Content)).ToJson());
    }
}
