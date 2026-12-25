// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Accessibility;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;
using static PowerSharp.Tests.Accessibility.Fixtures.AccessibilityDeckBuilder;

namespace PowerSharp.Tests.AgentInterface;

/// <summary><c>fixAltText</c> (T40.28.05): it marks what is obviously decoration and never says what something shows.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-224")]
[Requirement("FR-ENH-900")]
public sealed class FixAltTextOperationTests
{
    // The slide has 960 x 540 points, so 2% of it are 10,368 square points.
    [TestMethod]
    [DataRow("line")]
    [DataRow("lineShape")]
    [DataRow("small")]
    [DataRow("background")]
    [DataRow("smallGroup")]
    public void ObviousDecoration_IsMarked(string kind)
    {
        using Presentation deck = NewDeck(out Slide slide);
        Shape shape = Add(deck, slide, kind);

        ApplyResult result = Apply(deck, new FixAltTextOperation());

        Assert.IsTrue(shape.IsDecorative);
        CollectionAssert.AreEqual(new[] { Ref(shape) }, Refs(Data(result), "decorative"));
        CollectionAssert.AreEqual(new[] { Ref(shape) }, result.Operations[0].Changed.Select(static reference => reference.ToString()).ToArray());
        Assert.AreEqual(0, Data(result).GetProperty("needsAltTextCount").GetInt32());
    }

    [TestMethod]
    [DataRow("picture")]
    [DataRow("backgroundPicture")]
    [DataRow("pictureFill")]
    [DataRow("large")]
    [DataRow("largeGroup")]
    [DataRow("link")]
    [DataRow("titled")]
    [DataRow("frontCover")]
    public void WhatMayMeanSomething_IsReportedAndNotTouched(string kind)
    {
        using Presentation deck = NewDeck(out Slide slide);
        Shape shape = Add(deck, slide, kind);
        long version = deck.Version;

        ApplyResult result = Apply(deck, new FixAltTextOperation());

        Assert.IsFalse(shape.IsDecorative);
        Assert.IsNull(shape.AltText);
        JsonElement entry = Data(result).GetProperty("needsAltText").EnumerateArray().Single();
        Assert.AreEqual(Ref(shape), entry.GetProperty("ref").GetString());
        Assert.IsFalse(string.IsNullOrEmpty(entry.GetProperty("kind").GetString()));
        Assert.AreEqual(0, Data(result).GetProperty("decorativeCount").GetInt32());
        Assert.IsEmpty(result.Operations[0].Changed);
        Assert.AreEqual(version, deck.Version);
    }

    [TestMethod]
    [DataRow("text")]
    [DataRow("described")]
    [DataRow("hidden")]
    [DataRow("invisible")]
    [DataRow("table")]
    public void WhatNeedsNothing_IsNotInTheResult(string kind)
    {
        using Presentation deck = NewDeck(out Slide slide);
        _ = Add(deck, slide, kind);

        JsonElement data = Data(Apply(deck, new FixAltTextOperation()));

        Assert.AreEqual((0, 0), (data.GetProperty("decorativeCount").GetInt32(), data.GetProperty("needsAltTextCount").GetInt32()));
    }

    // A small group of a diagram of lines: PSL3810 reports no plain shapes, but an ink drawing or a picture stays reported.
    [TestMethod]
    public void AfterThePicturesAreDescribed_PSL3810FindsNothing()
    {
        using Presentation deck = NewDeck(out Slide slide);
        _ = Add(deck, slide, "small");
        _ = Add(deck, slide, "picture");

        string[] needs = Refs(Data(Apply(deck, new FixAltTextOperation())), "needsAltText");
        CollectionAssert.AreEqual(needs, FindingsOf(deck, "PSL3810").Select(static finding => finding.Ref.ToString()).ToArray());
        _ = Apply(deck, new PowerSharp.AgentInterface.Operations.Shapes.SetAltTextOperation { Target = needs[0], AltText = "A red dot" });

        Assert.IsEmpty(FindingsOf(deck, "PSL3810"));
        Assert.AreEqual(0, Data(Apply(deck, new FixAltTextOperation())).GetProperty("needsAltTextCount").GetInt32());
    }

    [TestMethod]
    public void OnlyTheTargets_AreLookedAt()
    {
        using Presentation deck = NewDeck(out Slide slide);
        Shape first = Add(deck, slide, "small");
        Shape second = Add(deck, slide, "small");
        Shape group = Add(deck, slide, "smallGroup");

        _ = Apply(deck, new FixAltTextOperation { Targets = [Ref(second)] });

        Assert.IsFalse(first.IsDecorative);
        Assert.IsTrue(second.IsDecorative);
        Assert.IsFalse(group.IsDecorative);
    }

    private static Shape Add(Presentation deck, Slide slide, string kind)
    {
        ShapeCollection shapes = slide.Shapes.Shapes;
        switch (kind)
        {
            case "line":
                return shapes.AddLine(new Point2D(Length.FromPoints(50), Length.FromPoints(100)), new Point2D(Length.FromPoints(900), Length.FromPoints(400)));
            case "lineShape":
                return Plain(0, 100, 960, 300, PresetShape.Line);
            case "small":
                return Plain(50, 100, 100, 100);
            case "large":
                return Plain(50, 100, 200, 100);
            case "background":
                {
                    AutoShape shape = Plain(0, 0, 960, 540);
                    shapes.SendToBack(shape);
                    return shape;
                }

            case "frontCover":
                return Plain(0, 0, 960, 540);
            case "smallGroup":
                return slide.Shapes.Group([Plain(50, 100, 40, 40), Plain(100, 100, 40, 40)]);
            case "largeGroup":
                return slide.Shapes.Group([Plain(50, 100, 40, 40), Plain(800, 400, 40, 40)]);
            case "picture":
                return AddPicture(deck, slide, 50, 100, 20, 20);
            case "backgroundPicture":
                {
                    Shape shape = AddPicture(deck, slide, 0, 0, 960, 540);
                    shapes.SendToBack(shape);
                    return shape;
                }

            case "pictureFill":
                {
                    AutoShape shape = Plain(50, 100, 50, 50);
                    shape.Format.Fill = new PictureFill(new Blip(deck.Images.Add(ObjectDecks.Png).Reference));
                    return shape;
                }

            case "link":
                {
                    AutoShape shape = Plain(50, 100, 50, 50);
                    shape.ClickAction = Hyperlink.ToUrl("https://example.com/");
                    return shape;
                }

            case "titled":
                {
                    AutoShape shape = Plain(50, 100, 50, 50);
                    shape.AltTextTitle = "Status";
                    return shape;
                }

            case "text":
                return AddText(shapes, "text", 50, 100);
            case "described":
                {
                    AutoShape shape = Plain(50, 100, 200, 200);
                    shape.AltText = "A square";
                    return shape;
                }

            case "hidden":
                {
                    AutoShape shape = Plain(50, 100, 200, 200);
                    shape.IsHidden = true;
                    return shape;
                }

            case "invisible":
                {
                    AutoShape shape = Plain(50, 100, 200, 200);
                    shape.Format.Fill = new NoFill();
                    shape.Format.Line = new LineProperties { Fill = new NoFill() };
                    return shape;
                }

            case "table":
                return AddTable(slide, ["a", "b"], ["c", "d"]);
            default:
                throw new ArgumentOutOfRangeException(nameof(kind));
        }

        AutoShape Plain(double x, double y, double width, double height, PresetShape preset = PresetShape.Rectangle)
        {
            return shapes.AddAutoShape(preset, Points(x, y, width, height));
        }
    }
}
