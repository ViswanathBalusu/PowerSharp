// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.FormattingViews;

/// <summary>The formatting fields at the Style level (T10.19.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-420")]
[Requirement("TR-FMT-013")]
public sealed class FormattingDescriberTests
{
    [TestMethod]
    public void TheStyleFill_AndLine_AreShownWithTheirThemeColors()
    {
        JsonElement shape = ViewJson.Shape(ViewJson.Deck(), "S");

        Assert.AreEqual("solid", shape.GetProperty("fill").GetProperty("type").GetString());
        Assert.AreEqual("accent2", shape.GetProperty("fill").GetProperty("color").GetProperty("theme").GetString());
        Assert.IsFalse(shape.GetProperty("line").TryGetProperty("visible", out _));
        Assert.AreEqual("accent1", shape.GetProperty("line").GetProperty("color").GetProperty("theme").GetString());
    }

    [TestMethod]
    public void AShapeThatDeclaresNothing_HasNoFormattingFields()
    {
        JsonElement shape = ViewJson.Shape(ViewJson.Deck(), "K");

        Assert.IsFalse(shape.TryGetProperty("fill", out _));
        Assert.IsFalse(shape.TryGetProperty("line", out _));
        Assert.IsFalse(shape.TryGetProperty("effects", out _));
        Assert.IsFalse(shape.TryGetProperty("threeD", out _));
    }

    [TestMethod]
    public void GradientLineEffectsAnd3D_AreSummarized()
    {
        Presentation deck = ViewJson.Deck(
            """{ "op": "setFill", "targets": [ "@S" ], "fill": { "type": "gradient", "angle": 90, "stops": [ { "position": 0, "color": "accent1" }, { "position": 1, "color": "#102030" } ] } }""",
            """{ "op": "setLine", "targets": [ "@S" ], "line": { "width": "3pt", "color": "#FF0000", "dash": "dash", "tail": { "type": "oval" } } }""",
            """{ "op": "setEffects", "targets": [ "@S" ], "effects": { "glow": { "radius": "8pt", "color": "accent4" } } }""",
            """{ "op": "set3D", "targets": [ "@S" ], "scene": { "camera": { "preset": "perspectiveFront" } }, "shape": { "bevelTop": { "preset": "circle" }, "extrusionHeight": "4pt", "material": "metal" } }""");

        JsonElement shape = ViewJson.Shape(deck, "S");

        JsonElement gradient = shape.GetProperty("fill").GetProperty("gradient");
        Assert.AreEqual("linear", gradient.GetProperty("kind").GetString());
        Assert.AreEqual(90, gradient.GetProperty("angle").GetDouble());
        Assert.AreEqual("#102030", gradient.GetProperty("stops")[1].GetProperty("color").GetProperty("hex").GetString());
        JsonElement line = shape.GetProperty("line");
        Assert.AreEqual(3, line.GetProperty("width").GetDouble());
        Assert.AreEqual("dash", line.GetProperty("dash").GetString());
        Assert.AreEqual("oval", line.GetProperty("tail").GetString());
        Assert.IsFalse(line.TryGetProperty("head", out _));
        JsonElement glow = shape.GetProperty("effects").EnumerateArray().Single();
        Assert.AreEqual("glow", glow.GetProperty("type").GetString());
        Assert.AreEqual(8, glow.GetProperty("radius").GetDouble());
        JsonElement threeD = shape.GetProperty("threeD");
        Assert.AreEqual("perspectiveFront", threeD.GetProperty("camera").GetString());
        Assert.AreEqual("circle", threeD.GetProperty("bevelTop").GetString());
        Assert.AreEqual(4, threeD.GetProperty("extrusion").GetDouble());
        Assert.AreEqual("metal", threeD.GetProperty("material").GetString());
    }

    [TestMethod]
    public void APatternAndAHiddenLine_AreSummarized()
    {
        Presentation deck = ViewJson.Deck(
            """{ "op": "setFill", "targets": [ "@G" ], "fill": { "type": "pattern", "preset": "cross", "foreground": "accent1" } }""",
            """{ "op": "setLine", "targets": [ "@S" ], "line": "none" }""");

        Assert.AreEqual("cross", ViewJson.Shape(deck, "G").GetProperty("fill").GetProperty("pattern").GetProperty("preset").GetString());
        Assert.IsFalse(ViewJson.Shape(deck, "S").GetProperty("line").GetProperty("visible").GetBoolean());
    }

    [TestMethod]
    public void TheSlide_ShowsWhereItsBackgroundComesFrom()
    {
        Presentation inherited = ViewJson.Deck();
        Assert.AreNotEqual("own", ViewJson.Node(inherited, inherited.Slides[0]).GetProperty("background").GetProperty("source").GetString());

        Presentation own = ViewJson.Deck("""{ "op": "setBackground", "target": "@L", "fill": "#112233" }""");
        JsonElement background = ViewJson.Node(own, own.Slides[0]).GetProperty("background");
        Assert.AreEqual("own", background.GetProperty("source").GetString());
        Assert.AreEqual("#112233", background.GetProperty("fill").GetProperty("color").GetProperty("hex").GetString());

        Assert.IsFalse(ViewJson.Node(own, own.Slides[0], DetailLevel.Layout).TryGetProperty("background", out _));
    }
}
