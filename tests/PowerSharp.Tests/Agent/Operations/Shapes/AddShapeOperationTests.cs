// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Shapes;
using static PowerSharp.Tests.Agent.Operations.Shapes.ShapeOps;

namespace PowerSharp.Tests.Agent.Operations.Shapes;

/// <summary>Tests of addShape (T09.13.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-410")]
[Requirement("TR-SHP-012")]
public sealed class AddShapeOperationTests
{
    private static LengthJson Emu(long value)
    {
        return LengthJson.FromEmu(value);
    }

    private static BoundsJson Box(long x, long y, long width, long height)
    {
        return BoundsJson.Create(Emu(x), Emu(y), Emu(width), Emu(height));
    }

    private static PointJson At(long x, long y)
    {
        return PointJson.Create(Emu(x), Emu(y));
    }

    private static string Parent(ShapeDeck deck)
    {
        return ElementRef.Of(deck.Slide).ToString();
    }

    private static AddShapeOperation Auto(ShapeDeck deck)
    {
        return new AddShapeOperation { Parent = Parent(deck), Kind = AddShapeKind.AutoShape, Bounds = Box(10, 20, 300, 400) };
    }

    private static (long, long, long, long) Frame(Shape shape)
    {
        ShapeFrame frame = shape.GetEffectiveFrame().Value;
        return (frame.X.Emu, frame.Y.Emu, frame.Width.Emu, frame.Height.Emu);
    }

    private static Shape Added(ShapeDeck deck, AddShapeOperation operation)
    {
        ApplyResult result = Kit.Apply(deck.Presentation, operation).Applied().Result;
        ElementRef created = result.Operations[0].Created.Single();
        return deck.Slide.Shapes.Shapes.Single(shape => ElementRef.Of(shape).Equals(created));
    }

    [TestMethod]
    public void AutoShape_EveryParameter()
    {
        (ShapeDeck deck, _, _, _) = Three();
        var shape = (AutoShape)Added(deck, Auto(deck) with
        {
            Preset = "roundRect",
            Adjustments = new System.Collections.Generic.Dictionary<string, long> { ["adj"] = 25000 },
            Degrees = 405,
            FlipH = true,
            Name = "Revenue",
            AltText = "A box",
            AltTitle = "Box",
            Text = new TextContentJson { Text = "one\ntwo" },
            ZIndex = 1,
        });

        Assert.AreEqual((10L, 20L, 300L, 400L), Frame(shape));
        var geometry = (PresetGeometry)shape.CurrentGeometry;
        Assert.AreEqual(PresetShape.RoundRectangle, geometry.Preset);
        Assert.AreEqual("val 25000", geometry.Adjustments[0].Formula.ToString());
        Assert.AreEqual(45.0, shape.GetEffectiveFrame().Value.Rotation.Degrees, 1e-6);
        Assert.IsTrue(shape.GetEffectiveFrame().Value.FlipHorizontal);
        Assert.AreEqual("Revenue", shape.Name);
        Assert.AreEqual("A box", shape.AltText);
        Assert.AreEqual("Box", shape.AltTextTitle);
        Assert.AreEqual("one|two", string.Join('|', shape.TextBody!.Paragraphs.Select(static p => p.Text)));
        Assert.AreEqual("ARevenueBC", Order(deck));
    }

