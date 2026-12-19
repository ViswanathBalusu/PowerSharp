// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes;

/// <summary>Tests of the shape base class, its kinds and its position in the shape tree (T09.01.01, IR-SHP-001, FR-SHP-010).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-SHP-001")]
[Requirement("FR-SHP-010")]
public sealed class ShapeModelTests
{
    // ---- Fixtures ----

    // Collections are filled through the internal attach and detach of ModelCollection until T09.01.02 adds the typed
    // mutation methods of ShapeCollection.
    private static GroupShape Add(ShapeCollection shapes, uint id)
    {
        var group = new GroupShape { Id = id };
        shapes.AttachLast(group);
        return group;
    }

    private static GroupShape Insert(ShapeCollection shapes, int index, uint id)
    {
        var group = new GroupShape { Id = id };
        shapes.AttachAt(index, group);
        return group;
    }

    private static void AssertZIndexes(ShapeCollection shapes, params Shape[] expected)
    {
        CollectionAssert.AreEqual(expected, shapes.ToArray());
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(i, expected[i].ZIndex, "ZIndex of shape " + expected[i].Id);
        }
    }

    // ---- Kinds ----

    [TestMethod]
    public void ShapeKind_HasTheTwentyTwoKindsOfFrShp010InOrderWithStableValues()
    {
        ShapeKind[] expected =
        [
            ShapeKind.AutoShape, ShapeKind.TextBox, ShapeKind.Group, ShapeKind.Connector, ShapeKind.Picture, ShapeKind.Audio,
            ShapeKind.Video, ShapeKind.Table, ShapeKind.Chart, ShapeKind.SmartArt, ShapeKind.OleObject, ShapeKind.LegacyDiagram,
            ShapeKind.SlideZoom, ShapeKind.SectionZoom, ShapeKind.SummaryZoom, ShapeKind.Model3D, ShapeKind.CameraFeed,
            ShapeKind.Ink, ShapeKind.InkActions, ShapeKind.UnknownGraphicFrame, ShapeKind.UnknownContentPart,
            ShapeKind.UnknownShape,
        ];

        Assert.HasCount(22, expected);
        CollectionAssert.AreEqual(expected, Enum.GetValues<ShapeKind>());
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(i, (int)expected[i], expected[i].ToString());
        }
    }

    [TestMethod]
    public void ShapeKind_Names_AreStable()
    {
        string[] expected =
        [
            "AutoShape", "TextBox", "Group", "Connector", "Picture", "Audio", "Video", "Table", "Chart", "SmartArt", "OleObject",
            "LegacyDiagram", "SlideZoom", "SectionZoom", "SummaryZoom", "Model3D", "CameraFeed", "Ink", "InkActions",
            "UnknownGraphicFrame", "UnknownContentPart", "UnknownShape",
        ];

        CollectionAssert.AreEqual(expected, Enum.GetNames<ShapeKind>());
    }

    [TestMethod]
    public void GroupShape_Kind_IsGroup()
    {
        Assert.AreEqual(ShapeKind.Group, new GroupShape().Kind);
    }

    // ---- Hierarchy shape (IR-SHP-001, PSR001) ----

    [TestMethod]
    public void Shape_IsAnAbstractModelNodeMarkedModelHierarchy()
    {
        Type shape = typeof(Shape);

        Assert.IsTrue(shape.IsPublic);
        Assert.IsTrue(shape.IsAbstract);
        Assert.AreEqual(typeof(ModelNode), shape.BaseType);
        Assert.IsTrue(HasModelHierarchyAttribute(shape));
        Assert.AreEqual(
            0,
            shape.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).Count(static c => c.IsPublic || c.IsFamily || c.IsFamilyOrAssembly),
            "Shape must not be derivable outside the document model.");
    }

    [TestMethod]
    public void ShapeSubclasses_AreSealedOrAbstractModelHierarchies_WithoutPublicConstructors()
    {
        Type[] subclasses = [.. typeof(Shape).Assembly.GetTypes().Where(static t => t.IsSubclassOf(typeof(Shape)))];

        Assert.IsNotEmpty(subclasses);
        foreach (Type type in subclasses)
        {
            Assert.IsTrue(type.IsPublic, type.Name);
            // PictureFrame is the one concrete open kind: the chapter 15 media and camera-feed frames derive from it (FR-IMG-001).
            Assert.IsTrue(
                type.IsSealed || (HasModelHierarchyAttribute(type) && (type.IsAbstract || type == typeof(PowerSharp.Pictures.PictureFrame))),
                type.Name + " (PSR001, IR-SHP-001)");
            // ADR-0001 keeps interface-per-class out of the public model; the internal owner contract of text bodies (ITextBodyOwner, FR-TXT-009) is not part of it.
            Assert.AreEqual(0, type.GetInterfaces().Count(static i => i.IsVisible), type.Name + " implements a public interface (ADR-0001).");
            Assert.AreEqual(
                0,
                type.GetConstructors(BindingFlags.Public | BindingFlags.Instance).Length,
                type.Name + " has a public constructor; shapes are created by their collection.");
        }
    }

    [TestMethod]
    public void ShapeTreeAndCollection_AreSealedWithoutPublicConstructors()
    {
        foreach (Type type in new[] { typeof(ShapeTree), typeof(ShapeCollection) })
        {
            Assert.IsTrue(type.IsSealed, type.Name);
            Assert.AreEqual(0, type.GetConstructors(BindingFlags.Public | BindingFlags.Instance).Length, type.Name);
        }

        Assert.AreEqual(typeof(ModelNode), typeof(ShapeTree).BaseType);
        Assert.IsTrue(typeof(IReadOnlyList<Shape>).IsAssignableFrom(typeof(ShapeCollection)), "IR-SHP-002");
    }

    // ---- Detached shapes ----

    [TestMethod]
    public void NewShape_Detached_HasNoParentTreeOrPosition()
    {
        var shape = new GroupShape();

        Assert.AreEqual(0u, shape.Id);
        Assert.IsNull(shape.Parent);
        Assert.IsNull(shape.ParentGroup);
        Assert.IsNull(shape.Tree);
        Assert.AreEqual(-1, shape.ZIndex);
        Assert.IsNull(shape.ParentCollection);
        Assert.IsNull(shape.Presentation);
    }

    [TestMethod]
    public void NewTree_IsEmptyAndOwnsItsCollection()
    {
        var tree = new ShapeTree();

        Assert.IsEmpty(tree.Shapes);
        Assert.AreSame(tree, tree.Shapes.Owner);
        Assert.IsNull(tree.Parent);
    }

    // ---- Parent and tree propagation ----

    [TestMethod]
    public void TopLevelShape_HasTreeAndNoParentGroup()
    {
        var tree = new ShapeTree();

        GroupShape shape = Add(tree.Shapes, 2);

        Assert.AreSame(tree, shape.Parent);
        Assert.AreSame(tree, shape.Tree);
        Assert.IsNull(shape.ParentGroup);
        Assert.AreSame(tree.Shapes, shape.ParentCollection);
        Assert.AreEqual(0, shape.ZIndex);
    }

    [TestMethod]
    public void NestedGroups_ReportParentGroupAndTreeAtEveryLevel()
    {
        var tree = new ShapeTree();
        GroupShape outer = Add(tree.Shapes, 2);
        GroupShape middle = Add(outer.Shapes, 3);
        GroupShape inner = Add(middle.Shapes, 4);

        Assert.IsNull(outer.ParentGroup);
        Assert.AreSame(outer, middle.ParentGroup);
        Assert.AreSame(middle, inner.ParentGroup);
        Assert.AreSame(tree, outer.Tree);
        Assert.AreSame(tree, middle.Tree);
        Assert.AreSame(tree, inner.Tree);
        Assert.AreSame(middle.Shapes, inner.ParentCollection);
    }

    [TestMethod]
    public void GroupBuiltDetached_ThenInserted_PropagatesTreeToItsSubtree()
    {
        var outer = new GroupShape { Id = 2 };
        GroupShape inner = Add(outer.Shapes, 3);
        GroupShape leaf = Add(inner.Shapes, 4);
        Assert.IsNull(leaf.Tree);
        Assert.AreSame(inner, leaf.ParentGroup);

        var tree = new ShapeTree();
        tree.Shapes.AttachLast(outer);

        Assert.AreSame(tree, outer.Tree);
        Assert.AreSame(tree, inner.Tree);
        Assert.AreSame(tree, leaf.Tree);
    }

    [TestMethod]
    public void RemovingAGroup_DetachesItsSubtreeFromTheTree_KeepingParentGroupsAndIds()
    {
        var tree = new ShapeTree();
        GroupShape outer = Add(tree.Shapes, 2);
        GroupShape inner = Add(outer.Shapes, 3);
        GroupShape leaf = Add(inner.Shapes, 4);

        Assert.IsTrue(tree.Shapes.DetachItem(outer));

        Assert.IsNull(outer.Tree);
        Assert.IsNull(outer.Parent);
        Assert.AreEqual(-1, outer.ZIndex);
        Assert.IsNull(inner.Tree);
        Assert.IsNull(leaf.Tree);
        Assert.AreSame(outer, inner.ParentGroup);
        Assert.AreSame(inner, leaf.ParentGroup);
        Assert.AreEqual(0, leaf.ZIndex);
        Assert.AreEqual(2u, outer.Id);
        Assert.AreEqual(4u, leaf.Id);
    }

    [TestMethod]
    public void MovingAShapeBetweenTrees_IsRemovePlusInsert_AndUpdatesTree()
    {
        var first = new ShapeTree();
        var second = new ShapeTree();
        GroupShape group = Add(first.Shapes, 2);
        GroupShape child = Add(group.Shapes, 3);

        first.Shapes.DetachItem(group);
        second.Shapes.AttachLast(group);

        Assert.AreSame(second, group.Tree);
        Assert.AreSame(second, child.Tree);
        Assert.IsEmpty(first.Shapes);
    }

    [TestMethod]
    public void MovingAShapeIntoAGroup_ChangesParentGroupAndZIndex()
    {
        var tree = new ShapeTree();
        GroupShape group = Add(tree.Shapes, 2);
        GroupShape shape = Add(tree.Shapes, 3);
        Add(group.Shapes, 4);

        tree.Shapes.DetachItem(shape);
        group.Shapes.AttachLast(shape);

        Assert.AreSame(group, shape.ParentGroup);
        Assert.AreSame(tree, shape.Tree);
        Assert.AreEqual(1, shape.ZIndex);
        AssertZIndexes(tree.Shapes, group);
    }

    // ---- Ownership invariants (spec 09 section 3.7) ----

    [TestMethod]
    public void InsertingAnAttachedShape_Throws_NamingTheOwner()
    {
        var tree = new ShapeTree();
        GroupShape owner = Add(tree.Shapes, 7);
        GroupShape shape = Add(owner.Shapes, 8);

        InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(() => tree.Shapes.AttachLast(shape));

        StringAssert.Contains(error.Message, "GroupShape 8");
        StringAssert.Contains(error.Message, "owned by GroupShape 7");
        Assert.AreSame(owner, shape.ParentGroup);
        AssertZIndexes(tree.Shapes, owner);
    }

    [TestMethod]
    public void InsertingAGroupIntoItsOwnSubtree_Throws()
    {
        var outer = new GroupShape { Id = 2 };
        GroupShape inner = Add(outer.Shapes, 3);

        Assert.ThrowsExactly<InvalidOperationException>(() => inner.Shapes.AttachLast(outer));
        Assert.ThrowsExactly<InvalidOperationException>(() => outer.Shapes.AttachLast(outer));
        Assert.IsNull(outer.Parent);
    }

    // ---- ZIndex after inserts, removals and moves ----

    [TestMethod]
    public void ZIndex_AfterInserts_IsThePositionWithZeroBackmost()
    {
        var tree = new ShapeTree();
        GroupShape b = Add(tree.Shapes, 2);
        GroupShape d = Add(tree.Shapes, 3);
        AssertZIndexes(tree.Shapes, b, d);

        GroupShape a = Insert(tree.Shapes, 0, 4);
        AssertZIndexes(tree.Shapes, a, b, d);

        GroupShape c = Insert(tree.Shapes, 2, 5);
        AssertZIndexes(tree.Shapes, a, b, c, d);

        GroupShape e = Insert(tree.Shapes, 4, 6);
        AssertZIndexes(tree.Shapes, a, b, c, d, e);
    }

    [TestMethod]
    public void ZIndex_AfterRemovals_ShiftsLaterShapesAndDetachesTheRemovedOne()
    {
        var tree = new ShapeTree();
        GroupShape a = Add(tree.Shapes, 2);
        GroupShape b = Add(tree.Shapes, 3);
        GroupShape c = Add(tree.Shapes, 4);
        GroupShape d = Add(tree.Shapes, 5);

        tree.Shapes.DetachItem(b);
        Assert.AreEqual(-1, b.ZIndex);
        AssertZIndexes(tree.Shapes, a, c, d);

        Shape removed = tree.Shapes.DetachAt(0);
        Assert.AreSame(a, removed);
        Assert.AreEqual(-1, a.ZIndex);
        AssertZIndexes(tree.Shapes, c, d);

        tree.Shapes.DetachAll();
        Assert.AreEqual(-1, c.ZIndex);
        Assert.AreEqual(-1, d.ZIndex);
        Assert.IsNull(d.Tree);
    }

    [TestMethod]
    public void ZIndex_AfterMove_FollowsTheNewOrder()
    {
        var tree = new ShapeTree();
        GroupShape a = Add(tree.Shapes, 2);
        GroupShape b = Add(tree.Shapes, 3);
        GroupShape c = Add(tree.Shapes, 4);

        Assert.IsTrue(tree.Shapes.MoveItem(0, 2));
        AssertZIndexes(tree.Shapes, b, c, a);

        Assert.IsTrue(tree.Shapes.MoveItem(2, 1));
        AssertZIndexes(tree.Shapes, b, a, c);
    }

    [TestMethod]
    public void ZIndex_IsPerParentCollection()
    {
        var tree = new ShapeTree();
        Add(tree.Shapes, 2);
        GroupShape group = Add(tree.Shapes, 3);
        GroupShape first = Add(group.Shapes, 4);
        GroupShape second = Add(group.Shapes, 5);

        Assert.AreEqual(1, group.ZIndex);
        Assert.AreEqual(0, first.ZIndex);
        Assert.AreEqual(1, second.ZIndex);

        group.Shapes.DetachItem(first);
        Assert.AreEqual(0, second.ZIndex);
        Assert.AreEqual(1, group.ZIndex);
    }

    // ---- Identity ----

    [TestMethod]
    public void Id_AssignedByTheModel_IsKeptAcrossRemoval()
    {
        var tree = new ShapeTree();
        GroupShape shape = Add(tree.Shapes, 42);

        tree.Shapes.DetachItem(shape);

        Assert.AreEqual(42u, shape.Id);
        Assert.IsFalse(typeof(Shape).GetProperty(nameof(Shape.Id))!.SetMethod!.IsPublic, "Shape.Id is not settable by callers.");
    }

    [TestMethod]
    public void DiagnosticName_NamesTheKindAndId()
    {
        Assert.AreEqual("GroupShape", new GroupShape().DiagnosticName);
        Assert.AreEqual("GroupShape 12", new GroupShape { Id = 12 }.DiagnosticName);
        Assert.AreEqual("ShapeTree", new ShapeTree().DiagnosticName);
    }

    private static bool HasModelHierarchyAttribute(Type type)
    {
        return type.GetCustomAttributes(inherit: false).Any(static a => a.GetType().Name == "ModelHierarchyAttribute");
    }
}
