// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Agent.Lint;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Rendering.Tests.Agent.View;

/// <summary>The fields of a view that are measured from the scenes (T24.21.01, spec 24 section 12.1).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-520")]
[Requirement("FR-AIX-051")]
public sealed class MeasuredDeckViewTests
{
    private static readonly string[] s_measured =
        ["backgroundGraphicsHidden", "visualBounds", "offSlideFraction", "occludedBy", "textOverflow", "minFontSize", "bwMode", "renderComplexity"];

    /// <summary>The measured fields of a deck at each detail level, and none above the level.</summary>
    [TestMethod]
    [DataRow(DetailLevel.Outline)]
    [DataRow(DetailLevel.Content)]
    [DataRow(DetailLevel.Layout)]
    [DataRow(DetailLevel.Style)]
    [DataRow(DetailLevel.Full)]
    public void TheFields_AreThoseOfTheLevel(DetailLevel detail)
    {
        using LayoutLintDeck deck = Fixture();

        string json = Describe(deck, detail);

        Assert.IsTrue(AgentSchemas.TryGetText("deck-view", out string? schema));
        Assert.AreEqual(string.Empty, string.Join('\n', JsonSchemaValidator.Create(JsonElement.Parse(schema)).Validate(JsonElement.Parse(json)).Violations));
        Snapshot.Match(Measured(json), detail.ToString(), ".txt");
    }

    [TestMethod]
    [Requirement("FR-SCN-521")]
    public void TheSameDeck_GivesTheSameView()
    {
        using LayoutLintDeck deck = Fixture();
        using LayoutLintDeck other = Fixture();

        Assert.AreEqual(Describe(deck, DetailLevel.Full), Describe(deck, DetailLevel.Full));
        Assert.AreEqual(Measured(Describe(deck, DetailLevel.Full)), Measured(Describe(other, DetailLevel.Full)));
    }

    /// <summary>An element is listed by those above that hide more than half of it, each on its own; see-through ones and those that hide just half do not count.</summary>
    [TestMethod]
    public void OccludedBy_NamesTheOpaqueElementsAbove()
    {
        using var deck = new LayoutLintDeck();
        AutoShape below = Filled(deck, 100, 100, 100, 100);
        AutoShape most = Filled(deck, 100, 100, 100, 60);
        AutoShape half = Filled(deck, 100, 100, 50, 100);
        AutoShape glass = Filled(deck, 90, 90, 200, 200);
        glass.Format.Fill = new SolidFill(ColorSpec.FromSrgb(0, 0, 255).WithAlpha(Ratio.FromPercent(50)));

        var view = JsonElement.Parse(Describe(deck, DetailLevel.Layout));

        CollectionAssert.AreEqual(new[] { ElementRef.Of(most).ToString() }, Occluders(view, below));
        Assert.IsEmpty(Occluders(view, most));
        Assert.IsEmpty(Occluders(view, half));
        Assert.IsEmpty(Occluders(view, glass));
    }

    /// <summary>A circle of the width 100 has an area of 7,854, which is more than half of 150 by 100 and less than half of 160 by 100.</summary>
    [TestMethod]
    [DataRow(100, true)]
    [DataRow(150, true)]
    [DataRow(160, false)]
    public void OccludedBy_GoesByTheOutlineAndNotByTheBox(int width, bool isHidden)
    {
        using var deck = new LayoutLintDeck();
        AutoShape below = Filled(deck, 100, 100, width, 100);
        AutoShape circle = deck.Slide.Shapes.Shapes.AddAutoShape(PresetShape.Ellipse, FitTestDeck.Bounds(100, 100, 100, 100));
        circle.Format.Fill = LayoutLintDeck.Solid(255, 0, 0);
        circle.Format.Line = new LineProperties(fill: Fill.None);

        string[] found = Occluders(JsonElement.Parse(Describe(deck, DetailLevel.Layout)), below);

        CollectionAssert.AreEqual(isHidden ? new[] { ElementRef.Of(circle).ToString() } : [], found);
    }

    /// <summary>A shape that the scene leaves out, because it is hidden or beyond the limit of shapes, has no measured fields, and the others keep theirs.</summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    [Requirement("FR-SCN-521")]
    public void AShapeThatIsNotMeasured_HasNoFields(bool isHidden)
    {
        using var deck = new LayoutLintDeck();
        AutoShape first = Filled(deck, 100, 100, 100, 100);
        AutoShape second = Filled(deck, 300, 100, 100, 100);
        second.IsHidden = isHidden;
        var options = new DescribeOptions(DetailLevel.Full) { IncludeHidden = true };
        RenderOptions? limited = isHidden ? null : new RenderOptions { Limits = SceneLimits.Default with { MaxShapesPerPage = 1 } };

        var complete = JsonElement.Parse(deck.Presentation.Describe(options, measure: true).ToJson());
        JsonElement missing = Find(JsonElement.Parse(deck.Presentation.Describe(options, measure: true, limited).ToJson()), second);

        Assert.IsTrue(Find(complete, first).TryGetProperty("visualBounds", out _));
        Assert.AreEqual(!isHidden, Find(complete, second).TryGetProperty("visualBounds", out _));
        foreach (string field in s_measured)
        {
            Assert.IsFalse(missing.TryGetProperty(field, out _), field);
        }
    }

