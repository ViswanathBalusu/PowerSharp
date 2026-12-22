// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Tests.Shapes;
using static PowerSharp.Tests.Agent.Operations.Shapes.ShapeOps;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Agent.Operations.Shapes;

/// <summary>Tests of setRotation and setFlip (T09.14.02, FR-SHP-415, FR-SHP-416).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-415")]
[Requirement("FR-SHP-416")]
[Requirement("TR-SHP-012")]
public sealed class RotationFlipTests
{
    [TestMethod]
    [DataRow(0, 90, false, 90)]
    [DataRow(0, -90, false, 270)]
    [DataRow(0, 3600, false, 0)]
    [DataRow(30, 725, false, 5)]
    [DataRow(350, 20, true, 10)]
    [DataRow(10, -30, true, 340)]
    public void SetRotation_Normalizes(int start, int degrees, bool relative, int expected)
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();
        a.Transform = Full(100, 200, 400, 100, degrees: start);

        _ = Kit.Apply(deck.Presentation, new SetRotationOperation { Target = Ref(a), Degrees = degrees, Relative = relative }).Applied();

        Assert.AreEqual(Degrees(expected), a.GetEffectiveFrame().Value.Rotation);
        Assert.AreEqual(At(100, 200), a.Transform!.Offset);
    }

    [TestMethod]
    public void SetFlip_SetsAndToggles()
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();
        string target = Ref(a);

        _ = Kit.Apply(deck.Presentation, new SetFlipOperation { Target = target, Horizontal = true }).Applied();
        Assert.AreEqual((true, false), Flips(a));
        _ = Kit.Apply(deck.Presentation, new SetFlipOperation { Target = target, Horizontal = true, Vertical = true, Toggle = true }).Applied();
        Assert.AreEqual((false, true), Flips(a));
        _ = Kit.Apply(deck.Presentation, new SetFlipOperation { Target = target, Vertical = false }).Applied();
        Assert.AreEqual((false, false), Flips(a));
    }

    [TestMethod]
    public void Apply_DryRunUndoRollback()
    {
        DryRunUndoAndRollback(static deck => new SetRotationOperation { Target = Ref(deck.Slide.Shapes.Shapes[0]), Degrees = 45 });
        DryRunUndoAndRollback(static deck => new SetFlipOperation { Target = Ref(deck.Slide.Shapes.Shapes[0]), Vertical = true });
    }

    [TestMethod]
    public void Apply_TablesLocksAndRanges()
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();
        Table table = Add(deck.Slide, new Table(), transform: Full(0, 0, 100, 100));
        a.Locks = ShapeLockFlags.Rotate;

        Assert.AreEqual("PSA0908", SingleError(deck, new SetRotationOperation { Target = Ref(table), Degrees = 5 }).Code);
        Assert.AreEqual("PSA0908", SingleError(deck, new SetFlipOperation { Target = Ref(table), Horizontal = true }).Code);
        Assert.AreEqual("PSA0905", SingleError(deck, new SetRotationOperation { Target = Ref(a), Degrees = 5 }).Code);
        Assert.AreEqual("PSA0905", SingleError(deck, new SetFlipOperation { Target = Ref(a), Horizontal = true }).Code);
        Assert.AreEqual("PSA3806", SingleError(deck, new SetRotationOperation { Target = Ref(deck.Slide.Shapes.Shapes[1]), Degrees = 3601 }).Code);
        Assert.AreEqual("PSA3805", SingleError(deck, new SetFlipOperation { Target = Ref(deck.Slide.Shapes.Shapes[1]) }).Code);

        _ = Kit.Apply(deck.Presentation, new SetRotationOperation { Target = Ref(a), Degrees = 5, OverrideLocks = true }).Applied();
        Assert.AreEqual(Degrees(5), a.GetEffectiveFrame().Value.Rotation);
    }

    private static (bool, bool) Flips(Shape shape)
    {
        ShapeFrame frame = shape.GetEffectiveFrame().Value;
        return (frame.FlipHorizontal, frame.FlipVertical);
    }
}
