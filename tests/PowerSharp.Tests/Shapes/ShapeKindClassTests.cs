// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Tests of the auto shape, group and connector classes: construction, the text-box and background-fill flags, connector
/// ends and the removal of a group left empty (T09.01.07, IR-SHP-001, FR-SHP-002, FR-SHP-180, FR-SHP-207).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-SHP-001")]
[Requirement("FR-SHP-002")]
[Requirement("FR-SHP-207")]
public sealed class ShapeKindClassTests
{
    private static readonly Guid s_seed = new("0b6f3c52-8e3d-4a51-9a0c-1e2d3c4b5a69");

    // ---- Fixtures ----

    // A tree attached to a presentation, so that its mutations are versioned.
    private static (Presentation Presentation, ShapeTree Tree) NewVersionedTree()
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        var tree = new ShapeTree();
        tree.AttachTo(presentation);
        return (presentation, tree);
    }

    private static T Add<T>(ShapeCollection shapes, T shape)
        where T : Shape
    {
        shapes.Add(shape);
        return shape;
    }

    private static void AssertOneChange(Presentation presentation, Action mutation)
    {
        long before = presentation.Version;
        mutation();
        Assert.AreEqual(before + 1, presentation.Version);
    }

    private static void AssertNoChange(Presentation presentation, Action mutation)
    {
        long before = presentation.Version;
        mutation();
        Assert.AreEqual(before, presentation.Version);
    }

    // ---- Construction (IR-SHP-001) ----

    [TestMethod]
    public void ConcreteKinds_AreSealedShapes()
    {
        Type[] kinds = [typeof(AutoShape), typeof(GroupShape), typeof(Connector)];

        foreach (Type kind in kinds)
        {
            Assert.IsTrue(kind.IsSealed, kind.Name);
            Assert.IsTrue(kind.IsSubclassOf(typeof(Shape)), kind.Name);
            Assert.IsEmpty(kind.GetConstructors(), kind.Name + " has no public constructor; shapes are created by the model.");
        }
    }

    [TestMethod]
    public void NewAutoShape_IsADetachedAutoShapeWithDefaultFlags()
    {
        var shape = new AutoShape();

        Assert.AreEqual(ShapeKind.AutoShape, shape.Kind);
        Assert.IsFalse(shape.IsTextBox);
        Assert.IsFalse(shape.UseBackgroundFill);
        Assert.AreEqual(0u, shape.Id);
        Assert.IsNull(shape.Tree);
        Assert.AreEqual(-1, shape.ZIndex);
        Assert.AreEqual(string.Empty, shape.Name);
    }

    [TestMethod]
    public void NewGroup_IsADetachedEmptyGroup()
    {
        var group = new GroupShape();

        Assert.AreEqual(ShapeKind.Group, group.Kind);
        Assert.IsEmpty(group.Shapes);
        Assert.IsNull(group.Tree);
    }

    [TestMethod]
    public void NewConnector_IsADetachedConnectorWithFreeEnds()
    {
        var connector = new Connector();

        Assert.AreEqual(ShapeKind.Connector, connector.Kind);
        Assert.IsNull(connector.Start);
        Assert.IsNull(connector.End);
        Assert.AreEqual(Shape.GetSupportedLocks(ShapeKind.Connector), connector.SupportedLocks);
    }

    [TestMethod]
    public void ShapesOfEveryNewKind_JoinATreeAndGetIds()
    {
        var tree = new ShapeTree();
        AutoShape box = Add(tree.Shapes, new AutoShape());
        GroupShape group = Add(tree.Shapes, new GroupShape());
        Connector line = Add(group.Shapes, new Connector());

        Assert.AreEqual(2u, box.Id);
        Assert.AreEqual(3u, group.Id);
        Assert.AreEqual(4u, line.Id);
        Assert.AreSame(group, line.ParentGroup);
        Assert.AreSame(tree, line.Tree);
        CollectionAssert.AreEqual(new Shape[] { box, group, line }, tree.Descendants().ToArray());
    }

    // ---- IsTextBox and UseBackgroundFill (SR-SHP-003, SR-SHP-024) ----

    [TestMethod]
    public void IsTextBox_SwitchesTheKind_AndKeepsTheLocks()
    {
        var shape = new AutoShape { Locks = ShapeLockFlags.EditText | ShapeLockFlags.Move };

        shape.IsTextBox = true;

        Assert.IsTrue(shape.IsTextBox);
        Assert.AreEqual(ShapeKind.TextBox, shape.Kind);
        Assert.AreEqual(Shape.GetSupportedLocks(ShapeKind.AutoShape), shape.SupportedLocks);
        Assert.AreEqual(ShapeLockFlags.EditText | ShapeLockFlags.Move, shape.Locks);

        shape.IsTextBox = false;

        Assert.AreEqual(ShapeKind.AutoShape, shape.Kind);
    }

    [TestMethod]
    public void UseBackgroundFill_IsStored_AndIndependentOfIsTextBox()
    {
        var shape = new AutoShape { UseBackgroundFill = true };

        Assert.IsTrue(shape.UseBackgroundFill);
        Assert.IsFalse(shape.IsTextBox);
        Assert.AreEqual(ShapeKind.AutoShape, shape.Kind);

        shape.UseBackgroundFill = false;

        Assert.IsFalse(shape.UseBackgroundFill);
    }

    [TestMethod]
    public void AutoShapeFlags_RecordOneChangeEach_AndNoOpsRecordNothing()
    {
        (Presentation presentation, ShapeTree tree) = NewVersionedTree();
        AutoShape shape = Add(tree.Shapes, new AutoShape());

        AssertOneChange(presentation, () => shape.IsTextBox = true);
        AssertNoChange(presentation, () => shape.IsTextBox = true);
        AssertOneChange(presentation, () => shape.UseBackgroundFill = true);
        AssertNoChange(presentation, () => shape.UseBackgroundFill = true);
        AssertOneChange(presentation, () => shape.IsTextBox = false);
    }

    // ---- ConnectionEnd ----

    [TestMethod]
    public void ConnectionEnd_IsAReadOnlyRecordStruct_WithValueEquality()
    {
        var end = new ConnectionEnd(7, 2);

        Assert.IsTrue(typeof(ConnectionEnd).IsValueType);
        Assert.IsTrue(typeof(IEquatable<ConnectionEnd>).IsAssignableFrom(typeof(ConnectionEnd)));
        Assert.AreEqual(7u, end.ShapeId);
        Assert.AreEqual(2, end.SiteIndex);
        Assert.AreEqual(new ConnectionEnd(7, 2), end);
        Assert.IsTrue(end == new ConnectionEnd(7, 2));
        Assert.IsTrue(end != new ConnectionEnd(7, 3));
        Assert.IsTrue(end != new ConnectionEnd(8, 2));
        Assert.AreEqual(new ConnectionEnd(7, 2).GetHashCode(), end.GetHashCode());
        Assert.AreEqual(new ConnectionEnd(0, 0), default);
    }

    [TestMethod]
    public void ConnectionEnd_RejectsANegativeSiteIndex()
    {
        ArgumentOutOfRangeException error = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ConnectionEnd(3, -1));

        Assert.AreEqual("siteIndex", error.ParamName);
        Assert.AreEqual(int.MaxValue, new ConnectionEnd(uint.MaxValue, int.MaxValue).SiteIndex);
    }

    // ---- Connector ends (FR-SHP-180, spec 09 section 3.7) ----

    [TestMethod]
    public void ConnectorEnds_GlueToShapesOfTheTree_AtAnyDepth_AndNullFreesThem()
    {
        var tree = new ShapeTree();
        AutoShape first = Add(tree.Shapes, new AutoShape());
        GroupShape group = Add(tree.Shapes, new GroupShape());
        AutoShape nested = Add(group.Shapes, new AutoShape());
        Connector connector = Add(tree.Shapes, new Connector());

        connector.Start = new ConnectionEnd(first.Id, 3);
        connector.End = new ConnectionEnd(nested.Id, 0);

        Assert.AreEqual(new ConnectionEnd(first.Id, 3), connector.Start);
        Assert.AreEqual(new ConnectionEnd(nested.Id, 0), connector.End);

        connector.Start = null;

        Assert.IsNull(connector.Start);
        Assert.AreEqual(new ConnectionEnd(nested.Id, 0), connector.End, "The ends are independent.");
    }

    [TestMethod]
    public void ConnectorEnds_InATree_RejectMissingShapesGroupsAndTheConnectorItself()
    {
        var tree = new ShapeTree();
        AutoShape target = Add(tree.Shapes, new AutoShape());
        GroupShape group = Add(tree.Shapes, new GroupShape());
        Add(group.Shapes, new AutoShape());
        Connector connector = Add(tree.Shapes, new Connector());
        connector.End = new ConnectionEnd(target.Id, 1);

        ArgumentException missing = Assert.ThrowsExactly<ArgumentException>(() => connector.Start = new ConnectionEnd(999, 0));
        ArgumentException toGroup = Assert.ThrowsExactly<ArgumentException>(() => connector.End = new ConnectionEnd(group.Id, 0));
        ArgumentException toSelf = Assert.ThrowsExactly<ArgumentException>(() => connector.Start = new ConnectionEnd(connector.Id, 0));
        ArgumentException toRoot = Assert.ThrowsExactly<ArgumentException>(() => connector.Start = new ConnectionEnd(1, 0));

        Assert.AreEqual("value", missing.ParamName);
        StringAssert.Contains(missing.Message, "999");
        StringAssert.Contains(toGroup.Message, "group");
        Assert.AreEqual("value", toSelf.ParamName);
        Assert.AreEqual("value", toRoot.ParamName, "The tree root ID names no shape.");
        Assert.IsNull(connector.Start, "A refused end changes nothing.");
        Assert.AreEqual(new ConnectionEnd(target.Id, 1), connector.End);
    }

    [TestMethod]
    public void ConnectorEnds_OfADetachedConnector_AreNotChecked()
    {
        var connector = new Connector { Start = new ConnectionEnd(42, 5), End = new ConnectionEnd(0, 0) };

        Assert.AreEqual(new ConnectionEnd(42, 5), connector.Start);
        Assert.AreEqual(new ConnectionEnd(0, 0), connector.End);
    }

    [TestMethod]
    public void ConnectorEnds_ReadFromAFile_AreKeptEvenWhenTheirShapeIsMissing()
    {
        var tree = new ShapeTree();
        Connector connector = Add(tree.Shapes, new Connector());

        connector.SetEndsAsRead(new ConnectionEnd(77, 2), null);

        Assert.AreEqual(new ConnectionEnd(77, 2), connector.Start);
        Assert.IsNull(connector.End);
    }

    [TestMethod]
    public void ConnectorEnds_RecordOneChangeEach_AndNoOpsRecordNothing()
    {
        (Presentation presentation, ShapeTree tree) = NewVersionedTree();
        AutoShape target = Add(tree.Shapes, new AutoShape());
        Connector connector = Add(tree.Shapes, new Connector());

        AssertOneChange(presentation, () => connector.Start = new ConnectionEnd(target.Id, 0));
        AssertNoChange(presentation, () => connector.Start = new ConnectionEnd(target.Id, 0));
        AssertOneChange(presentation, () => connector.End = new ConnectionEnd(target.Id, 2));
        AssertOneChange(presentation, () => connector.Start = null);
        AssertNoChange(presentation, () => connector.Start = null);
        AssertOneChange(presentation, () => connector.SetEndsAsRead(new ConnectionEnd(50, 1), new ConnectionEnd(51, 1)));
        AssertNoChange(presentation, () => connector.SetEndsAsRead(new ConnectionEnd(50, 1), new ConnectionEnd(51, 1)));
        AssertNoChange(presentation, () => Assert.ThrowsExactly<ArgumentException>(() => connector.End = new ConnectionEnd(999, 0)));
    }

    // ---- Empty-group removal (FR-SHP-207, spec 09 section 3.7) ----

    [TestMethod]
    public void RemovingTheLastChildOfAGroup_RemovesTheGroup()
    {
        var tree = new ShapeTree();
        AutoShape before = Add(tree.Shapes, new AutoShape());
        GroupShape group = Add(tree.Shapes, new GroupShape());
        AutoShape child = Add(group.Shapes, new AutoShape());
        AutoShape after = Add(tree.Shapes, new AutoShape());
        uint groupId = group.Id;

        Assert.IsTrue(group.Shapes.Remove(child));

        CollectionAssert.AreEqual(new Shape[] { before, after }, tree.Shapes.ToArray());
        Assert.IsNull(group.Parent);
        Assert.IsNull(child.Parent);
        Assert.IsEmpty(group.Shapes);
        Assert.AreEqual(groupId, group.Id, "A removed group keeps its ID.");
        Assert.IsNull(tree.FindById(groupId));
    }

    [TestMethod]
    public void RemoveAtAndClear_OfAGroupsLastChildren_RemoveTheGroup()
    {
        var tree = new ShapeTree();
        GroupShape first = Add(tree.Shapes, new GroupShape());
        AutoShape only = Add(first.Shapes, new AutoShape());
        GroupShape second = Add(tree.Shapes, new GroupShape());
        AutoShape a = Add(second.Shapes, new AutoShape());
        Connector b = Add(second.Shapes, new Connector());

        first.Shapes.RemoveAt(0);

        CollectionAssert.AreEqual(new Shape[] { second }, tree.Shapes.ToArray());
        Assert.IsNull(only.Parent);

        second.Shapes.Clear();

        Assert.IsEmpty(tree.Shapes);
        Assert.IsNull(second.Parent);
        Assert.IsNull(a.Parent);
        Assert.IsNull(b.Parent);
        Assert.IsEmpty(second.Shapes);
    }

    [TestMethod]
    public void RemovingAChildThatIsNotTheLast_KeepsTheGroup()
    {
        var tree = new ShapeTree();
        GroupShape group = Add(tree.Shapes, new GroupShape());
        AutoShape a = Add(group.Shapes, new AutoShape());
        AutoShape b = Add(group.Shapes, new AutoShape());

        group.Shapes.Remove(a);

        Assert.AreSame(tree, group.Tree);
        CollectionAssert.AreEqual(new Shape[] { b }, group.Shapes.ToArray());
        Assert.IsFalse(group.Shapes.Remove(a), "A shape that is not in the group is not removed, and the group stays.");
        Assert.AreSame(tree, group.Tree);
    }

    [TestMethod]
    public void RemovingTheLastChild_RemovesEveryEnclosingGroupLeftEmpty_AndStopsAtOneWithOtherChildren()
    {
        var tree = new ShapeTree();
        GroupShape outer = Add(tree.Shapes, new GroupShape());
        AutoShape sibling = Add(outer.Shapes, new AutoShape());
        GroupShape middle = Add(outer.Shapes, new GroupShape());
        GroupShape inner = Add(middle.Shapes, new GroupShape());
        AutoShape leaf = Add(inner.Shapes, new AutoShape());
        (uint middleId, uint innerId, uint leafId) = (middle.Id, inner.Id, leaf.Id);

        inner.Shapes.Remove(leaf);

        CollectionAssert.AreEqual(new Shape[] { sibling }, outer.Shapes.ToArray());
        Assert.AreSame(tree, outer.Tree);
        Assert.IsNull(middle.Parent);
        Assert.IsNull(inner.Parent, "Every emptied group is taken out of its parent.");
        Assert.IsNull(leaf.Parent);
        Assert.IsEmpty(middle.Shapes);
        Assert.IsEmpty(inner.Shapes);
        Assert.AreEqual(middleId, middle.Id);
        Assert.AreEqual(innerId, inner.Id);
        Assert.AreEqual(leafId, leaf.Id);
        CollectionAssert.AreEqual(new Shape[] { outer, sibling }, tree.Descendants().ToArray());

        outer.Shapes.Remove(sibling);

        Assert.IsEmpty(tree.Shapes);
    }

    [TestMethod]
    public void RemovingTheLastChild_IsOneChange_AndTheRemovedShapeCanBeInsertedElsewhere()
    {
        (Presentation presentation, ShapeTree tree) = NewVersionedTree();
        GroupShape outer = Add(tree.Shapes, new GroupShape());
        GroupShape inner = Add(outer.Shapes, new GroupShape());
        AutoShape leaf = Add(inner.Shapes, new AutoShape());
        uint leafId = leaf.Id;

        AssertOneChange(presentation, () => inner.Shapes.Remove(leaf));
        Assert.IsEmpty(tree.Shapes);

        tree.Shapes.Add(leaf);

        Assert.AreSame(tree, leaf.Tree);
        Assert.AreEqual(leafId, leaf.Id, "Inside one tree the shape keeps its ID.");

        GroupShape group = Add(tree.Shapes, new GroupShape());
        Add(group.Shapes, new AutoShape());
        Add(group.Shapes, new AutoShape());
        AssertOneChange(presentation, () => group.Shapes.Clear());
        AssertNoChange(presentation, () => group.Shapes.Clear());
        CollectionAssert.AreEqual(new Shape[] { leaf }, tree.Shapes.ToArray());
    }

    [TestMethod]
    public void AGroupOutsideAnyCollection_MayBeLeftEmpty()
    {
        var detached = new GroupShape();
        var child = new AutoShape();
        detached.Shapes.Add(child);

        detached.Shapes.Remove(child);

        Assert.IsEmpty(detached.Shapes);
        Assert.IsNull(child.Parent);

        var holder = new GroupShape();
        var inner = new GroupShape();
        var leaf = new AutoShape();
        holder.Shapes.Add(inner);
        inner.Shapes.Add(leaf);

        inner.Shapes.Remove(leaf);

        Assert.IsEmpty(holder.Shapes, "The emptied group leaves its collection even when that belongs to a detached group.");
        Assert.IsNull(inner.Parent);
    }

    [TestMethod]
    public void RemovingTheLastChild_ThroughTheInternalDetach_KeepsTheGroup()
    {
        var tree = new ShapeTree();
        GroupShape group = Add(tree.Shapes, new GroupShape());
        AutoShape child = Add(group.Shapes, new AutoShape());

        Assert.IsTrue(group.Shapes.DetachItem(child));

        Assert.AreSame(tree, group.Tree, "Readers and the model use the internal removal, which keeps the group.");
        Assert.IsEmpty(group.Shapes);
    }
}
