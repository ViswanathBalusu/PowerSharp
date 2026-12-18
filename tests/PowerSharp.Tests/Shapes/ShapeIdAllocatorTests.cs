// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Tests of the per-tree shape ID allocator and of how a shape tree uses it: reservation of IDs read from a file, increasing
/// allocation above the tree's maximum, the ID 0, the upper bound of 2,147,483,647 and no reuse after deletion (T09.07.01,
/// FR-SHP-274, FR-SHP-275, IR-ARC-011).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-274")]
[Requirement("FR-SHP-275")]
[Requirement("IR-ARC-011")]
public sealed class ShapeIdAllocatorTests
{
    private const uint MaxId = 2147483647;

    private static GroupShape AddGroup(ShapeCollection shapes)
    {
        var group = new GroupShape();
        shapes.Add(group);
        return group;
    }

    // ---- Allocation ----

    [TestMethod]
    public void Allocate_OnAnEmptyAllocator_StartsAtOneAndIncreasesByOne()
    {
        var allocator = new ShapeIdAllocator();

        Assert.AreEqual(1u, allocator.Allocate());
        Assert.AreEqual(2u, allocator.Allocate());
        Assert.AreEqual(3u, allocator.Allocate());
        Assert.AreEqual(3, allocator.Count);
        Assert.AreEqual(3u, allocator.Highest);
    }

    [TestMethod]
    public void Allocate_NeverReturnsZero()
    {
        var allocator = new ShapeIdAllocator();

        for (int i = 0; i < 1000; i++)
        {
            Assert.AreNotEqual(0u, allocator.Allocate());
        }
    }

    // ---- Reservation ----

    [TestMethod]
    public void TryReserve_IdsReadFromAFile_AreUsedAndAllocationContinuesAboveTheLargest()
    {
        var allocator = new ShapeIdAllocator();

        Assert.IsTrue(allocator.TryReserve(7));
        Assert.IsTrue(allocator.TryReserve(3));
        Assert.IsTrue(allocator.TryReserve(500));

        Assert.IsTrue(allocator.IsUsed(3));
        Assert.IsTrue(allocator.IsUsed(7));
        Assert.IsTrue(allocator.IsUsed(500));
        Assert.IsFalse(allocator.IsUsed(4));
        Assert.AreEqual(500u, allocator.Highest);
        Assert.AreEqual(501u, allocator.Allocate());
        Assert.AreEqual(502u, allocator.Allocate());
        Assert.AreEqual(5, allocator.Count);
    }

    [TestMethod]
    public void TryReserve_InAnyOrder_GivesTheSameNextId()
    {
        var ascending = new ShapeIdAllocator();
        var descending = new ShapeIdAllocator();
        foreach (uint id in new uint[] { 3, 40, 200 })
        {
            Assert.IsTrue(ascending.TryReserve(id));
        }

        foreach (uint id in new uint[] { 200, 40, 3 })
        {
            Assert.IsTrue(descending.TryReserve(id));
        }

        Assert.AreEqual(201u, ascending.Allocate());
        Assert.AreEqual(201u, descending.Allocate());
    }

    [TestMethod]
    public void TryReserve_AnIdThatIsAlreadyUsed_IsRefused()
    {
        var allocator = new ShapeIdAllocator();
        Assert.IsTrue(allocator.TryReserve(10));
        uint allocated = allocator.Allocate();

        Assert.IsFalse(allocator.TryReserve(10), "A read ID that was read before is a duplicate.");
        Assert.IsFalse(allocator.TryReserve(allocated), "An ID the allocator handed out is used.");
        Assert.AreEqual(2, allocator.Count);
    }

    [TestMethod]
    public void TryReserve_AnIdOfTheTreeBelowTheMaximum_IsStillHonoured()
    {
        var allocator = new ShapeIdAllocator();
        Assert.IsTrue(allocator.TryReserve(100));

        Assert.IsTrue(allocator.TryReserve(5), "A file may list IDs in any order.");
        Assert.AreEqual(101u, allocator.Allocate());
    }

    // ---- The ID 0 (FR-SHP-275) ----

    [TestMethod]
    public void TryReserve_ZeroFromAFile_IsPreservedOnceAndNeverAllocated()
    {
        var allocator = new ShapeIdAllocator();

        Assert.IsFalse(allocator.IsUsed(0));
        Assert.IsTrue(allocator.TryReserve(0), "ID 0 read from a file is preserved.");
        Assert.IsTrue(allocator.IsUsed(0));
        Assert.IsFalse(allocator.TryReserve(0), "A second 0 is a duplicate.");
        Assert.AreEqual(1, allocator.Count);
        Assert.IsNull(allocator.Highest, "The ID 0 does not move the point from which IDs are allocated.");

        Assert.AreEqual(1u, allocator.Allocate());
        Assert.AreEqual(2u, allocator.Allocate());
    }

    // ---- Upper bound (FR-SHP-274, SR-SHP-081) ----

    [TestMethod]
    public void TryReserve_TheLargestAllocatableId_IsAcceptedAndBecomesTheMaximum()
    {
        var allocator = new ShapeIdAllocator();

        Assert.IsTrue(allocator.TryReserve(MaxId));

        Assert.IsTrue(allocator.IsUsed(MaxId));
        Assert.AreEqual(MaxId, allocator.Highest);
    }

