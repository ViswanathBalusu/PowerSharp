// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.DeckAsCode;
using PowerSharp.Testing;

namespace PowerSharp.Tests.DeckAsCode;

/// <summary>The published schema of a deck as code and its contracts (T40.05.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-021")]
[Requirement("FR-ENH-023")]
public sealed class ContractTests
{
    [TestMethod]
    [DataRow("{}")]
    [DataRow("""{"deck":{"schemaVersion":1,"contentType":"a/b","markup":"<x/>"},"pages":{}}""")]
    [DataRow("""{"schemaVersion":1,"deck":{"contentType":"a/b","markup":"<x/>"},"pages":{}}""")]
    [DataRow("""{"schemaVersion":1,"deck":{"schemaVersion":1,"contentType":"a/b","markup":"<x/>"},"pages":{"slides/0001-256.json":{"kind":"slide","id":256,"markup":"<x/>"}}}""")]
    public void TheSchema_NeedsTheVersionInEachDocument(string json)
    {
        Assert.IsFalse(Validator().Validate(JsonElement.Parse(json)).IsValid);
        Assert.AreEqual("PSA4012", Assert.ThrowsExactly<DeckAsCodeException>(() => DeckAsCodeImporter.FromSingleFile(json)).Code.ToString());
    }

    [TestMethod]
    public void EachContract_ComesBackTheSame()
    {
        var media = new RelationshipContract { Id = "rId1", Type = "image", Part = new PartContract { ContentType = "image/png", Media = new string('a', 64) + ".png" } };
        var run = new RunContract { Text = "x", Bold = true, Italic = false, Size = 12.5m, Color = "accent1", Language = "en-US", Format = "<a:rPr/>" };
        var shape = new ShapeContract { Kind = CodeShapeKind.Shape, Id = 2, Name = "A", X = -5, Y = 0, Width = 1, Height = 2, Geometry = "rect", Fill = "none", Text = [new ParagraphContract { Level = 1, Runs = [run] }], Markup = "<p:sp/>" };
        var page = new PageDocumentContract { SchemaVersion = 1, Kind = CodePageKind.Layout, Id = 7, Name = "L", Hidden = true, Markup = "<p:sldLayout/>", Shapes = [new ShapeContract { Kind = CodeShapeKind.Group, Shapes = [shape] }], Relationships = [media] };
        var deck = new DeckAsCodeContract
        {
            SchemaVersion = 1,
            Deck = new DeckDocumentContract { SchemaVersion = 1, ContentType = "a/b", SlideWidth = 1, SlideHeight = 2, Slides = [256], Markup = "<p:presentation/>", PartNames = new Dictionary<string, string> { ["slide:256"] = "ppt/slides/slide1.xml" } },
            Pages = new Dictionary<string, PageDocumentContract> { ["layouts/0001-7.json"] = page },
            Media = new Dictionary<string, MediaContract> { [new string('a', 64) + ".png"] = new MediaContract { Data = "AQI=", Size = 2 } },
        };

        string json = JsonSerializer.Serialize(deck, DeckAsCodeJsonContext.Default.DeckAsCodeContract);
        DeckAsCodeContract again = JsonSerializer.Deserialize(json, DeckAsCodeJsonContext.Default.DeckAsCodeContract)!;

        Assert.AreEqual(json, JsonSerializer.Serialize(again, DeckAsCodeJsonContext.Default.DeckAsCodeContract));
        Assert.Contains("\"size\":12.5", json);
        Assert.DoesNotContain("null", json);
    }

    private static JsonSchemaValidator Validator()
    {
        Assert.IsTrue(AgentSchemas.TryGetText(DeckAsCodeSchema.SchemaName, out string? schema));
        return JsonSchemaValidator.Create(JsonElement.Parse(schema));
    }
}
