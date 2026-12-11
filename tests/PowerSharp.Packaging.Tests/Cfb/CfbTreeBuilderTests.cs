// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Packaging.Tests.Cfb;

/// <summary>
/// The red-black tree that the writer stores for the siblings of a storage: the invariants for 0 to 1,000 siblings, the shape,
/// determinism and the agreement with the directory reader (T06.04.07, FR-PKG-362, FR-PKG-365).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-362")]
public sealed class CfbTreeBuilderTests
{
    private const int None = CfbSiblingTree.None;

    // The invariants of a red-black tree over positions 0..count-1 that is also a search tree over them. Returns the black height.
    private static void AssertValid(CfbSiblingTree tree, int count)
    {
        Assert.AreEqual(count, tree.Count);
        if (count == 0)
        {
            Assert.AreEqual(None, tree.Root);
            Assert.AreEqual(0, tree.Height);
            return;
        }

        Assert.AreEqual(CfbNodeColor.Black, tree.GetColor(tree.Root), "The root is black.");

        bool[] visited = new bool[count];
        var inOrder = new List<int>(count);
        int blackHeight = Check(tree, tree.Root, parentIsRed: false, 0, visited, inOrder, out int height, out int size);

        Assert.IsGreaterThan(0, blackHeight);
        Assert.AreEqual(count, size, "Every node is reachable from the root.");
        Assert.IsTrue(visited.All(static seen => seen));
        CollectionAssert.AreEqual(Enumerable.Range(0, count).ToArray(), inOrder, "The in-order walk is the sorted order.");
        Assert.AreEqual(tree.Height, height);
        Assert.AreEqual((int)Math.Ceiling(Math.Log2(count + 1.0)), height, "The tree is as low as a tree of this size can be.");
    }

    private static int Check(
        CfbSiblingTree tree,
        int node,
        bool parentIsRed,
        int depth,
        bool[] visited,
        List<int> inOrder,
        out int height,
        out int size)
    {
        if (node == None)
        {
            height = 0;
            size = 0;
            return 1;
        }

        Assert.IsGreaterThanOrEqualTo(0, node);
        Assert.IsLessThan(visited.Length, node);
        Assert.IsFalse(visited[node], $"Node {node} is linked twice.");
        visited[node] = true;
        bool red = tree.GetColor(node) == CfbNodeColor.Red;
        Assert.IsFalse(red && parentIsRed, $"Node {node} is red below a red node.");

        int left = Check(tree, tree.GetLeft(node), red, depth + 1, visited, inOrder, out int leftHeight, out int leftSize);
        inOrder.Add(node);
        int right = Check(tree, tree.GetRight(node), red, depth + 1, visited, inOrder, out int rightHeight, out int rightSize);

        Assert.AreEqual(left, right, $"The paths below node {node} have different black heights.");
        Assert.IsLessThanOrEqualTo(1, Math.Abs(leftSize - rightSize), $"The subtrees of node {node} differ in size by more than one.");
        height = 1 + Math.Max(leftHeight, rightHeight);
        size = 1 + leftSize + rightSize;
        return left + (red ? 0 : 1);
    }

    private static void AssertSame(CfbSiblingTree expected, CfbSiblingTree actual)
    {
        Assert.AreEqual(expected.Count, actual.Count);
        Assert.AreEqual(expected.Root, actual.Root);
        Assert.AreEqual(expected.Height, actual.Height);
        for (int i = 0; i < expected.Count; i++)
        {
            Assert.AreEqual(expected.GetLeft(i), actual.GetLeft(i), $"Left of {i}");
            Assert.AreEqual(expected.GetRight(i), actual.GetRight(i), $"Right of {i}");
            Assert.AreEqual(expected.GetColor(i), actual.GetColor(i), $"Color of {i}");
        }
    }

    // ------------------------------------------------------------------ invariants

    [TestMethod]
    public void Build_ZeroToOneThousandSiblings_IsAValidRedBlackSearchTree()
    {
        for (int count = 0; count <= 1000; count++)
        {
            AssertValid(CfbTreeBuilder.Build(count), count);
        }
    }

