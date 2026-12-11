// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Testing.Tests.Snapshots;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-300")]
public sealed class UnifiedDiffTests
{
    private static string Lines(params string[] lines)
    {
        StringBuilder text = new();
        foreach (string line in lines)
        {
            text.Append(line).Append('\n');
        }

        return text.ToString();
    }

    private static string Numbered(int count, params (int Number, string Replacement)[] changes)
    {
        string[] lines = new string[count];
        for (int i = 0; i < count; i++)
        {
            lines[i] = "l" + (i + 1).ToString(CultureInfo.InvariantCulture);
        }

        foreach ((int number, string replacement) in changes)
        {
            lines[number - 1] = replacement;
        }

        return Lines(lines);
    }

    [TestMethod]
    public void Create_EqualTexts_ReturnsEmpty()
    {
        Assert.AreEqual(string.Empty, UnifiedDiff.Create("a\nb\n", "a\nb\n"));
    }

    [TestMethod]
    public void Create_BothEmpty_ReturnsEmpty()
    {
        Assert.AreEqual(string.Empty, UnifiedDiff.Create(string.Empty, string.Empty));
    }

    [TestMethod]
    public void Create_InsertedLine_ShowsPlusLineWithContext()
    {
        string diff = UnifiedDiff.Create("a\nb\nc\n", "a\nX\nb\nc\n");

        Assert.AreEqual("--- expected\n+++ actual\n@@ -1,3 +1,4 @@\n a\n+X\n b\n c\n", diff);
    }

    [TestMethod]
    public void Create_DeletedLine_ShowsMinusLineWithContext()
    {
        string diff = UnifiedDiff.Create("a\nb\nc\n", "a\nc\n");

        Assert.AreEqual("--- expected\n+++ actual\n@@ -1,3 +1,2 @@\n a\n-b\n c\n", diff);
    }

    [TestMethod]
    public void Create_ChangedLine_ShowsMinusThenPlus()
    {
        string diff = UnifiedDiff.Create("a\nb\nc\n", "a\nB\nc\n", "golden.txt", "output");

        Assert.AreEqual("--- golden.txt\n+++ output\n@@ -1,3 +1,3 @@\n a\n-b\n+B\n c\n", diff);
    }

    [TestMethod]
    public void Create_ExpectedEmpty_ShowsAllLinesAddedFromLineZero()
    {
        string diff = UnifiedDiff.Create(string.Empty, "x\ny\n");

        Assert.AreEqual("--- expected\n+++ actual\n@@ -0,0 +1,2 @@\n+x\n+y\n", diff);
    }

    [TestMethod]
    public void Create_ActualEmpty_ShowsAllLinesRemoved()
    {
        string diff = UnifiedDiff.Create("x\ny\n", string.Empty);

        Assert.AreEqual("--- expected\n+++ actual\n@@ -1,2 +0,0 @@\n-x\n-y\n", diff);
    }

    [TestMethod]
    public void Create_SingleLineRemoved_LeavesOutTheCountOfOne()
    {
        string diff = UnifiedDiff.Create("x\n", string.Empty);

        Assert.AreEqual("--- expected\n+++ actual\n@@ -1 +0,0 @@\n-x\n", diff);
    }

    [TestMethod]
    public void Create_LineEndAdded_IsADifferenceWithTheNoNewlineMarker()
    {
        string diff = UnifiedDiff.Create("a\nb", "a\nb\n");

        Assert.AreEqual("--- expected\n+++ actual\n@@ -1,2 +1,2 @@\n a\n-b\n\\ No newline at end of file\n+b\n", diff);
    }

    [TestMethod]
    public void Create_LineEndRemoved_IsADifferenceWithTheNoNewlineMarker()
    {
        string diff = UnifiedDiff.Create("a\nb\n", "a\nb");

        Assert.AreEqual("--- expected\n+++ actual\n@@ -1,2 +1,2 @@\n a\n-b\n+b\n\\ No newline at end of file\n", diff);
    }

    [TestMethod]
    public void Create_LastLineChangedWithoutLineEnds_MarksBothSides()
    {
        string diff = UnifiedDiff.Create("a\nb", "a\nc");

        Assert.AreEqual(
            "--- expected\n+++ actual\n@@ -1,2 +1,2 @@\n a\n-b\n\\ No newline at end of file\n+c\n\\ No newline at end of file\n",
            diff);
    }

