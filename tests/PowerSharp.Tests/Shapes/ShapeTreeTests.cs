// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Model;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Tests of the shape tree of a page and of its shape collections: ownership, mutation and z-order, paint order, the find
/// methods and shape ID allocation (T09.01.02, IR-SHP-002, FR-SHP-001, FR-SHP-003, FR-SHP-004, FR-SHP-008, FR-SHP-011,
/// FR-SHP-012).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-SHP-002")]
[Requirement("FR-SHP-001")]
[Requirement("FR-SHP-003")]
[Requirement("FR-SHP-004")]
[Requirement("FR-SHP-008")]
[Requirement("FR-SHP-011")]
[Requirement("FR-SHP-012")]
public sealed class ShapeTreeTests
{
    // ---- Fixtures ----

    private static GroupShape NewGroup(string name = "")
    {
        return new GroupShape { Name = name };
    }

    private static GroupShape AddGroup(ShapeCollection shapes, string name = "")
    {
        GroupShape group = NewGroup(name);
        shapes.Add(group);
        return group;
    }

    private static void AssertOrder(ShapeCollection shapes, params Shape[] expected)
    {
        CollectionAssert.AreEqual(expected, shapes.ToArray());
        Assert.HasCount(expected.Length, shapes);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(i, expected[i].ZIndex, "ZIndex of " + expected[i].Name);
            Assert.AreEqual(i, shapes.IndexOf(expected[i]), "IndexOf " + expected[i].Name);
            Assert.AreSame(expected[i], shapes[i]);
        }
    }

    private static (Presentation Presentation, Slide Slide) NewAttachedSlide()
    {
        var presentation = new Presentation();
        var pages = new TestPageCollection<SlideBase>(presentation);
        var slide = new Slide(presentation);
        pages.Add(slide);
        return (presentation, slide);
    }

    // Builds a, g1[b, g2[c, g3[d, e]], f], h: three nested groups.
    private static (ShapeTree Tree, Shape[] PaintOrder) NewNestedTree()
    {
        var tree = new ShapeTree();
        GroupShape a = AddGroup(tree.Shapes, "a");
        GroupShape g1 = AddGroup(tree.Shapes, "g1");
        GroupShape b = AddGroup(g1.Shapes, "b");
        GroupShape g2 = AddGroup(g1.Shapes, "g2");
        GroupShape c = AddGroup(g2.Shapes, "c");
        GroupShape g3 = AddGroup(g2.Shapes, "g3");
        GroupShape d = AddGroup(g3.Shapes, "d");
        GroupShape e = AddGroup(g3.Shapes, "e");
        GroupShape f = AddGroup(g1.Shapes, "f");
        GroupShape h = AddGroup(tree.Shapes, "h");
        return (tree, [a, g1, b, g2, c, g3, d, e, f, h]);
    }

    // ---- Page ownership (FR-SHP-001) ----

    [TestMethod]
    public void EveryPageKind_OwnsOneTree_CreatedWithThePage()
    {
        var presentation = new Presentation();
        SlideBase[] pages =
        [
            new Slide(presentation), new SlideLayout(presentation), new SlideMaster(presentation), new NotesSlide(presentation),
            new NotesMaster(presentation), new HandoutMaster(presentation),
        ];

        var trees = new HashSet<ShapeTree>();
        foreach (SlideBase page in pages)
        {
            ShapeTree tree = page.Shapes;

            Assert.IsNotNull(tree, page.Kind.ToString());
            Assert.AreSame(tree, page.Shapes, "The tree is created once and never replaced.");
            Assert.AreSame(page, tree.Parent, page.Kind.ToString());
            Assert.IsEmpty(tree.Shapes);
            Assert.IsTrue(trees.Add(tree), "Every page owns its own tree.");
        }

        Assert.IsNull(typeof(SlideBase).GetProperty(nameof(SlideBase.Shapes))!.SetMethod, "The tree of a page cannot be replaced.");
    }

    [TestMethod]
    public void PageTree_FollowsThePageIntoThePresentation_WithoutRecordingAChange()
    {
        var presentation = new Presentation();
        var pages = new TestPageCollection<SlideBase>(presentation);
        var slide = new Slide(presentation);
        Assert.IsNull(slide.Shapes.Presentation);

        pages.Add(slide);
        long version = presentation.Version;
        ShapeTree tree = slide.Shapes;

        Assert.AreSame(presentation, tree.Presentation);
        Assert.AreEqual(version, presentation.Version, "Reading the tree records nothing.");
        StringAssert.StartsWith(tree.DiagnosticName, "ShapeTree of Slide");
    }

    // ---- The root of a new tree (FR-SHP-008) ----

    [TestMethod]
    public void NewTree_HasRootIdOne_AnEmptyName_AndAnAllZeroGroupTransform()
    {
        var tree = new ShapeTree();

        Assert.AreEqual(1u, tree.RootId);
        Assert.HasCount(2, tree.RootProperties);

        PreservedPayload nonVisual = tree.RootProperties[0];
        Assert.AreEqual(PreservedFormat.Ooxml, nonVisual.Format);
        Assert.AreEqual(PreservedKind.Element, nonVisual.Kind);
        Assert.AreEqual("nvGrpSpPr", nonVisual.LocalName);
        Assert.AreEqual("http://schemas.openxmlformats.org/presentationml/2006/main", nonVisual.NamespaceUri);
        Assert.AreEqual("<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>", nonVisual.Text);

        PreservedPayload group = tree.RootProperties[1];
        Assert.AreEqual("grpSpPr", group.LocalName);
        Assert.AreEqual(
            "<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>",
            group.Text);
        CollectionAssert.AreEqual(
            new[]
            {
                new PreservedNamespace("p", "http://schemas.openxmlformats.org/presentationml/2006/main"),
                new PreservedNamespace("a", "http://schemas.openxmlformats.org/drawingml/2006/main"),
            },
            group.Namespaces.ToArray());
    }

    [TestMethod]
    public void NewTree_RootIdIsUsed_SoTheFirstShapeGetsTwo()
    {
        var tree = new ShapeTree();

        GroupShape first = AddGroup(tree.Shapes);

        Assert.AreEqual(2u, first.Id);
        Assert.IsNull(tree.FindById(tree.RootId), "The root is not a shape of the tree.");
    }

    // ---- Z-order after each mutation (FR-SHP-003) ----

    [TestMethod]
    public void ZOrder_AfterAddAndInsert_FollowsThePositions()
    {
        var tree = new ShapeTree();
        GroupShape b = AddGroup(tree.Shapes, "b");
        AssertOrder(tree.Shapes, b);

        GroupShape d = AddGroup(tree.Shapes, "d");
        AssertOrder(tree.Shapes, b, d);

        GroupShape a = NewGroup("a");
        tree.Shapes.Insert(0, a);
        AssertOrder(tree.Shapes, a, b, d);

        GroupShape c = NewGroup("c");
        tree.Shapes.Insert(2, c);
        AssertOrder(tree.Shapes, a, b, c, d);

        GroupShape e = NewGroup("e");
        tree.Shapes.Insert(4, e);
        AssertOrder(tree.Shapes, a, b, c, d, e);
    }

    [TestMethod]
    public void ZOrder_AfterRemoveRemoveAtMoveAndClear_FollowsTheCollection()
    {
        var tree = new ShapeTree();
        GroupShape a = AddGroup(tree.Shapes, "a");
        GroupShape b = AddGroup(tree.Shapes, "b");
        GroupShape c = AddGroup(tree.Shapes, "c");
        GroupShape d = AddGroup(tree.Shapes, "d");
        GroupShape e = AddGroup(tree.Shapes, "e");

        Assert.IsTrue(tree.Shapes.Remove(b));
        Assert.AreEqual(-1, b.ZIndex);
        Assert.IsNull(b.Tree);
        AssertOrder(tree.Shapes, a, c, d, e);

        tree.Shapes.RemoveAt(0);
        Assert.AreEqual(-1, a.ZIndex);
        AssertOrder(tree.Shapes, c, d, e);

        tree.Shapes.Move(0, 2);
        AssertOrder(tree.Shapes, d, e, c);

        tree.Shapes.Move(2, 0);
        AssertOrder(tree.Shapes, c, d, e);

        tree.Shapes.Move(1, 1);
        AssertOrder(tree.Shapes, c, d, e);

        tree.Shapes.Clear();
        AssertOrder(tree.Shapes);
        Assert.AreEqual(-1, c.ZIndex);
        Assert.IsNull(e.Parent);
    }

    [TestMethod]
    public void ZOrder_InsideAGroup_IsPerCollection()
    {
        var tree = new ShapeTree();
        GroupShape back = AddGroup(tree.Shapes, "back");
        GroupShape group = AddGroup(tree.Shapes, "group");
        GroupShape x = AddGroup(group.Shapes, "x");
        GroupShape y = AddGroup(group.Shapes, "y");

        group.Shapes.Move(1, 0);

        AssertOrder(group.Shapes, y, x);
        AssertOrder(tree.Shapes, back, group);
    }

    [TestMethod]
    public void Remove_OfAShapeNotInTheCollection_ReturnsFalseAndChangesNothing()
    {
        var tree = new ShapeTree();
        GroupShape group = AddGroup(tree.Shapes, "group");
        GroupShape child = AddGroup(group.Shapes, "child");
        GroupShape detached = NewGroup("detached");

        Assert.IsFalse(tree.Shapes.Remove(child), "A shape of a nested group is not in the root collection.");
        Assert.IsFalse(tree.Shapes.Remove(detached));
        Assert.AreSame(group, child.ParentGroup);
        AssertOrder(tree.Shapes, group);
    }

    [TestMethod]
    public void Mutations_ValidateTheirArguments()
    {
        var tree = new ShapeTree();
        AddGroup(tree.Shapes);

        Assert.AreEqual("shape", Assert.ThrowsExactly<ArgumentNullException>(() => tree.Shapes.Add(null!)).ParamName);
        Assert.AreEqual("shape", Assert.ThrowsExactly<ArgumentNullException>(() => tree.Shapes.Insert(0, null!)).ParamName);
        Assert.AreEqual("shape", Assert.ThrowsExactly<ArgumentNullException>(() => tree.Shapes.Remove(null!)).ParamName);
        Assert.AreEqual("index", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => tree.Shapes.Insert(2, NewGroup())).ParamName);
        Assert.AreEqual("index", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => tree.Shapes.Insert(-1, NewGroup())).ParamName);
        Assert.AreEqual("index", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => tree.Shapes.RemoveAt(1)).ParamName);
        Assert.AreEqual("fromIndex", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => tree.Shapes.Move(1, 0)).ParamName);
        Assert.AreEqual("toIndex", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => tree.Shapes.Move(0, 1)).ParamName);
        Assert.HasCount(1, tree.Shapes);
    }

    // ---- Ownership (spec 09 section 3.7) ----

    [TestMethod]
    public void AddingAnAttachedShape_Throws_NamingTheOwner_AndChangesNothing()
    {
        var first = new ShapeTree();
        var second = new ShapeTree();
        GroupShape owner = AddGroup(first.Shapes, "owner");
        GroupShape shape = AddGroup(owner.Shapes, "shape");
        GroupShape other = AddGroup(second.Shapes, "other");
        uint id = shape.Id;

        InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(() => second.Shapes.Add(shape));

        StringAssert.Contains(error.Message, "owned by GroupShape " + owner.Id);
        Assert.AreSame(owner, shape.ParentGroup);
        Assert.AreSame(first, shape.Tree);
        Assert.AreEqual(id, shape.Id, "A refused insert does not renumber the shape.");
        AssertOrder(second.Shapes, other);

        Assert.ThrowsExactly<InvalidOperationException>(() => owner.Shapes.Insert(0, shape));
        AssertOrder(owner.Shapes, shape);
    }

    [TestMethod]
    public void AddingAGroupIntoItsOwnSubtree_Throws()
    {
        var tree = new ShapeTree();
        GroupShape outer = AddGroup(tree.Shapes, "outer");
        GroupShape inner = AddGroup(outer.Shapes, "inner");
        tree.Shapes.Remove(outer);

        Assert.ThrowsExactly<InvalidOperationException>(() => inner.Shapes.Add(outer));
        Assert.ThrowsExactly<InvalidOperationException>(() => outer.Shapes.Add(outer));
        Assert.IsNull(outer.Parent);
    }

    // ---- Paint order (FR-SHP-004) ----

    [TestMethod]
    public void Descendants_WithThreeNestedGroups_YieldsPaintOrder()
    {
        (ShapeTree tree, Shape[] paintOrder) = NewNestedTree();

        string[] names = ["a", "g1", "b", "g2", "c", "g3", "d", "e", "f", "h"];

        CollectionAssert.AreEqual(paintOrder, tree.Descendants().ToArray());
        CollectionAssert.AreEqual(names, tree.Descendants().Select(static s => s.Name).ToArray());
    }

    [TestMethod]
    public void Descendants_FollowsZOrderChanges()
    {
        (ShapeTree tree, Shape[] paintOrder) = NewNestedTree();
        var g1 = (GroupShape)paintOrder[1];

        string[] names = ["g1", "g2", "c", "g3", "d", "e", "f", "b", "h", "a"];

        g1.Shapes.Move(0, 2);
        tree.Shapes.Move(0, 2);

        CollectionAssert.AreEqual(names, tree.Descendants().Select(static s => s.Name).ToArray());
    }

    [TestMethod]
    public void Descendants_OfAnEmptyTree_IsEmpty_AndChangingTheTreeWhileEnumeratingThrows()
    {
        var tree = new ShapeTree();
        Assert.IsFalse(tree.Descendants().Any());

        (ShapeTree nested, Shape[] paintOrder) = NewNestedTree();
        var g2 = (GroupShape)paintOrder[3];
        Shape g3 = paintOrder[5];

        Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            foreach (Shape shape in nested.Descendants())
            {
                if (ReferenceEquals(shape, g3))
                {
                    g2.Shapes.RemoveAt(0);
                }
            }
        });
    }

    // ---- Find methods (FR-SHP-011) ----

    [TestMethod]
    public void FindById_SearchesNestedGroups()
    {
        (ShapeTree tree, Shape[] paintOrder) = NewNestedTree();

        foreach (Shape shape in paintOrder)
        {
            Assert.AreSame(shape, tree.FindById(shape.Id), shape.Name);
        }

        Assert.IsNull(tree.FindById(0));
        Assert.IsNull(tree.FindById(1), "The root ID names no shape.");
        Assert.IsNull(tree.FindById(999));
    }

    [TestMethod]
    public void FindById_AfterRemoval_DoesNotFindTheRemovedSubtree()
    {
        (ShapeTree tree, Shape[] paintOrder) = NewNestedTree();
        var g2 = (GroupShape)paintOrder[3];
        Shape d = paintOrder[6];

        g2.ParentGroup!.Shapes.Remove(g2);

        Assert.IsNull(tree.FindById(g2.Id));
        Assert.IsNull(tree.FindById(d.Id));
        Assert.AreSame(paintOrder[8], tree.FindById(paintOrder[8].Id));
    }

    [TestMethod]
    public void FindByName_ReturnsEveryMatchAtAnyDepthInPaintOrder()
    {
        var tree = new ShapeTree();
        GroupShape first = AddGroup(tree.Shapes, "Box");
        GroupShape group = AddGroup(tree.Shapes, "Group");
        GroupShape inner = AddGroup(group.Shapes, "Inner");
        GroupShape nested = AddGroup(inner.Shapes, "Box");
        GroupShape last = AddGroup(tree.Shapes, "Box");
        GroupShape unnamed = AddGroup(tree.Shapes);

        CollectionAssert.AreEqual(new Shape[] { first, nested, last }, tree.FindByName("Box").ToArray());
        CollectionAssert.AreEqual(new Shape[] { unnamed }, tree.FindByName(string.Empty).ToArray());
        Assert.IsEmpty(tree.FindByName("box"), "Names compare ordinally.");
        Assert.IsEmpty(tree.FindByName("Missing"));
        Assert.AreEqual("name", Assert.ThrowsExactly<ArgumentNullException>(() => tree.FindByName(null!)).ParamName);
    }

    [TestMethod]
    public void FindByAltText_ReturnsTheFirstMatchAtAnyDepthInPaintOrder()
    {
        var tree = new ShapeTree();
        GroupShape group = AddGroup(tree.Shapes, "Group");
        GroupShape inner = AddGroup(group.Shapes, "Inner");
        inner.AltText = "Logo";
        GroupShape later = AddGroup(tree.Shapes, "Later");
        later.AltText = "Logo";
        GroupShape empty = AddGroup(tree.Shapes, "Empty");
        empty.AltText = string.Empty;

        Assert.AreSame(inner, tree.FindByAltText("Logo"));
        Assert.AreSame(empty, tree.FindByAltText(string.Empty), "An empty text is declared and distinct from none.");
        Assert.IsNull(tree.FindByAltText("logo"), "Alternative text compares ordinally.");
        Assert.IsNull(tree.FindByAltText("Missing"));
        Assert.AreEqual("altText", Assert.ThrowsExactly<ArgumentNullException>(() => tree.FindByAltText(null!)).ParamName);
    }

    // ---- ID allocation (FR-SHP-012, IR-ARC-011) ----

    [TestMethod]
    public void NewShapes_GetIncreasingIds_ThatAreNeverReused()
    {
        var tree = new ShapeTree();
        GroupShape a = AddGroup(tree.Shapes);
        GroupShape b = AddGroup(tree.Shapes);
        Assert.AreEqual(2u, a.Id);
        Assert.AreEqual(3u, b.Id);

        tree.Shapes.Remove(b);
        GroupShape c = AddGroup(tree.Shapes);

        Assert.AreEqual(3u, b.Id, "A removed shape keeps its ID.");
        Assert.AreEqual(4u, c.Id, "The ID of a removed shape is not reused.");
    }

    [TestMethod]
    public void ADetachedGroup_GetsIdsForItsSubtreeInPaintOrderWhenInserted()
    {
        var tree = new ShapeTree();
        AddGroup(tree.Shapes);
        GroupShape outer = NewGroup("outer");
        GroupShape first = AddGroup(outer.Shapes, "first");
        GroupShape inner = AddGroup(first.Shapes, "inner");
        GroupShape second = AddGroup(outer.Shapes, "second");
        Assert.AreEqual(0u, inner.Id, "A shape outside any tree has no ID.");

        tree.Shapes.Add(outer);

        Assert.AreEqual(3u, outer.Id);
        Assert.AreEqual(4u, first.Id);
        Assert.AreEqual(5u, inner.Id);
        Assert.AreEqual(6u, second.Id);
    }

    [TestMethod]
    public void AShapeInsertedIntoAGroupOfTheTree_GetsAnIdAtOnce()
    {
        var tree = new ShapeTree();
        GroupShape group = AddGroup(tree.Shapes);

        GroupShape child = AddGroup(group.Shapes);

        Assert.AreEqual(3u, child.Id);
        Assert.AreSame(child, tree.FindById(3));
    }

    [TestMethod]
    public void MovingAShapeInsideOneTree_KeepsTheIdsOfItsSubtree()
    {
        var tree = new ShapeTree();
        GroupShape group = AddGroup(tree.Shapes, "group");
        GroupShape moved = AddGroup(group.Shapes, "moved");
        GroupShape child = AddGroup(moved.Shapes, "child");
        AddGroup(group.Shapes, "keeper");
        (uint movedId, uint childId) = (moved.Id, child.Id);

        group.Shapes.Remove(moved);
        tree.Shapes.Insert(0, moved);

        Assert.AreEqual(movedId, moved.Id);
        Assert.AreEqual(childId, child.Id);
        Assert.IsNull(moved.ParentGroup);
        Assert.AreEqual(0, moved.ZIndex);

        tree.Shapes.Remove(moved);
        GroupShape detachedGroup = NewGroup("detached");
        detachedGroup.Shapes.Add(moved);
        tree.Shapes.Add(detachedGroup);

        Assert.AreEqual(movedId, moved.Id, "Passing through a detached group does not change the ID either.");
        Assert.AreEqual(childId, child.Id);
    }

    [TestMethod]
    public void MovingAShapeToAnotherTree_AllocatesNewIdsFromThatTree()
    {
        var source = new ShapeTree();
        var target = new ShapeTree();
        GroupShape moved = AddGroup(source.Shapes, "moved");
        GroupShape child = AddGroup(moved.Shapes, "child");
        AddGroup(target.Shapes);
        AddGroup(target.Shapes);
        AddGroup(target.Shapes);
        Assert.AreEqual(2u, moved.Id);
        Assert.AreEqual(3u, child.Id);

        source.Shapes.Remove(moved);
        target.Shapes.Add(moved);

        Assert.AreEqual(5u, moved.Id, "The ID comes from the target tree, above its largest ID.");
        Assert.AreEqual(6u, child.Id);
        Assert.AreSame(moved, target.FindById(5));
        Assert.IsNull(source.FindById(2));

        target.Shapes.Remove(moved);
        source.Shapes.Add(moved);

        Assert.AreEqual(4u, moved.Id, "Back in the source tree the shape gets a new ID; its old ones are never reused.");
        Assert.AreEqual(5u, child.Id);
    }

    [TestMethod]
    public void ShapesWithIdsFromAFile_KeepThem_UnlessTheTreeAlreadyUsedThem()
    {
        var tree = new ShapeTree();
        var read = new GroupShape { Id = 10 };
        var duplicate = new GroupShape { Id = 10 };
        var root = new GroupShape { Id = 1 };

        tree.Shapes.Add(read);
        tree.Shapes.Add(duplicate);
        tree.Shapes.Add(root);
        GroupShape added = AddGroup(tree.Shapes);

        Assert.AreEqual(10u, read.Id);
        Assert.AreEqual(11u, duplicate.Id, "An ID the tree already used is replaced by a new one.");
        Assert.AreEqual(12u, root.Id, "The root ID is used.");
        Assert.AreEqual(13u, added.Id);
    }

    // ---- Versioning (FR-SHP-256) ----

    [TestMethod]
    public void EveryMutation_IncrementsTheVersionOnce_AndNoOpsRecordNothing()
    {
        (Presentation presentation, Slide slide) = NewAttachedSlide();
        ShapeCollection shapes = slide.Shapes.Shapes;
        GroupShape group = NewGroup("group");
        AddGroup(group.Shapes, "child");
        GroupShape other = NewGroup("other");

        AssertOneChange(presentation, () => shapes.Add(group));
        AssertOneChange(presentation, () => shapes.Insert(0, other));
        AssertOneChange(presentation, () => shapes.Move(0, 1));
        AssertOneChange(presentation, () => shapes.Remove(other));
        AssertOneChange(presentation, () => shapes.Add(other));
        AssertOneChange(presentation, () => shapes.RemoveAt(1));
        AssertOneChange(presentation, () => group.Shapes.Add(NewGroup()));
        AssertOneChange(presentation, () => shapes.Clear());

        long version = presentation.Version;
        shapes.Clear();
        Assert.IsFalse(shapes.Remove(other));
        shapes.Add(other);
        version++;
        shapes.Move(0, 0);
        Assert.AreEqual(version, presentation.Version, "Clearing an empty collection, removing a missing shape and a move in place record nothing.");
    }

    private static void AssertOneChange(Presentation presentation, Action mutation)
    {
        long before = presentation.Version;
        mutation();
        Assert.AreEqual(before + 1, presentation.Version);
    }
}