    [TestMethod]
    public void TextBox_ParagraphList()
    {
        (ShapeDeck deck, _, _, _) = Three();
        var shape = (AutoShape)Added(deck, new AddShapeOperation
        {
            Parent = Parent(deck),
            Kind = AddShapeKind.TextBox,
            Bounds = Box(0, 0, 100, 100),
            Decorative = true,
            Text = new TextContentJson
            {
                Paragraphs =
                [
                    new TextParagraphJson { Text = "Head", Alignment = TextAlignment.Center },
                    new TextParagraphJson
                    {
                        Level = 1,
                        Bullet = new BulletJson { Kind = BulletKindJson.Number, Scheme = "romanLcPeriod", StartAt = 3 },
                        Runs =
                        [
                            new TextRunJson { Text = "bold ", Bold = true, Size = 20, Font = "Arial" },
                            new TextRunJson { Text = "link", Italic = true, Underline = true, Strike = true, Link = new TextLinkJson { Url = "https://example.com/", Tooltip = "tip" } },
                        ],
                    },
                ],
            },
        });

        Assert.IsTrue(shape.IsTextBox);
        Assert.IsTrue(shape.IsDecorative);
        Paragraph head = shape.TextBody!.Paragraphs[0];
        Paragraph item = shape.TextBody.Paragraphs[1];
        Assert.AreEqual(TextAlignment.Center, head.Properties.Alignment);
        Assert.AreEqual(1, item.Level);
        Assert.AreEqual(new Bullet.AutoNumber(AutoNumberScheme.RomanLcPeriod, 3), item.Properties.Bullet);
        Run[] runs = item.Runs.ToArray();
        Assert.AreEqual(true, runs[0].Properties.Bold);
        Assert.AreEqual(Length.FromPoints(20), runs[0].Properties.Size);
        Assert.AreEqual("Arial", runs[0].Properties.Latin!.Typeface);
        Assert.AreEqual(true, runs[1].Properties.Italic);
        Assert.AreEqual(TextUnderline.Single, runs[1].Properties.Underline);
        Assert.AreEqual(TextStrike.Single, runs[1].Properties.Strike);
        Assert.AreEqual("tip", runs[1].Properties.ClickHyperlink!.Tooltip);
    }

    [TestMethod]
    public void Line_FromTo_IsFlippedAsDrawn()
    {
        (ShapeDeck deck, _, _, _) = Three();
        Shape line = Added(deck, new AddShapeOperation { Parent = Parent(deck), Kind = AddShapeKind.Line, From = At(500, 100), To = At(100, 300), ZIndex = 0 });

        Assert.IsInstanceOfType<Connector>(line);
        Assert.AreEqual((100L, 100L, 400L, 200L), Frame(line));
        Assert.IsTrue(line.GetEffectiveFrame().Value.FlipHorizontal);
        Assert.AreSame(line, deck.Slide.Shapes.Shapes[0]);
    }

    [TestMethod]
    [DataRow(null, null, PresetShape.StraightConnector1)]
    [DataRow(AddShapeRouting.Elbow, "bentConnector4", PresetShape.BentConnector4)]
    [DataRow(null, "curvedConnector3", PresetShape.CurvedConnector3)]
    public void Connector_BetweenShapes(AddShapeRouting? routing, string? preset, PresetShape expected)
    {
        (ShapeDeck deck, AutoShape a, AutoShape b, _) = Three();
        var connector = (Connector)Added(deck, new AddShapeOperation
        {
            Parent = Parent(deck),
            Kind = AddShapeKind.Connector,
            Start = new ConnectorTargetJson { Shape = Ref(a), Site = 3 },
            End = new ConnectorTargetJson { Shape = Ref(b) },
            Routing = routing,
            Preset = preset,
        });

        Assert.AreEqual(new ConnectionEnd(a.Id, 3), connector.Start);
        Assert.AreEqual(b.Id, connector.End!.Value.ShapeId);
        Assert.AreEqual(expected, ((PresetGeometry)connector.CurrentGeometry).Preset);
    }

    [TestMethod]
    public void Connector_FreePoints_AndSmartFallsBack()
    {
        (ShapeDeck deck, _, _, _) = Three();
        ApplyResult result = Kit.Apply(deck.Presentation, new AddShapeOperation
        {
            Parent = Parent(deck),
            Kind = AddShapeKind.Connector,
            Start = new ConnectorTargetJson { X = Emu(100), Y = Emu(100) },
            End = new ConnectorTargetJson { X = Emu(400), Y = Emu(300) },
            Routing = AddShapeRouting.Smart,
        }).Applied().Result;

        var connector = (Connector)deck.Slide.Shapes.Shapes[^1];
        Assert.IsNull(connector.Start);
        Assert.IsNull(connector.End);
        Assert.AreEqual("PSA0918", result.Operations[0].Diagnostics.Single().Code);
    }

    [TestMethod]
    public void Group_IsAParent_AndOtherShapesAreNot()
    {
        (ShapeDeck deck, AutoShape a, AutoShape b, _) = Three();
        GroupShape group = deck.Slide.Shapes.Group([a, b]);
        _ = Kit.Apply(deck.Presentation, Auto(deck) with { Parent = Ref(group) }).Applied();
        Assert.AreEqual(3, group.Shapes.Count);

        OpError error = SingleError(deck, Auto(deck) with { Parent = Ref(group.Shapes[0]) });
        Assert.AreEqual("PSA0903", error.Code);
    }

