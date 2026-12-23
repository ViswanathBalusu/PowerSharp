// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Shapes;
using PowerSharp.Tests.Shapes;

namespace PowerSharp.Tests.Agent.Operations.Shapes;

/// <summary>Tests of setShapeName, setHidden and setLocks (T09.15.03).</summary>
[TestClass]
public sealed class ShapePropertyOperationTests
{
    [TestMethod]
    public void SetShapeName_Renames()
    {
        (ShapeDeck deck, AutoShape a, _, _) = ShapeOps.Three();

        _ = ShapeOps.Kit.Apply(deck.Presentation, new SetShapeNameOperation { Target = ShapeOps.Ref(a), Name = "Title box" }).Applied();

        Assert.AreEqual("Title box", a.Name);
        ShapeOps.DryRunUndoAndRollback(static other => new SetShapeNameOperation { Target = ShapeOps.Ref(other.Slide.Shapes.Shapes[0]), Name = "Z" });
    }

    [TestMethod]
    public void SetShapeName_WarnsOfADuplicateAndStillRenames()
    {
        (ShapeDeck deck, AutoShape a, _, _) = ShapeOps.Three();

        ApplyResult result = ShapeOps.Kit.Apply(deck.Presentation, new SetShapeNameOperation { Target = ShapeOps.Ref(a), Name = "B" }).Applied().Result;

        Assert.AreEqual("B", a.Name);
        Assert.AreEqual("PSA0912", result.Operations.Single().Diagnostics.Single().Code);
    }

    [TestMethod]
    public void SetShapeName_RefusesEmptyLongAndControlCharacters()
    {
        (ShapeDeck deck, AutoShape a, _, _) = ShapeOps.Three();
        foreach (string name in new List<string> { string.Empty, new('x', 256), "a\nb" })
        {
            Assert.AreEqual("PSA3806", ShapeOps.SingleError(deck, new SetShapeNameOperation { Target = ShapeOps.Ref(a), Name = name }).Code);
        }

        Assert.AreEqual("A", a.Name);
    }

    [TestMethod]
    public void SetHidden_AppliesToEveryTarget()
    {
        (ShapeDeck deck, AutoShape a, AutoShape b, AutoShape c) = ShapeOps.Three();

        _ = ShapeOps.Kit.Apply(deck.Presentation, new SetHiddenOperation { Targets = ShapeOps.RefsOf(a, c), Hidden = true }).Applied();

        Assert.IsTrue(a.IsHidden && c.IsHidden);
        Assert.IsFalse(b.IsHidden);

        _ = ShapeOps.Kit.Apply(deck.Presentation, new SetHiddenOperation { Targets = ShapeOps.RefsOf(a), Hidden = false }).Applied();
        Assert.IsFalse(a.IsHidden);
    }

    [TestMethod]
    public void SetLocks_ChangesTheListedLocksOnly()
    {
        (ShapeDeck deck, AutoShape a, _, _) = ShapeOps.Three();
        a.Locks = ShapeLockFlags.Select;

        _ = ShapeOps.Kit.Apply(
            deck.Presentation,
            new SetLocksOperation { Target = ShapeOps.Ref(a), Locks = new Dictionary<string, bool> { ["move"] = true, ["aspectRatio"] = true, ["select"] = false } }).Applied();

        Assert.AreEqual(ShapeLockFlags.Move | ShapeLockFlags.AspectRatio, a.Locks);
    }

    [TestMethod]
    public void SetLocks_RefusesALockOfAnotherKind()
    {
        (ShapeDeck deck, AutoShape a, _, _) = ShapeOps.Three();
        foreach (string name in new List<string> { "crop", "Move", "fly" })
        {
            var operation = new SetLocksOperation { Target = ShapeOps.Ref(a), Locks = new Dictionary<string, bool> { [name] = true } };
            Assert.AreEqual("PSA0913", ShapeOps.SingleError(deck, operation).Code);
        }

        Assert.AreEqual(ShapeLockFlags.None, a.Locks);
    }
}