    [TestMethod]
    public void Allocate_WhenTheMaximumIsUsed_TakesTheLowestUnusedIdAndNeverExceedsTheBound()
    {
        var allocator = new ShapeIdAllocator();
        Assert.IsTrue(allocator.TryReserve(1));
        Assert.IsTrue(allocator.TryReserve(2));
        Assert.IsTrue(allocator.TryReserve(4));
        Assert.IsTrue(allocator.TryReserve(MaxId));

        Assert.AreEqual(3u, allocator.Allocate());
        Assert.AreEqual(5u, allocator.Allocate());
        Assert.AreEqual(6u, allocator.Allocate());
        Assert.AreEqual(MaxId, allocator.Highest);
        Assert.IsFalse(allocator.IsUsed(7));
    }

    [TestMethod]
    public void TryReserve_IdsAboveTheBound_ArePreservedButDoNotMoveAllocation()
    {
        var allocator = new ShapeIdAllocator();

        Assert.IsTrue(allocator.TryReserve(3000000000));
        Assert.IsTrue(allocator.TryReserve(uint.MaxValue));
        Assert.IsTrue(allocator.TryReserve(MaxId + 1));
        Assert.IsFalse(allocator.TryReserve(3000000000), "A duplicate above the bound is a duplicate.");

        Assert.IsTrue(allocator.IsUsed(3000000000));
        Assert.IsTrue(allocator.IsUsed(uint.MaxValue));
        Assert.IsTrue(allocator.IsUsed(MaxId + 1));
        Assert.IsNull(allocator.Highest);
        Assert.AreEqual(3, allocator.Count);
        Assert.AreEqual(1u, allocator.Allocate(), "New IDs stay inside 1 to 2,147,483,647.");
        Assert.AreEqual(2u, allocator.Allocate());
    }

    // ---- Trees ----

    [TestMethod]
    public void ATree_NeverReusesTheIdOfARemovedShape()
    {
        var tree = new ShapeTree();
        GroupShape a = AddGroup(tree.Shapes);
        GroupShape b = AddGroup(tree.Shapes);
        Assert.AreEqual(2u, a.Id);
        Assert.AreEqual(3u, b.Id);

        tree.Shapes.Remove(b);
        tree.Shapes.Remove(a);
        GroupShape c = AddGroup(tree.Shapes);
        tree.Shapes.Clear();
        GroupShape d = AddGroup(tree.Shapes);

        Assert.AreEqual(4u, c.Id);
        Assert.AreEqual(5u, d.Id);
    }

    [TestMethod]
    public void ATree_ReservesTheIdsOfShapesReadFromAFile_AndAllocatesAboveTheirMaximum()
    {
        var tree = new ShapeTree();
        tree.Shapes.Add(new GroupShape { Id = 40 });
        tree.Shapes.Add(new GroupShape { Id = 12 });

        GroupShape added = AddGroup(tree.Shapes);

        Assert.AreEqual(41u, added.Id);
        Assert.AreEqual(12u, tree.Shapes[1].Id);
    }

    [TestMethod]
    public void ATree_WithAShapeOfTheMaximumId_AllocatesTheLowestUnusedAfterItWasRemoved()
    {
        var tree = new ShapeTree();
        var read = new GroupShape { Id = MaxId };
        tree.Shapes.Add(read);
        Assert.AreEqual(MaxId, read.Id);

        tree.Shapes.Remove(read);
        GroupShape first = AddGroup(tree.Shapes);
        GroupShape second = AddGroup(tree.Shapes);

        Assert.AreEqual(2u, first.Id, "The root has ID 1; the ID of the removed shape is not reused.");
        Assert.AreEqual(3u, second.Id);
    }

    [TestMethod]
    public void ATree_KeepsAShapeIdAboveTheBoundThatAFileDeclared()
    {
        var tree = new ShapeTree();
        var read = new GroupShape { Id = 3000000000 };
        tree.Shapes.Add(read);

        GroupShape added = AddGroup(tree.Shapes);

        Assert.AreEqual(3000000000u, read.Id);
        Assert.AreSame(read, tree.FindById(3000000000));
        Assert.AreEqual(2u, added.Id);
    }

    [TestMethod]
    public void ATree_GivesADuplicateOfTheRootIdANewId()
    {
        var tree = new ShapeTree();
        var clash = new GroupShape { Id = tree.RootId };

        tree.Shapes.Add(clash);

        Assert.AreNotEqual(tree.RootId, clash.Id);
        Assert.AreEqual(2u, clash.Id);
    }

    [TestMethod]
    public void ARootIdOfZeroFromAFile_IsPreserved_AndTheFirstShapeStillGetsOne()
    {
        var tree = new ShapeTree();
        var properties = PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.BeforeChild(0),
            "http://schemas.openxmlformats.org/presentationml/2006/main",
            "nvGrpSpPr",
            "<p:nvGrpSpPr><p:cNvPr id=\"0\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>",
            prefix: "p",
            namespaces: [new PreservedNamespace("p", "http://schemas.openxmlformats.org/presentationml/2006/main")]);

        tree.SetRootNonVisualPropertiesFromFile(properties, 0);
        GroupShape first = AddGroup(tree.Shapes);

        Assert.AreEqual(0u, tree.RootId);
        Assert.AreEqual(1u, first.Id);
        Assert.IsNull(tree.FindById(0), "No shape has the root's ID.");
    }
}
