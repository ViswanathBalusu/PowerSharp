// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Writer;

/// <summary>
/// Tests of number-tree and name-tree writing (T27.01.06): splitting into nodes of at most 64 entries at 64 and 65 entries and at larger
/// sizes, <c>/Limits</c>, key order and numbering. Expected objects are written by hand from ISO 32000-2 sections 7.9.6 and 7.9.7 and spec
/// 27 FR-PDF-044.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class NumberTreeTests
{
    private static void WriteReferenceValue(PdfValueWriter writer, int objectNumber)
    {
        writer.WriteReference(objectNumber);
    }

    private static List<KeyValuePair<int, int>> NumberEntries(int count, int step = 1)
    {
        List<KeyValuePair<int, int>> entries = [];
        for (int index = 0; index < count; index++)
        {
            entries.Add(new KeyValuePair<int, int>(index * step, 1000 + index));
        }

        return entries;
    }

    private static List<KeyValuePair<string, int>> NameEntries(int count)
    {
        List<KeyValuePair<string, int>> entries = [];
        for (int index = 0; index < count; index++)
        {
            entries.Add(new KeyValuePair<string, int>("k" + index.ToString("000", CultureInfo.InvariantCulture), 1000 + index));
        }

        return entries;
    }

    private static (WrittenObjects Objects, int Root) WriteNumbers(IReadOnlyList<KeyValuePair<int, int>> entries)
    {
        int root = 0;
        var written = WrittenObjects.Capture(objects => root = NumberTreeWriter.WriteNumberTree(objects, entries, WriteReferenceValue));
        return (written, root);
    }

    private static (WrittenObjects Objects, int Root) WriteNames(IReadOnlyList<KeyValuePair<string, int>> entries)
    {
        int root = 0;
        var written = WrittenObjects.Capture(objects => root = NumberTreeWriter.WriteNameTree(objects, entries, WriteReferenceValue));
        return (written, root);
    }

    // The /Nums pairs of a leaf as (key, value object number).
    private static List<(int Key, int Value)> Pairs(string body)
    {
        Match array = Regex.Match(body, @"/Nums\[([^\]]*)\]");
        List<(int, int)> pairs = [];
        foreach (Match pair in Regex.Matches(array.Groups[1].Value, @"(-?\d+) (\d+) 0 R"))
        {
            pairs.Add((int.Parse(pair.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(pair.Groups[2].Value, CultureInfo.InvariantCulture)));
        }

        return pairs;
    }

    private static (int First, int Last)? Limits(string body)
    {
        Match limits = Regex.Match(body, @"/Limits\[(-?\d+) (-?\d+)\]");
        return limits.Success
            ? (int.Parse(limits.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(limits.Groups[2].Value, CultureInfo.InvariantCulture))
            : null;
    }

    // Walks a number tree from its root: checks sizes, limits and depth, and returns the keys in tree order and the node count.
    private static (List<int> Keys, int Nodes, HashSet<int> LeafDepths) WalkNumbers(WrittenObjects written, int root)
    {
        List<int> keys = [];
        HashSet<int> leafDepths = [];
        int nodes = 0;
        Visit(root, 0, isRoot: true);
        return (keys, nodes, leafDepths);

        (int First, int Last) Visit(int number, int depth, bool isRoot)
        {
            nodes++;
            string body = written[number];
            Assert.AreEqual(isRoot, Limits(body) is null, "Only the root has no /Limits (node " + number + ").");
            (int First, int Last) range;
            if (body.Contains("/Kids", StringComparison.Ordinal))
            {
                List<int> kids = WrittenObjects.ReferencesAfter(body, "Kids");
                Assert.IsInRange(1, 64, kids.Count);
                Assert.IsFalse(body.Contains("/Nums", StringComparison.Ordinal));
                (int, int)[] ranges = [.. kids.Select(kid => Visit(kid, depth + 1, isRoot: false))];
                range = (ranges[0].Item1, ranges[^1].Item2);
            }
            else
            {
                List<(int Key, int Value)> pairs = Pairs(body);
                Assert.IsInRange(1, 64, pairs.Count);
                keys.AddRange(pairs.Select(pair => pair.Key));
                leafDepths.Add(depth);
                range = (pairs[0].Key, pairs[^1].Key);
            }

            if (!isRoot)
            {
                (int, int)? expected = range;
                Assert.AreEqual(expected, Limits(body), "Limits of node " + number);
            }

            return range;
        }
    }

    // Number trees --------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-044")]
    public void WriteNumberTree_ForOneEntry_WritesARootLeafWithoutLimits()
    {
        (WrittenObjects written, int root) = WriteNumbers([new KeyValuePair<int, int>(0, 50)]);

        Assert.AreEqual(3, root);
        Assert.AreEqual(1, written.Count);
        Assert.AreEqual("<</Nums[0 50 0 R]>>", written[3]);
    }

    [TestMethod]
    [Requirement("FR-PDF-044")]
    public void WriteNumberTree_ForSixtyFourEntries_WritesASingleNodeOfSixtyFourPairs()
    {
        (WrittenObjects written, int root) = WriteNumbers(NumberEntries(64));

        Assert.AreEqual(1, written.Count);
        List<(int Key, int Value)> pairs = Pairs(written[root]);
        Assert.AreEqual(64, pairs.Count);
        Assert.IsFalse(written[root].Contains("/Limits", StringComparison.Ordinal));
        Assert.IsFalse(written[root].Contains("/Kids", StringComparison.Ordinal));
        Assert.IsTrue(pairs.Select((pair, index) => pair == (index, 1000 + index)).All(equal => equal));
    }

    [TestMethod]
    [Requirement("FR-PDF-044")]
    public void WriteNumberTree_ForSixtyFiveEntries_SplitsIntoTwoLeavesUnderARoot()
    {
        (WrittenObjects written, int root) = WriteNumbers(NumberEntries(65));

        Assert.AreEqual(3, written.Count);
        Assert.AreEqual("<</Kids[4 0 R 5 0 R]>>", written[root]);
        Assert.AreEqual(64, Pairs(written[4]).Count);
        (int, int)? expectedLimits = (0, 63);
        Assert.AreEqual(expectedLimits, Limits(written[4]));
        Assert.AreEqual("<</Limits[64 64]/Nums[64 1064 0 R]>>", written[5]);
    }

    [TestMethod]
    [Requirement("FR-PDF-044")]
    public void WriteNumberTree_ForFiveThousandEntries_KeepsEveryNodeWithinSixtyFourAndAllLeavesAtOneDepth()
    {
        List<KeyValuePair<int, int>> entries = NumberEntries(5000, step: 7);
        (WrittenObjects written, int root) = WriteNumbers(entries);

        (List<int> keys, int nodes, HashSet<int> leafDepths) = WalkNumbers(written, root);

        CollectionAssert.AreEqual(entries.Select(entry => entry.Key).ToList(), keys);
        Assert.AreEqual(79 + 2 + 1, nodes);
        Assert.AreEqual(nodes, written.Count);
        int[] expectedDepths = [2];
        CollectionAssert.AreEqual(expectedDepths, leafDepths.ToArray());
    }

    [TestMethod]
    [Requirement("FR-PDF-044")]
    [Requirement("FR-PDF-022")]
    public void WriteNumberTree_AllocatesTheRootFirstAndThenTheLevelsTopDown()
    {
        (WrittenObjects written, int root) = WriteNumbers(NumberEntries(130));

        // 130 entries: 3 leaves under the root. The root is 3 and written first; its kids are allocated while it is written.
        Assert.AreEqual(3, root);
        int[] expectedOrder = [3, 4, 5, 6];
        CollectionAssert.AreEqual(expectedOrder, written.Order.ToList());
        int[] expectedKids = [4, 5, 6];
        CollectionAssert.AreEqual(expectedKids, WrittenObjects.ReferencesAfter(written[3], "Kids"));
    }

    [TestMethod]
    [Requirement("FR-PDF-044")]
    public void WriteNumberTree_ForUnsortedKeys_WritesThemAscending()
    {
        (WrittenObjects written, int root) = WriteNumbers([new(30, 3), new(-5, 1), new(10, 2)]);

        Assert.AreEqual("<</Nums[-5 1 0 R 10 2 0 R 30 3 0 R]>>", written[root]);
    }

    [TestMethod]
    [Requirement("FR-PDF-044")]
    public void WriteNumberTree_WithInvalidInput_Throws()
    {
        using CountingOutput output = new(new MemoryStream());
        PdfObjectWriter objects = new(output);
        List<KeyValuePair<int, int>> duplicates = [new(1, 5), new(1, 6)];
        List<KeyValuePair<int, int>> none = [];

        Action duplicate = () => _ = NumberTreeWriter.WriteNumberTree(objects, duplicates, WriteReferenceValue);
        Action empty = () => _ = NumberTreeWriter.WriteNumberTree(objects, none, WriteReferenceValue);
        Action nullEntries = () => _ = NumberTreeWriter.WriteNumberTree<int>(objects, null!, WriteReferenceValue);
        Action nullWriter = () => _ = NumberTreeWriter.WriteNumberTree(objects, duplicates, null!);
        Assert.ThrowsExactly<ArgumentException>(duplicate);
        Assert.ThrowsExactly<ArgumentException>(empty);
        Assert.ThrowsExactly<ArgumentNullException>(nullEntries);
        Assert.ThrowsExactly<ArgumentNullException>(nullWriter);
        Assert.AreEqual(3, objects.ObjectCount, "A rejected tree allocates nothing.");
    }

    // Name trees ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-044")]
    public void WriteNameTree_ForSixtyFourEntries_WritesASingleNamesNode()
    {
        (WrittenObjects written, int root) = WriteNames(NameEntries(64));

        Assert.AreEqual(1, written.Count);
        Assert.StartsWith("<</Names[(k000)1000 0 R(k001)1001 0 R", written[root]);
        Assert.EndsWith("(k063)1063 0 R]>>", written[root]);
        Assert.DoesNotContain("/Limits", written[root]);
    }

    [TestMethod]
    [Requirement("FR-PDF-044")]
    public void WriteNameTree_ForSixtyFiveEntries_SplitsWithStringLimits()
    {
        (WrittenObjects written, int root) = WriteNames(NameEntries(65));

        Assert.AreEqual("<</Kids[4 0 R 5 0 R]>>", written[root]);
        Assert.StartsWith("<</Limits[(k000)(k063)]/Names[(k000)1000 0 R", written[4]);
        Assert.AreEqual("<</Limits[(k064)(k064)]/Names[(k064)1064 0 R]>>", written[5]);
    }

    [TestMethod]
    [Requirement("FR-PDF-044")]
    public void WriteNameTree_ForUnsortedKeys_SortsByTheBytesAsWritten()
    {
        // "z" is 0x7A; a non-ASCII key is written as UTF-16BE with a byte-order mark, so it starts with 0xFE and sorts after every ASCII key.
        (WrittenObjects written, int root) = WriteNames([new("z", 12), new("é", 13), new("a", 11), new("B", 10)]);

        Assert.AreEqual("<</Names[(B)10 0 R(a)11 0 R(z)12 0 R(\\376\\377\\000\\351)13 0 R]>>", written[root]);
    }

    [TestMethod]
    [Requirement("FR-PDF-044")]
    public void WriteNameTree_WithInvalidInput_Throws()
    {
        using CountingOutput output = new(new MemoryStream());
        PdfObjectWriter objects = new(output);
        List<KeyValuePair<string, int>> duplicates = [new("a", 1), new("a", 2)];
        List<KeyValuePair<string, int>> none = [];
        List<KeyValuePair<string, int>> nullKey = [new(null!, 1)];

        Action duplicate = () => _ = NumberTreeWriter.WriteNameTree(objects, duplicates, WriteReferenceValue);
        Action empty = () => _ = NumberTreeWriter.WriteNameTree(objects, none, WriteReferenceValue);
        Action missingKey = () => _ = NumberTreeWriter.WriteNameTree(objects, nullKey, WriteReferenceValue);
        Assert.ThrowsExactly<ArgumentException>(duplicate);
        Assert.ThrowsExactly<ArgumentException>(empty);
        Assert.ThrowsExactly<ArgumentException>(missingKey);
        Assert.AreEqual(3, objects.ObjectCount, "A rejected tree allocates nothing.");
    }

    [TestMethod]
    [Requirement("FR-PDF-044")]
    public void WriteNameTree_ForValuesThatAreDictionaries_UsesTheValueWriterForEach()
    {
        int root = 0;
        var written = WrittenObjects.Capture(objects =>
        {
            root = NumberTreeWriter.WriteNameTree(
                objects,
                [new KeyValuePair<string, string>("s1", "first"), new KeyValuePair<string, string>("s2", "second")],
                static (writer, text) =>
                {
                    writer.BeginDictionary();
                    writer.WriteName("T"u8);
                    writer.WriteTextString(text);
                    writer.EndDictionary();
                });
        });

        Assert.AreEqual("<</Names[(s1)<</T(first)>>(s2)<</T(second)>>]>>", written[root]);
    }
}
