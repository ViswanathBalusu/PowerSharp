// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Shapes;
using static PowerSharp.Tests.Agent.Operations.Shapes.ShapeOps;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Agent.Operations.Shapes;

/// <summary>Tests of alignShapes and distributeShapes (T09.14.06, FR-SHP-424, FR-SHP-425). The slide is 12,192,000 x 6,858,000.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-424")]
[Requirement("FR-SHP-425")]
[Requirement("TR-SHP-012")]
public sealed class ArrangementOperationTests
{
    [TestMethod]
    [DataRow(AlignReference.Selection, 100, 100, 100)]
    [DataRow(AlignReference.Slide, 0, 0, 0)]
    [DataRow(AlignReference.KeyShape, 1000, 1000, 1000)]
    public void Align_EveryReference(AlignReference reference, int ax, int bx, int cx)
    {
        (ShapeDeck deck, AutoShape a, AutoShape b, AutoShape c) = Three();

        _ = Kit.Apply(
            deck.Presentation,
            new AlignShapesOperation
            {
                Targets = RefsOf(a, b, c),
                Alignment = ShapeAlignment.Left,
                RelativeTo = reference,
                KeyShape = reference == AlignReference.KeyShape ? Ref(b) : null,
            }).Applied();

        Assert.AreEqual(Box(ax, 200, 400, 100), a.GetSlideBounds());
        Assert.AreEqual(Box(bx, 500, 200, 300), b.GetSlideBounds());
        Assert.AreEqual(Box(cx, 900, 100, 100), c.GetSlideBounds());
    }

    // A turned by a quarter covers x 250 to 350; its frame starts at 100.
    [TestMethod]
    [DataRow(BoundsKind.RotatedFrame, 250)]
    [DataRow(BoundsKind.Visual, 250)]
    [DataRow(BoundsKind.Frame, 100)]
    public void Align_EveryBoundsKind(BoundsKind kind, int expected)
    {
        (ShapeDeck deck, AutoShape a, AutoShape b, _) = Three();
        a.Transform = Full(100, 200, 400, 100, degrees: 90);

        _ = Kit.Apply(deck.Presentation, new AlignShapesOperation { Targets = RefsOf(a, b), Alignment = ShapeAlignment.Left, Bounds = kind }).Applied();

        Assert.AreEqual(Box(expected, 500, 200, 300), b.GetSlideBounds());
    }

    // Widths 400, 200 and 100 from 100 to 2100: two gaps of 650.
    [TestMethod]
    [DataRow(AlignReference.Selection, null, 100, 1150, 2000)]
    [DataRow(AlignReference.Selection, 10, 100, 510, 720)]
    [DataRow(AlignReference.Slide, null, 0, 6096050, 12191900)]
    [DataRow(AlignReference.Slide, 50, 6095600, 6096050, 6096300)]
    public void Distribute_EveryReferenceAndSpacing(AlignReference reference, int? spacing, int ax, int bx, int cx)
    {
        (ShapeDeck deck, AutoShape a, AutoShape b, AutoShape c) = Three();

        _ = Kit.Apply(
            deck.Presentation,
            new DistributeShapesOperation
            {
                Targets = RefsOf(a, b, c),
                Direction = DistributeDirection.Horizontal,
                RelativeTo = reference,
                Spacing = spacing is { } gap ? LengthJson.FromEmu(gap) : null,
            }).Applied();

        Assert.AreEqual(Box(ax, 200, 400, 100), a.GetSlideBounds());
        Assert.AreEqual(Box(bx, 500, 200, 300), b.GetSlideBounds());
        Assert.AreEqual(Box(cx, 900, 100, 100), c.GetSlideBounds());
    }

    [TestMethod]
    public void Apply_DryRunUndoRollback()
    {
        DryRunUndoAndRollback(static deck => new AlignShapesOperation { Targets = RefsOf([.. deck.Slide.Shapes.Shapes]), Alignment = ShapeAlignment.Top });
        DryRunUndoAndRollback(static deck => new DistributeShapesOperation { Targets = RefsOf([.. deck.Slide.Shapes.Shapes]), Direction = DistributeDirection.Vertical, Spacing = LengthJson.FromEmu(5) });
    }

    [TestMethod]
    public void Align_OneShapeWithTheSelection_WarnsAndChangesNothing()
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();

