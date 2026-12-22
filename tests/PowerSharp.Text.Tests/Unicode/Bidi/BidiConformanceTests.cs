// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Testing;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Tests.Unicode.Bidi;

/// <summary>
/// The per-line rules of UAX #9 (T12.03.03): rule L1 (trailing white space, separators and isolate formatting characters), rule L2
/// (visual order) and the mirroring data of rule L4. <see cref="ConformanceRunner"/> runs the complete conformance files BidiTest.txt and
/// BidiCharacterTest.txt.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-102")]
public sealed class BidiConformanceTests
{
    private const string Alef = "א";
    private const string Bet = "ב";
    private const string Gimel = "ג";
    private const string CypriotA = "\U00010800";

    // Rule L1.
    [TestMethod]
    [DataRow("R WS", 0, "1 0", DisplayName = "trailing white space")]
    [DataRow("R WS S R", 0, "1 0 0 1", DisplayName = "white space before a segment separator, and the separator")]
    [DataRow("R WS R", 0, "1 1 1", DisplayName = "white space inside the line is kept")]
    [DataRow("R BN WS BN", 0, "1 0 0 0", DisplayName = "removed characters continue the sequence")]
    [DataRow("R RLI", 0, "1 0", DisplayName = "an isolate initiator at the end")]
    [DataRow("R PDI WS", 1, "1 1 1", DisplayName = "in a right-to-left paragraph the reset level is 1")]
    [DataRow("L R B", 1, "2 1 1", DisplayName = "a paragraph separator")]
    [DataRow("L RLI R PDI", 0, "0 0 1 0", DisplayName = "an isolate pair at the end: the final PDI resets, the initiator and content stay")]
    public void ApplyL1_Classes_ResetTheLevels(string classes, int paragraphLevel, string levelsAfterL2)
    {
        UcdBidiClass[] parsed = ResolutionTests.ParseClasses(classes);
        int[] matches = new int[parsed.Length];
        var types = new UcdBidiClass[parsed.Length];
        byte[] levels = new byte[parsed.Length];
        ExplicitLevels.MatchIsolates(parsed, matches);
        ExplicitLevels.ResolveLevels(parsed, matches, (byte)paragraphLevel, types, levels);
        ImplicitLevels.Resolve(parsed, [], matches, (byte)paragraphLevel, types, levels);
        BidiLineKind[] kinds = Array.ConvertAll(parsed, LineReordering.GetKind);

        LineReordering.ApplyL1(kinds, (byte)paragraphLevel, levels);

        string[] expected = levelsAfterL2.Split(' ');
        for (int i = 0; i < parsed.Length; i++)
        {
            if (!ExplicitLevels.IsRemovedByX9(parsed[i]))
            {
                Assert.AreEqual(expected[i], levels[i].ToString(CultureInfo.InvariantCulture), $"character {i} of {classes}");
            }
        }
    }

    [TestMethod]
    public void GetLineLevels_ALine_AppliesL1ToItsOwnEnd()
    {
        // "אב גד" in a left-to-right paragraph: the space is between two R characters, so it is level 1 in the whole line, but the
        // first line "אב " ends with it and the space takes the paragraph level.
        string text = Alef + Bet + " " + Gimel + "ד";
        var paragraph = BidiParagraph.Create(text, BidiDirection.LeftToRight);
        byte[] whole = new byte[5];
        byte[] first = new byte[3];

        paragraph.GetLineLevels(0, 5, whole);
        paragraph.GetLineLevels(0, 3, first);

        CollectionAssert.AreEqual(new byte[] { 1, 1, 1, 1, 1 }, whole);
        CollectionAssert.AreEqual(new byte[] { 1, 1, 0 }, first);
        CollectionAssert.AreEqual(new byte[] { 1, 1, 1, 1, 1 }, paragraph.Levels.ToArray());
    }