    [TestMethod]
    public void Create_EqualTextsWithoutFinalLineEnd_ReturnsEmpty()
    {
        Assert.AreEqual(string.Empty, UnifiedDiff.Create("a\nb", "a\nb"));
    }

    [TestMethod]
    public void Create_TextWithoutAnyLineEndAgainstEmpty_ShowsMarker()
    {
        string diff = UnifiedDiff.Create(string.Empty, "only");

        Assert.AreEqual("--- expected\n+++ actual\n@@ -0,0 +1 @@\n+only\n\\ No newline at end of file\n", diff);
    }

    [TestMethod]
    public void Create_DistantChanges_ProduceTwoHunksWithThreeContextLines()
    {
        string diff = UnifiedDiff.Create(Numbered(20), Numbered(20, (2, "X"), (19, "Y")));

        Assert.AreEqual(
            "--- expected\n+++ actual\n"
            + "@@ -1,5 +1,5 @@\n l1\n-l2\n+X\n l3\n l4\n l5\n"
            + "@@ -16,5 +16,5 @@\n l16\n l17\n l18\n-l19\n+Y\n l20\n",
            diff);
    }

    [TestMethod]
    public void Create_ChangesWithinTwiceTheContext_MergeIntoOneHunk()
    {
        string diff = UnifiedDiff.Create(Numbered(12), Numbered(12, (2, "X"), (8, "Y")));

        Assert.AreEqual(
            "--- expected\n+++ actual\n"
            + "@@ -1,11 +1,11 @@\n l1\n-l2\n+X\n l3\n l4\n l5\n l6\n l7\n-l8\n+Y\n l9\n l10\n l11\n",
            diff);
    }

    [TestMethod]
    public void Create_ZeroContext_ShowsOnlyChangedLines()
    {
        string diff = UnifiedDiff.Create("a\nb\nc\n", "a\nB\nc\n", context: 0);

        Assert.AreEqual("--- expected\n+++ actual\n@@ -2 +2 @@\n-b\n+B\n", diff);
    }

    [TestMethod]
    public void Create_ChangeInTheMiddleOfLongText_LimitsContextToThreeLines()
    {
        string diff = UnifiedDiff.Create(Numbered(30), Numbered(30, (15, "X")));

        Assert.AreEqual(
            "--- expected\n+++ actual\n@@ -12,7 +12,7 @@\n l12\n l13\n l14\n-l15\n+X\n l16\n l17\n l18\n",
            diff);
    }