    [TestMethod]
    [DataRow(1023)]
    [DataRow(1024)]
    [DataRow(4095)]
    [DataRow(4096)]
    [DataRow(100_000)]
    public void Build_LargeStorages_AreValid(int count)
    {
        AssertValid(CfbTreeBuilder.Build(count), count);
    }

    [TestMethod]
    public void Build_PerfectSizes_AreAllBlack()
    {
        foreach (int count in new[] { 1, 3, 7, 15, 31, 63, 127, 255, 511 })
        {
            CfbSiblingTree tree = CfbTreeBuilder.Build(count);

            Assert.IsTrue(Enumerable.Range(0, count).All(i => tree.GetColor(i) == CfbNodeColor.Black), $"count {count}");
        }
    }

    [TestMethod]
    public void Build_OtherSizes_ColorTheLastLevelRed()
    {
        foreach (int count in new[] { 2, 4, 5, 6, 8, 10, 14, 16, 100, 1000 })
        {
            CfbSiblingTree tree = CfbTreeBuilder.Build(count);
            int leaves = Enumerable.Range(0, count).Count(i => tree.GetColor(i) == CfbNodeColor.Red);

            // The last level holds count - (2^h - 1) nodes, h being the number of full levels.
            int full = (1 << (int)Math.Floor(Math.Log2(count + 1.0))) - 1;
            Assert.AreEqual(count - full, leaves, $"count {count}");
        }
    }

    // ------------------------------------------------------------------ shape

    [TestMethod]
    public void Build_SmallTrees_HaveTheDocumentedShape()
    {
        CfbSiblingTree one = CfbTreeBuilder.Build(1);
        Assert.AreEqual(0, one.Root);
        Assert.AreEqual(None, one.GetLeft(0));
        Assert.AreEqual(None, one.GetRight(0));
        Assert.AreEqual(1, one.Height);

        // Two siblings: the upper middle is the root, the smaller name hangs on its left in red.
        CfbSiblingTree two = CfbTreeBuilder.Build(2);
        Assert.AreEqual(1, two.Root);
        Assert.AreEqual(0, two.GetLeft(1));
        Assert.AreEqual(None, two.GetRight(1));
        Assert.AreEqual(CfbNodeColor.Black, two.GetColor(1));
        Assert.AreEqual(CfbNodeColor.Red, two.GetColor(0));

        CfbSiblingTree three = CfbTreeBuilder.Build(3);
        Assert.AreEqual(1, three.Root);
        Assert.AreEqual(0, three.GetLeft(1));
        Assert.AreEqual(2, three.GetRight(1));
        Assert.AreEqual(CfbNodeColor.Black, three.GetColor(0));
        Assert.AreEqual(CfbNodeColor.Black, three.GetColor(2));

        CfbSiblingTree five = CfbTreeBuilder.Build(5);
        Assert.AreEqual(2, five.Root);
        Assert.AreEqual(1, five.GetLeft(2));
        Assert.AreEqual(4, five.GetRight(2));
        Assert.AreEqual(0, five.GetLeft(1));
        Assert.AreEqual(3, five.GetLeft(4));
        Assert.AreEqual(CfbNodeColor.Red, five.GetColor(0));
        Assert.AreEqual(CfbNodeColor.Red, five.GetColor(3));
        Assert.AreEqual(CfbNodeColor.Black, five.GetColor(1));
        Assert.AreEqual(CfbNodeColor.Black, five.GetColor(4));
    }