    // Rule L2.
    [TestMethod]
    [DataRow("ab " + Alef + Bet + Gimel + " cd", BidiDirection.LeftToRight, new[] { 0, 1, 2, 5, 4, 3, 6, 7, 8 }, DisplayName = "Hebrew word between Latin words")]
    [DataRow(Alef + Bet + " ab " + Gimel, BidiDirection.RightToLeft, new[] { 6, 5, 3, 4, 2, 1, 0 }, DisplayName = "Latin word in a right-to-left paragraph")]
    [DataRow("abc", BidiDirection.LeftToRight, new[] { 0, 1, 2 }, DisplayName = "left to right only")]
    [DataRow(Alef + Bet + Gimel, BidiDirection.RightToLeft, new[] { 2, 1, 0 }, DisplayName = "right to left only")]
    [DataRow(Alef + " 12 " + Bet, BidiDirection.RightToLeft, new[] { 5, 4, 2, 3, 1, 0 }, DisplayName = "a number keeps its digit order")]
    [DataRow(Alef + CypriotA + Bet, BidiDirection.RightToLeft, new[] { 3, 1, 2, 0 }, DisplayName = "a surrogate pair keeps its order in a reversed run")]
    [DataRow("a" + CypriotA + "b", BidiDirection.LeftToRight, new[] { 0, 1, 2, 3 }, DisplayName = "a surrogate pair of a right to left letter inside left to right text")]
    public void ReorderLine_Text_GivesTheVisualOrder(string text, BidiDirection direction, int[] expected)
    {
        var paragraph = BidiParagraph.Create(text, direction);
        int[] order = new int[text.Length];

        paragraph.ReorderLine(0, text.Length, order);

        CollectionAssert.AreEqual(expected, order);
    }

    [TestMethod]
    public void ReorderLine_ALineInsideTheParagraph_UsesParagraphIndices()
    {
        string text = "ab " + Alef + Bet + Gimel + " cd";
        var paragraph = BidiParagraph.Create(text, BidiDirection.LeftToRight);
        int[] order = new int[10];
        Array.Fill(order, -1);

        paragraph.ReorderLine(3, 4, order);

        // The line holds the three Hebrew letters and the space; the space at its end takes the paragraph level.
        CollectionAssert.AreEqual(new[] { 5, 4, 3, 6, -1, -1, -1, -1, -1, -1 }, order);
    }