    [TestMethod]
    public void Create_NegativeContext_Throws()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => UnifiedDiff.Create("a\n", "b\n", context: -1));
    }

    [TestMethod]
    public void Create_RandomTexts_PatchingTheExpectedTextGivesTheActualText()
    {
        Random random = TestRandom.Create();
        for (int round = 0; round < 200; round++)
        {
            string oldText = RandomText(random);
            string newText = RandomText(random);
            string diff = UnifiedDiff.Create(oldText, newText);

            string patched = Apply(oldText, diff);

            Assert.AreEqual(newText, patched, $"round {round}\nold:\n{oldText}\nnew:\n{newText}\ndiff:\n{diff}");
            Assert.AreEqual(oldText == newText, diff.Length == 0, $"round {round}");
        }
    }

    [TestMethod]
    public void Create_RandomTexts_ScriptIsShortest()
    {
        Random random = TestRandom.Create();
        for (int round = 0; round < 200; round++)
        {
            string[] a = RandomLines(random);
            string[] b = RandomLines(random);
            string diff = UnifiedDiff.Create(Lines(a), Lines(b), context: 0);

            int removed = CountLines(diff, '-');
            int added = CountLines(diff, '+');

            int common = LongestCommonSubsequence(a, b);
            Assert.AreEqual(a.Length - common, removed, $"round {round}");
            Assert.AreEqual(b.Length - common, added, $"round {round}");
        }
    }

    private static string[] RandomLines(Random random)
    {
        string[] lines = new string[random.Next(0, 14)];
        for (int i = 0; i < lines.Length; i++)
        {
            lines[i] = ((char)('a' + random.Next(0, 4))).ToString();
        }

        return lines;
    }

    private static string RandomText(Random random)
    {
        string text = Lines(RandomLines(random));
        if (text.Length > 0 && random.Next(0, 4) == 0)
        {
            text = text.Substring(0, text.Length - 1);
        }

        return text;
    }

    private static int CountLines(string diff, char prefix)
    {
        int count = 0;
        foreach (string line in diff.Split('\n'))
        {
            if (line.Length > 0 && line[0] == prefix && !line.StartsWith("---", StringComparison.Ordinal) && !line.StartsWith("+++", StringComparison.Ordinal))
            {
                count++;
            }
        }

        return count;
    }

    private static int LongestCommonSubsequence(string[] a, string[] b)
    {
        int[,] table = new int[a.Length + 1, b.Length + 1];
        for (int i = a.Length - 1; i >= 0; i--)
        {
            for (int j = b.Length - 1; j >= 0; j--)
            {
                table[i, j] = a[i] == b[j] ? table[i + 1, j + 1] + 1 : Math.Max(table[i + 1, j], table[i, j + 1]);
            }
        }

        return table[0, 0];
    }

    // A small patch(1): applies the hunks of a unified diff to the text. It trusts the hunk headers for the positions
    // and checks that the context and removed lines are what the old text holds.
    private static string Apply(string expected, string diff)
    {
        if (diff.Length == 0)
        {
            return expected;
        }

        List<(string Text, bool HasLineEnd)> oldLines = [];
        foreach (string piece in SplitKeepingEnds(expected))
        {
            oldLines.Add(piece.EndsWith('\n') ? (piece.Substring(0, piece.Length - 1), true) : (piece, false));
        }

        List<(string Text, bool HasLineEnd)> result = [];
        int oldPosition = 0;
        string[] diffLines = diff.Split('\n');
        Assert.AreEqual(string.Empty, diffLines[^1], "A diff ends with a line end.");
        int i = 2;
        while (i < diffLines.Length - 1)
        {
            string header = diffLines[i];
            Assert.IsTrue(header.StartsWith("@@ -", StringComparison.Ordinal), header);
            string[] fields = header.Split(' ');
            string[] oldRange = fields[1].Substring(1).Split(',');
            int oldStart = int.Parse(oldRange[0], CultureInfo.InvariantCulture);
            int oldCount = oldRange.Length > 1 ? int.Parse(oldRange[1], CultureInfo.InvariantCulture) : 1;
            int firstIndex = oldCount == 0 ? oldStart : oldStart - 1;
            while (oldPosition < firstIndex)
            {
                result.Add(oldLines[oldPosition++]);
            }

            i++;
            while (i < diffLines.Length - 1 && !diffLines[i].StartsWith("@@ ", StringComparison.Ordinal))
            {
                string line = diffLines[i];
                if (line.StartsWith('\\'))
                {
                    // "\ No newline at end of file" applies to the line just before it, on whichever side that line is.
                    char previous = diffLines[i - 1][0];
                    if (previous != '-')
                    {
                        (string text, _) = result[^1];
                        result[^1] = (text, false);
                    }
                }
                else
                {
                    string text = line.Substring(1);
                    switch (line[0])
                    {
                        case ' ':
                            Assert.AreEqual(oldLines[oldPosition].Text, text);
                            result.Add(oldLines[oldPosition++]);
                            break;
                        case '-':
                            Assert.AreEqual(oldLines[oldPosition].Text, text);
                            oldPosition++;
                            break;
                        case '+':
                            result.Add((text, true));
                            break;
                        default:
                            Assert.Fail("Unexpected diff line: " + line);
                            break;
                    }
                }

                i++;
            }
        }

        while (oldPosition < oldLines.Count)
        {
            result.Add(oldLines[oldPosition++]);
        }

        StringBuilder text2 = new();
        foreach ((string text, bool hasLineEnd) in result)
        {
            text2.Append(text);
            if (hasLineEnd)
            {
                text2.Append('\n');
            }
        }

        return text2.ToString();
    }

    private static List<string> SplitKeepingEnds(string text)
    {
        List<string> pieces = [];
        int position = 0;
        while (position < text.Length)
        {
            int lf = text.IndexOf('\n', position);
            if (lf < 0)
            {
                pieces.Add(text.Substring(position));
                break;
            }

            pieces.Add(text.Substring(position, lf - position + 1));
            position = lf + 1;
        }

        return pieces;
    }
}