    [TestMethod]
    public void Build_NegativeCount_IsRejected()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CfbTreeBuilder.Build(-1));
    }

    // ------------------------------------------------------------------ determinism

    [TestMethod]
    public void Build_SameCount_GivesTheSameTree()
    {
        for (int count = 0; count <= 1000; count += 7)
        {
            AssertSame(CfbTreeBuilder.Build(count), CfbTreeBuilder.Build(count));
        }
    }

    [TestMethod]
    public void Build_NamesOverload_GivesTheTreeOfTheirCount()
    {
        string[] names = [.. Enumerable.Range(0, 37).Select(i => "N" + i.ToString("D3", CultureInfo.InvariantCulture))];

        AssertSame(CfbTreeBuilder.Build(names.Length), CfbTreeBuilder.Build(names));
        AssertSame(CfbTreeBuilder.Build(0), CfbTreeBuilder.Build([]));
    }

    [TestMethod]
    public void Build_NamesInCfbOrder_AreAccepted()
    {
        // Shorter names first, then by upper-cased code units: this is not the ordinal order of the strings.
        string[] names = ["Z", "ab", "AC", "bäd", "B\u00c4E", "longer name"];

        Assert.AreEqual(names.Length, CfbTreeBuilder.Build(names).Count);
    }

    [TestMethod]
    public void Build_NamesOutOfOrder_AreRejected()
    {
        _ = Assert.ThrowsExactly<ArgumentException>(() => CfbTreeBuilder.Build(["B", "A"]));
        _ = Assert.ThrowsExactly<ArgumentException>(() => CfbTreeBuilder.Build(["AA", "B"]));
    }

    [TestMethod]
    public void Build_NamesThatDifferOnlyInCase_AreRejectedAsDuplicates()
    {
        _ = Assert.ThrowsExactly<ArgumentException>(() => CfbTreeBuilder.Build(["Data", "DATA"]));
        _ = Assert.ThrowsExactly<ArgumentException>(() => CfbTreeBuilder.Build(["Same", "Same"]));
    }

    // ------------------------------------------------------------------ agreement with the reader

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(5)]
    [DataRow(13)]
    [DataRow(64)]
    [DataRow(200)]
    public void Build_TreeWrittenIntoADirectory_IsReadBackWithItsColorsAndOrder(int count)
    {
        string[] sorted =
        [
            .. Enumerable.Range(0, count)
                .Select(i => "S" + ((i * 7919) % 100_003).ToString("D6", CultureInfo.InvariantCulture))
                .Distinct()
                .Order(CfbNameComparer.Instance),
        ];
        CfbSiblingTree tree = CfbTreeBuilder.Build(sorted);

        // Entries are added in reverse order, so that the file does not get its tree from the order of insertion.
        var builder = new CfbBuilder();
        var specs = new CfbEntrySpec[sorted.Length];
        for (int i = sorted.Length - 1; i >= 0; i--)
        {
            specs[i] = builder.Root.AddStream(sorted[i], [(byte)i]);
        }

        uint Id(int position)
        {
            return position == None ? CfbBuilder.NoStream : (uint)builder.GetDirectoryId(specs[position]);
        }

        builder.Root.ChildId = Id(tree.Root);
        for (int i = 0; i < sorted.Length; i++)
        {
            specs[i].LeftSibling = Id(tree.GetLeft(i));
            specs[i].RightSibling = Id(tree.GetRight(i));
            specs[i].Color = (byte)(tree.GetColor(i) == CfbNodeColor.Red ? CfbColor.Red : CfbColor.Black);
        }

        var sink = new RecordingDiagnosticsSink();
        var diagnostics = new DiagnosticsReporter(sink);
        using var scope = new OperationScope(ResourceLimits.Server, diagnostics);
        var sectors = CfbSectorReader.Open(new MemoryStream(builder.Build()), diagnostics);
        var fat = CfbFat.Read(sectors, diagnostics);
        CfbDirectoryEntry root = CfbDirectoryReader.Read(sectors, fat, scope);

        CollectionAssert.AreEqual(sorted, root.Children.Select(static c => c.Name).ToArray());
        Assert.AreEqual(Id(tree.Root), root.ChildId);
        for (int i = 0; i < sorted.Length; i++)
        {
            CfbDirectoryEntry entry = root.Children[i];
            Assert.AreEqual(Id(tree.GetLeft(i)), entry.LeftSiblingId, sorted[i]);
            Assert.AreEqual(Id(tree.GetRight(i)), entry.RightSiblingId, sorted[i]);
            Assert.AreEqual(tree.GetColor(i), entry.Color, sorted[i]);
        }

        sink.AssertNone();
    }
}
