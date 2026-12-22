// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Shapes;
using static PowerSharp.Tests.Agent.Operations.Shapes.ShapeOps;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Agent.Operations.Shapes;

/// <summary>Tests of duplicateShape (T09.13.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-413")]
[Requirement("TR-SHP-012")]
public sealed class DuplicateShapeTests
{
    // 12 pt at 12,700 EMU each.
    private const long TwelvePoints = 152_400;

    private static ShapeOffsetJson By(long dx, long dy)
    {
        return new ShapeOffsetJson { Dx = LengthJson.FromEmu(dx), Dy = LengthJson.FromEmu(dy) };
    }

    private static (long, long, long, long) FrameOf(Shape shape)
    {
        ShapeFrame frame = shape.GetEffectiveFrame().Value;
        return (frame.X.Emu, frame.Y.Emu, frame.Width.Emu, frame.Height.Emu);
    }

    private static Shape Duplicate(ShapeDeck deck, ShapeCollection parent, DuplicateShapeOperation operation)
    {
        ApplyResult result = Kit.Apply(deck.Presentation, operation).Applied().Result;
        ElementRef created = result.Operations[0].Created.Single();
        return parent.Single(shape => ElementRef.Of(shape).Equals(created));
    }

    // A group at (1000, 1000) of 200 by 200 whose child space is 100 by 100, so its children are drawn twice as large.
    private static GroupShape Scaled(ShapeDeck deck)
    {
        GroupShape group = Add(deck.Slide, new GroupShape { Name = "G", DeclaredGroupTransform = new DeclaredGroupTransform(At(1000, 1000), Sized(200, 200), At(0, 0), Sized(100, 100), null, null, null) });
        group.Shapes.Add(new AutoShape { Name = "In", DeclaredTransform = Full(10, 20, 30, 40) });
        return group;
    }

    [TestMethod]
    public void SameSlide_DefaultOffset_InFrontWithANewId()
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();

        Shape copy = Duplicate(deck, deck.Slide.Shapes.Shapes, new DuplicateShapeOperation { Target = Ref(a) });

