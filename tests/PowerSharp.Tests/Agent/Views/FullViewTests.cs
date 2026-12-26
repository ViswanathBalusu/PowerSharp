// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Views;

/// <summary>The Full level (T38.02.05): preserved-content markers, tags and custom data, written by hand.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-010")]
[Requirement("TR-AIX-001")]
public sealed class FullViewTests
{
    private static readonly Guid s_item = new("11111111-2222-3333-4444-555555555555");

    private static Presentation NewDeck(out AutoShape shape)
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[6]);
        shape = slide.Shapes.Shapes.AddAutoShape(
            PresetShape.Rectangle,
            new Rect2D(new Length(0), new Length(0), new Length(914400), new Length(914400)));
        shape.Name = "Box";
        return presentation;
    }

    private static string Json(Presentation presentation, DetailLevel detail)
    {
        return presentation.Describe(new DescribeOptions(detail)).ToJson();
    }

    [TestMethod]
    public void Full_AddsTagsAndCustomData()
    {
        using Presentation presentation = NewDeck(out AutoShape shape);
        presentation.CustomData.Tags["owner"] = "deck team";
        shape.CustomData.Tags["state"] = "draft";
        CustomXmlPart part = presentation.CustomXmlParts.Add(s_item, "<a:note xmlns:a=\"urn:a\"/>");
        shape.CustomData.AddPart(part);

        string json = Json(presentation, DetailLevel.Full);

        Assert.Contains("\"tags\":[{\"name\":\"owner\",\"text\":\"deck team\"}]", json);
        Assert.Contains(
            "\"tags\":[{\"name\":\"state\",\"text\":\"draft\"}],\"customData\":[{\"id\":\"{11111111-2222-3333-4444-555555555555}\",\"name\":\"urn:a:note\",\"bytes\":"
            + part.Data.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}]",
            json);
    }

    [TestMethod]
    public void Full_CountsPreservedContentByKindAndName()
    {
        using Presentation presentation = NewDeck(out AutoShape shape);
        PreservedPayload first = Payload("glow", PreservedAnchor.ExtensionList);
        PreservedPayload second = Payload("glow", PreservedAnchor.BeforeChild(0));
        shape.Preserved.Add(first);
        shape.Preserved.Add(second);
        presentation.RegisterPreservedHolder(shape);

        string json = Json(presentation, DetailLevel.Full);

        Assert.Contains(
            "\"preserved\":[{\"kind\":\"element\",\"name\":\"t:glow\",\"count\":2,\"bytes\":"
            + (first.ByteSize + second.ByteSize).ToString(System.Globalization.CultureInfo.InvariantCulture) + "}]",
            json);
    }

    [TestMethod]
    public void Full_AddsNothingToAPlainSlide()
    {
        using Presentation presentation = NewDeck(out _);

        string style = Json(presentation, DetailLevel.Style);

        string full = System.Text.RegularExpressions.Regex.Replace(Json(presentation, DetailLevel.Full), "\"creationId\":(\\d+|\"[^\"]*\"),", string.Empty);

        // The masters carry the theme's format scheme at Full (spec 08 section 12.1), so only the slides are compared.
        Assert.AreEqual(Slides(style), Slides(full));
    }

    [TestMethod]
    public void Style_LeavesTheFullFieldsOut()
    {
        using Presentation presentation = NewDeck(out AutoShape shape);
        shape.CustomData.Tags["state"] = "draft";

        Assert.DoesNotContain("draft", Json(presentation, DetailLevel.Style));
    }

    private static string Slides(string json)
    {
        using var document = System.Text.Json.JsonDocument.Parse(json);
        System.Text.Json.JsonElement root = document.RootElement;
        return (root.TryGetProperty("deck", out System.Text.Json.JsonElement deck) ? deck : root).GetProperty("slides").GetRawText();
    }

    private static PreservedPayload Payload(string name, PreservedAnchor anchor)
    {
        return PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, anchor, "urn:test", name, "<t:" + name + " xmlns:t=\"urn:test\"/>", "t");
    }
}