        ApplyResult result = Kit.Apply(deck.Presentation, new AlignShapesOperation { Targets = [Ref(a)], Alignment = ShapeAlignment.Left }).Applied().Result;

        Assert.AreEqual("PSA0914", result.Operations[0].Diagnostics.Single().Code);
        Assert.AreEqual(0, result.Operations[0].Changed.Count);
        Assert.AreEqual(result.VersionBefore, result.VersionAfter);
    }

    [TestMethod]
    public void Apply_Errors()
    {
        (ShapeDeck deck, AutoShape a, AutoShape b, _) = Three();
        var group = new GroupShape();
        deck.Slide.Shapes.Shapes.Add(group);
        var child = new AutoShape { DeclaredTransform = Full(0, 0, 10, 10) };
        group.Shapes.Add(child);

        static AlignShapesOperation Align(params string[] targets)
        {
            return new() { Targets = targets, Alignment = ShapeAlignment.Left };
        }

        static DistributeShapesOperation Distribute(params string[] targets)
        {
            return new() { Targets = targets, Direction = DistributeDirection.Horizontal };
        }

        Assert.AreEqual("PSA0915", SingleError(deck, Align(Ref(a), Ref(child))).Code);
        Assert.AreEqual("PSA0915", SingleError(deck, Distribute(Ref(a), Ref(b), Ref(child))).Code);
        Assert.AreEqual("PSA0914", SingleError(deck, Distribute(Ref(a), Ref(b))).Code);
        Assert.AreEqual("PSA3805", SingleError(deck, Align(Ref(a), Ref(b)) with { RelativeTo = AlignReference.KeyShape }).Code);
        Assert.AreEqual("PSA3806", SingleError(deck, Align(Ref(a), Ref(b)) with { RelativeTo = AlignReference.KeyShape, KeyShape = Ref(child) }).Code);
        Assert.AreEqual("PSA3805", SingleError(deck, Distribute(Ref(a), Ref(b)) with { RelativeTo = AlignReference.KeyShape }).Code);
        Assert.AreEqual("PSA0408", SingleError(deck, Distribute(Ref(a), Ref(b)) with { Spacing = LengthJson.FromPercent(Primitives.Ratio.Zero) }).Code);
        Assert.AreEqual("PSA0917", SingleError(deck, Distribute(Ref(a), Ref(b)) with { Spacing = LengthJson.FromLength(Primitives.Length.MaxCoordinate) }).Code);

        a.Locks = ShapeLockFlags.Move;
        Assert.AreEqual("PSA0905", SingleError(deck, Align(Ref(a), Ref(b))).Code);
        Assert.AreEqual("PSA0905", SingleError(deck, Distribute(Ref(a), Ref(b)) with { Spacing = LengthJson.FromEmu(0) }).Code);
        _ = Kit.Apply(deck.Presentation, Align(Ref(a), Ref(b)) with { OverrideLocks = true }).Applied();
    }

    [TestMethod]
    public void ApplyJson_AndEveryExample_AreAccepted()
    {
        (ShapeDeck deck, AutoShape a, AutoShape b, _) = Three();
        string json = "{\"ops\":[{\"op\":\"alignShapes\",\"targets\":[\"" + Ref(a) + "\",\"" + Ref(b) + "\"],\"alignment\":\"right\",\"relativeTo\":\"slide\",\"bounds\":\"rotatedFrame\"},"
            + "{\"op\":\"distributeShapes\",\"targets\":[\"" + Ref(a) + "\",\"" + Ref(b) + "\"],\"direction\":\"vertical\",\"spacing\":\"1pt\"}]}";

        _ = Kit.ApplyJson(deck.Presentation, json).Applied();

        // Right edges on the slide edge; then B stands 12,700 below A, which ends at 300.
        Assert.AreEqual(Box(12191600, 200, 400, 100), a.GetSlideBounds());
        Assert.AreEqual(Box(12191800, 13000, 200, 300), b.GetSlideBounds());

        foreach (OperationDescriptor descriptor in ShapeOperationModule.Instance.Operations)
        {
            string example = descriptor.GetSchema().GetProperty("examples")[0].GetRawText();
            DeckOperation? operation = System.Text.Json.JsonSerializer.Deserialize(example, OperationRegistry.Core.OperationTypeInfo);
            Assert.IsNotNull(operation, descriptor.Name);
            Assert.AreEqual(descriptor.Name, operation.Op);
        }
    }
}