    [TestMethod]
    public void ReorderLine_EmptyAndInvalidLines_AreHandled()
    {
        var paragraph = BidiParagraph.Create("abc", BidiDirection.LeftToRight);
        int[] order = new int[3];

        paragraph.ReorderLine(3, 0, order);
        paragraph.ReorderLine(0, 0, []);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => paragraph.ReorderLine(-1, 1, new int[3]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => paragraph.ReorderLine(0, 4, new int[4]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => paragraph.ReorderLine(2, -1, new int[3]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => paragraph.ReorderLine(4, 0, new int[3]));
        Assert.ThrowsExactly<ArgumentException>(() => paragraph.ReorderLine(0, 3, new int[2]));
    }

    [TestMethod]
    public void Reorder_RandomLevels_MatchTheReversalsOfL2()
    {
        // The nesting tree must give what the textbook formulation of L2 gives: reverse from the highest level to the lowest odd.
        var random = new Random(20260401);
        int[] alphabet = [0, 1, 2, 3, 4, 5, 6, 125, 126];
        for (int round = 0; round < 6000; round++)
        {
            int length = random.Next(1, 48);
            int maximum = random.Next(1, alphabet.Length + 1);
            byte[] levels = new byte[length];
            for (int i = 0; i < length; i++)
            {
                levels[i] = (byte)alphabet[random.Next(maximum)];
            }

            int[] actual = new int[length];
            LineReordering.Reorder(levels, new BidiLineKind[length], 0, actual);

            CollectionAssert.AreEqual(Textbook(levels), actual, string.Join(' ', levels));
        }
    }

    [TestMethod]
    public void Reorder_LongLines_AreAPermutationInLinearWork()
    {
        // 1,000,000 characters with levels that jump up and down: a quadratic or deep-recursive implementation would not finish.
        var random = new Random(7);
        byte[] levels = new byte[1_000_000];
        for (int i = 0; i < levels.Length; i++)
        {
            levels[i] = (byte)(random.Next(8) == 0 ? random.Next(127) : random.Next(4));
        }

        int[] order = new int[levels.Length];
        LineReordering.Reorder(levels, new BidiLineKind[levels.Length], 0, order);

        bool[] seen = new bool[levels.Length];
        int duplicates = 0;
        foreach (int index in order)
        {
            duplicates += seen[index] ? 1 : 0;
            seen[index] = true;
        }

        Assert.AreEqual(0, duplicates);

        // A deeply nested line: levels 1 to 126 and back.
        byte[] nested = new byte[251];
        for (int i = 0; i < 126; i++)
        {
            nested[i] = (byte)(i + 1);
            nested[250 - i] = (byte)(i + 1);
        }

        nested[125] = 126;
        int[] nestedOrder = new int[nested.Length];
        LineReordering.Reorder(nested, new BidiLineKind[nested.Length], 0, nestedOrder);
        CollectionAssert.AreEqual(Textbook(nested), nestedOrder);
    }

    [TestMethod]
    public void ReorderLine_ShortLine_DoesNotAllocate()
    {
        string text = "abc " + Alef + Bet + " (12) " + Gimel + " def";
        var paragraph = BidiParagraph.Create(text, BidiDirection.RightToLeft);
        int[] order = new int[text.Length];
        paragraph.ReorderLine(0, text.Length, order);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            paragraph.ReorderLine(0, text.Length, order);
        }

        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [TestMethod]
    public void ReorderLine_LongText_ReordersLinesIndependently()
    {
        string text = string.Concat(Enumerable.Repeat(Alef + "(1, b) [" + Bet + "] ", 5_000));
        var paragraph = BidiParagraph.Create(text, BidiDirection.Auto);
        int[] order = new int[text.Length];

        paragraph.ReorderLine(0, text.Length, order);

        Assert.AreEqual(text.Length - 1, order[0]);
        Assert.IsTrue(order.Order().SequenceEqual(Enumerable.Range(0, text.Length)));
    }

    // Rule L4.
    [TestMethod]
    public void TryGetMirror_EveryEntryOfBidiMirroringTxt_IsMapped()
    {
        int entries = 0;
        foreach (string line in File.ReadLines(Path.Combine(ResolutionTests.UcdDirectory(), "BidiMirroring.txt"), Encoding.UTF8))
        {
            string data = line.Split('#')[0].Trim();
            if (data.Length == 0)
            {
                continue;
            }

            string[] fields = data.Split(';', StringSplitOptions.TrimEntries);
            int codePoint = int.Parse(fields[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            int mirrored = int.Parse(fields[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            entries++;

            Assert.IsTrue(LineReordering.TryGetMirror(codePoint, out int actual), line);
            Assert.AreEqual(mirrored, actual, line);
        }

        Assert.IsGreaterThan(400, entries);
        Assert.IsFalse(LineReordering.TryGetMirror('a', out _));
        Assert.IsTrue(LineReordering.TryGetMirror('(', out int closing));
        Assert.AreEqual(')', closing);
    }

    private static int[] Textbook(byte[] levels)
    {
        int length = levels.Length;
        int[] order = new int[length];
        int[] current = new int[length];
        int highest = 0;
        int lowestOdd = int.MaxValue;
        for (int i = 0; i < length; i++)
        {
            order[i] = i;
            current[i] = levels[i];
            highest = Math.Max(highest, levels[i]);
            if ((levels[i] & 1) != 0)
            {
                lowestOdd = Math.Min(lowestOdd, levels[i]);
            }
        }

        for (int level = highest; level >= lowestOdd && level >= 1; level--)
        {
            int i = 0;
            while (i < length)
            {
                if (current[i] < level)
                {
                    i++;
                    continue;
                }

                int end = i;
                while (end < length && current[end] >= level)
                {
                    end++;
                }

                Array.Reverse(order, i, end - i);
                Array.Reverse(current, i, end - i);
                i = end;
            }
        }

        return order;
    }
}