        Assert.AreEqual((100 + TwelvePoints, 200 + TwelvePoints, 400L, 100L), FrameOf(copy));
        Assert.AreEqual((100L, 200L, 400L, 100L), FrameOf(a));
        Assert.AreEqual("ABCA", Order(deck));
        Assert.AreNotEqual(a.Id, copy.Id);
    }

    [TestMethod]
    public void SameSlide_OffsetAndZIndex()
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();

        Shape copy = Duplicate(deck, deck.Slide.Shapes.Shapes, new DuplicateShapeOperation { Target = Ref(a), Offset = By(-30, 7), ZIndex = 1 });
        Shape right = Duplicate(deck, deck.Slide.Shapes.Shapes, new DuplicateShapeOperation { Target = Ref(a), Offset = new ShapeOffsetJson { Dx = LengthJson.FromEmu(5) } });

        Assert.AreEqual((70L, 207L, 400L, 100L), FrameOf(copy));
        Assert.AreEqual((105L, 200L, 400L, 100L), FrameOf(right), "An offset of one axis leaves the other.");
        Assert.AreEqual("AABCA", Order(deck));
    }

    [TestMethod]
    public void OtherSlide_KeepsThePlace_UnlessAnOffsetIsGiven()
    {
        (ShapeDeck deck, _, AutoShape b, _) = Three();
        Slide other = deck.Presentation.Slides.Add(deck.Layout);
        string parent = ElementRef.Of(other).ToString();

        Shape copy = Duplicate(deck, other.Shapes.Shapes, new DuplicateShapeOperation { Target = Ref(b), ToParent = parent });
        Shape moved = Duplicate(deck, other.Shapes.Shapes, new DuplicateShapeOperation { Target = Ref(b), ToParent = parent, Offset = By(1, 2) });

        Assert.AreEqual((1000L, 500L, 200L, 300L), FrameOf(copy));
        Assert.AreEqual((1001L, 502L, 200L, 300L), FrameOf(moved));
        Assert.AreEqual("ABC", Order(deck));
    }

    [TestMethod]
    public void InAScaledGroup_TheOffsetIsMeasuredOnTheSlide()
    {
        (ShapeDeck deck, _, _, _) = Three();
        GroupShape group = Scaled(deck);

        Shape copy = Duplicate(deck, group.Shapes, new DuplicateShapeOperation { Target = Ref(group.Shapes[0]), Offset = By(20, 40) });

        Assert.AreEqual((20L, 40L, 30L, 40L), FrameOf(copy));
    }

    [TestMethod]
    public void OutOfAndIntoAGroup_LooksTheSameOnTheSlide()
    {
        (ShapeDeck deck, _, _, _) = Three();
        GroupShape group = Scaled(deck);

        Shape outside = Duplicate(deck, deck.Slide.Shapes.Shapes, new DuplicateShapeOperation { Target = Ref(group.Shapes[0]), ToParent = ElementRef.Of(deck.Slide).ToString(), Offset = By(0, 0) });
        Shape inside = Duplicate(deck, group.Shapes, new DuplicateShapeOperation { Target = Ref(outside), ToParent = Ref(group), Offset = By(0, 0) });

        Assert.AreEqual((1020L, 1040L, 60L, 80L), FrameOf(outside));
        Assert.AreEqual((10L, 20L, 30L, 40L), FrameOf(inside));
    }

    [TestMethod]
    public void Group_CopiesItsChildren_AndConnectorEndsFollow()
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();
        GroupShape group = Scaled(deck);
        var connector = new Connector { Name = "Line", DeclaredTransform = Full(0, 0, 10, 10) };
        group.Shapes.Add(connector);
        connector.Start = new ConnectionEnd(group.Shapes[0].Id, 1);
        connector.End = new ConnectionEnd(a.Id, 2);

        var copy = (GroupShape)Duplicate(deck, deck.Slide.Shapes.Shapes, new DuplicateShapeOperation { Target = Ref(group) });

        Assert.AreEqual("In,Line", string.Join(',', copy.Shapes.Select(static shape => shape.Name)));
        Assert.AreEqual(new ConnectionEnd(copy.Shapes[0].Id, 1), ((Connector)copy.Shapes[1]).Start);
        Assert.IsNull(((Connector)copy.Shapes[1]).End);
    }

    [TestMethod]
    public void DryRun_Undo_Rollback()
    {
        DryRunUndoAndRollback(static deck => new DuplicateShapeOperation { Target = Ref(deck.Slide.Shapes.Shapes[0]) });
    }

    [TestMethod]
    [DataRow("parent", "PSA0903")]
    [DataRow("noParent", "PSA3803")]
    [DataRow("target", "PSA3803")]
    [DataRow("zIndex", "PSA3806")]
    [DataRow("offset", "PSA0917")]
    [DataRow("sum", "PSA0917")]
    [DataRow("placeholder", "PSA3804")]
    public void Errors(string name, string code)
    {
        (ShapeDeck deck, AutoShape a, AutoShape b, _) = Three();
        GroupShape group = Scaled(deck);
        AutoShape title = Add(deck.Slide, new AutoShape { Name = "Title" }, PlaceholderType.Title, Full(0, 0, 10, 10));
        var valid = new DuplicateShapeOperation { Target = Ref(a) };
        DuplicateShapeOperation operation = name switch
        {
            "parent" => valid with { ToParent = Ref(b) },
            "noParent" => valid with { ToParent = "slide:999" },
            "target" => valid with { Target = "slide:999/shape:1" },
            "zIndex" => valid with { ZIndex = 6 },
            "offset" => valid with { Offset = By(long.MaxValue / 2, 0) },
            "sum" => valid with { Offset = By(Length.MaxCoordinate.Emu, 0) },
            _ => valid with { Target = Ref(title), ToParent = Ref(group) },
        };

        Assert.AreEqual(code, SingleError(deck, operation).Code);
    }

    [TestMethod]
    public void Schema_IsPublished()
    {
        Assert.IsTrue(AgentSchemas.TryGetText("operations/duplicateShape", out string? text));
        Assert.AreEqual("duplicateShape", JsonElement.Parse(text).GetProperty("title").GetString());
    }
}