    [TestMethod]
    public void TheCoreAlone_ReportsThatNothingMeasures()
    {
        using var deck = new LayoutLintDeck();

        FeatureNotSupportedException error = Assert.ThrowsExactly<FeatureNotSupportedException>(
            () => deck.Presentation.Describe(new DescribeOptions(DetailLevel.Layout) { Measure = true }));

        Assert.AreEqual("PSA2401", error.Code.ToString());
        StringAssert.Contains(error.Message, "PowerSharp.Rendering", StringComparison.Ordinal);
    }

    [TestMethod]
    public void WithoutMeasuring_TheViewIsThatOfTheCore()
    {
        using LayoutLintDeck deck = Fixture();
        var options = new DescribeOptions(DetailLevel.Full);

        Assert.AreEqual(deck.Presentation.Describe(options).ToJson(), deck.Presentation.Describe(options, measure: false).ToJson());
        StringAssert.Contains(deck.Presentation.Describe(options, measure: true).ToJson(), "\"visualBounds\":", StringComparison.Ordinal);
    }

    // Slide 1: a text that is too high, a shape half beside the slide with a mode for black and white, and one below another. Slide 2: soft edges, without the graphics of the master.
    private static LayoutLintDeck Fixture()
    {
        var deck = new LayoutLintDeck();
        _ = deck.Box("aaaaaaaaaaaaaaa aaaaaaaaaaaaaaa", width: 200, height: 24);
        AutoShape beside = Filled(deck, -50, 300, 100, 60);
        beside.BlackWhiteMode = BlackWhiteMode.GrayWhite;
        _ = Filled(deck, 400, 300, 100, 60);
        _ = Filled(deck, 390, 290, 120, 80);
        Slide second = deck.Presentation.Slides.Add(deck.Slide.Layout!);
        second.ShowMasterShapes = false;
        AutoShape soft = second.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, FitTestDeck.Bounds(100, 100, 480, 270));
        soft.Format.Fill = LayoutLintDeck.Solid(0, 128, 0);
        soft.Format.Line = new LineProperties(fill: Fill.None);
        soft.Format.Effects = EffectList.Empty with { SoftEdge = new SoftEdge(Length.FromPoints(10)) };
        return deck;
    }

    private static AutoShape Filled(LayoutLintDeck deck, double x, double y, double width, double height)
    {
        AutoShape shape = deck.Slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, FitTestDeck.Bounds(x, y, width, height));
        shape.Format.Fill = LayoutLintDeck.Solid(0, 0, 255);
        shape.Format.Line = new LineProperties(fill: Fill.None);
        return shape;
    }

    private static string Describe(LayoutLintDeck deck, DetailLevel detail)
    {
        return deck.Presentation.Describe(new DescribeOptions(detail), deck.Measurement).ToJson();
    }

    private static JsonElement Find(JsonElement view, Shape shape)
    {
        string reference = ElementRef.Of(shape).ToString();
        return Nodes(view).Single(node => node.TryGetProperty("ref", out JsonElement own) && own.GetString() == reference && node.TryGetProperty("name", out _));
    }

    private static string[] Occluders(JsonElement view, Shape shape)
    {
        return [.. Find(view, shape).GetProperty("occludedBy").EnumerateArray().Select(static item => item.GetString()!)];
    }

    private static System.Collections.Generic.IEnumerable<JsonElement> Nodes(JsonElement value)
    {
        return value.ValueKind switch
        {
            JsonValueKind.Object => value.EnumerateObject().SelectMany(static member => Nodes(member.Value)).Prepend(value),
            JsonValueKind.Array => value.EnumerateArray().SelectMany(Nodes),
            _ => [],
        };
    }

    // A line for each measured field, with the ref of its node.
    private static string Measured(string json)
    {
        var lines = new System.Text.StringBuilder();
        foreach (JsonElement node in Nodes(JsonElement.Parse(json).GetProperty("deck")))
        {
            foreach (string field in s_measured)
            {
                if (node.TryGetProperty(field, out JsonElement value))
                {
                    _ = lines.Append(node.GetProperty("ref").GetString()).Append(' ').Append(field).Append(' ').Append(value.GetRawText()).Append('\n');
                }
            }
        }

        return lines.ToString();
    }
}