    [TestMethod]
    public void Json_Request()
    {
        (ShapeDeck deck, _, _, _) = Three();
        string json = """
            {"ops":[{"op":"addShape","parent":"PARENT","kind":"autoShape","bounds":{"x":"1in","y":0,"width":"50%","height":100},
              "text":[{"runs":[{"text":"hi","bold":true}]}],"as":"box"},
             {"op":"setRotation","target":"$box","degrees":90}]}
            """.Replace("PARENT", Parent(deck), System.StringComparison.Ordinal);
        ApplyResult result = new OperationEngine(OperationRegistry.Core).ApplyJson(deck.Presentation, json);

        Assert.IsTrue(result.Errors.Count == 0, string.Join("; ", result.Errors));
        var shape = (AutoShape)deck.Slide.Shapes.Shapes[^1];
        Assert.AreEqual(914400L, shape.GetEffectiveFrame().Value.X.Emu);
        Assert.AreEqual(deck.Presentation.SlideSize.Width.Emu / 2, shape.GetEffectiveFrame().Value.Width.Emu);
        Assert.AreEqual("hi", shape.TextBody!.Paragraphs[0].Text);
    }

    [TestMethod]
    public void DryRun_Undo_Rollback()
    {
        DryRunUndoAndRollback(deck => Auto(deck) with { Text = new TextContentJson { Text = "x" } });
        DryRunUndoAndRollback(deck => new AddShapeOperation
        {
            Parent = Parent(deck),
            Kind = AddShapeKind.Connector,
            Start = new ConnectorTargetJson { Shape = Ref(deck.Slide.Shapes.Shapes[0]) },
            End = new ConnectorTargetJson { Shape = Ref(deck.Slide.Shapes.Shapes[1]) },
        });
    }

    [TestMethod]
    [DataRow("preset", "PSA0901")]
    [DataRow("adjustment", "PSA0902")]
    [DataRow("adjustmentRange", "PSA0902")]
    [DataRow("coordinate", "PSA0917")]
    [DataRow("negative", "PSA3806")]
    [DataRow("zIndex", "PSA3806")]
    [DataRow("rotation", "PSA3806")]
    [DataRow("name", "PSA3806")]
    [DataRow("noBounds", "PSA3805")]
    [DataRow("member", "PSA3805")]
    [DataRow("site", "PSA0910")]
    [DataRow("connectorPreset", "PSA3806")]
    [DataRow("text", "PSA1101")]
    [DataRow("parent", "PSA3803")]
    public void Errors(string name, string code)
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();
        AddShapeOperation box = Auto(deck);
        var connector = new AddShapeOperation
        {
            Parent = Parent(deck),
            Kind = AddShapeKind.Connector,
            Start = new ConnectorTargetJson { Shape = Ref(a) },
            End = new ConnectorTargetJson { X = Emu(0), Y = Emu(0) },
        };
        AddShapeOperation operation = name switch
        {
            "preset" => box with { Preset = "roundedRect" },
            "adjustment" => box with { Preset = "roundRect", Adjustments = new System.Collections.Generic.Dictionary<string, long> { ["nope"] = 1 } },
            "adjustmentRange" => box with { Preset = "roundRect", Adjustments = new System.Collections.Generic.Dictionary<string, long> { ["adj"] = 90000 } },
            "coordinate" => box with { Bounds = Box(long.MaxValue / 2, 0, 1, 1) },
            "negative" => box with { Bounds = Box(0, 0, -1, 1) },
            "zIndex" => box with { ZIndex = 4 },
            "rotation" => box with { Degrees = 3601 },
            "name" => box with { Name = string.Empty },
            "noBounds" => box with { Bounds = null },
            "member" => box with { From = At(0, 0) },
            "site" => connector with { Start = new ConnectorTargetJson { Shape = Ref(a), Site = 9 } },
            "connectorPreset" => connector with { Preset = "rect" },
            "text" => box with { Text = new TextContentJson { Text = "a\u0001b" } },
            _ => box with { Parent = "slide:999" },
        };

        Assert.AreEqual(code, SingleError(deck, operation).Code);
    }

    [TestMethod]
    public void Schema_IsPublished()
    {
        Assert.IsTrue(AgentSchemas.TryGetText("operations/addShape", out string? text));
        Assert.AreEqual("addShape", JsonElement.Parse(text).GetProperty("title").GetString());
    }
}
