// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.Diffing;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.SecurityScanning;

namespace PowerSharp.Tests.Diff;

/// <summary>Tests of the word diff of paragraphs (T40.01.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-003")]
public sealed class TextDiffTests
{
    // Written with escapes, so that no editor changes them: "kyou wa ame desu" and "kyou wa hare desu".
    private const string Rain = "\u4ECA\u65E5\u306F\u96E8\u3067\u3059";
    private const string Sun = "\u4ECA\u65E5\u306F\u6674\u308C\u3067\u3059";

    private static readonly Action<Run> s_bold = static run => run.Properties.Bold = true;
    private static readonly Action<Run> s_italic = static run => run.Properties.Italic = true;

    // An attribute cannot hold half of a surrogate pair, so this is no data row.
    [TestMethod]
    public void AnUnpairedSurrogate_IsATokenOfItsOwn()
    {
        List<WordToken> tokens = WordTokenizer.Tokenize("a\uD800b");

        Assert.HasCount(3, tokens);
        Assert.AreEqual(new WordToken(1, 2, WordTokenKind.Punctuation), tokens[1]);
    }

    [TestMethod]
    [DataRow("Costs fall fast", "Costs|_|fall|_|fast")]
    [DataRow("a  b\t\nc", "a|_|b|_|c")]
    [DataRow("1,5 %!", "1|,|5|_|%|!")]
    [DataRow("e\u0301te\u0301 x", "e\u0301te\u0301|_|x")]
    [DataRow(Rain, "\u4ECA|\u65E5|\u306F|\u96E8|\u3067|\u3059")]
    [DataRow("\u304B\u3099\uD55C\uAE00PC", "\u304B\u3099|\uD55C|\uAE00|PC")]
    [DataRow("\uD83D\uDC69\u200D\uD83D\uDCBB\uD83D\uDE00", "\uD83D\uDC69\u200D\uD83D\uDCBB|\uD83D\uDE00")]
    [DataRow("\uD842\uDFB7\u91CE", "\uD842\uDFB7|\u91CE")]
    [DataRow("", "")]
    public void Tokens_AreWordsSpacesAndPunctuation(string text, string expected)
    {
        List<WordToken> tokens = WordTokenizer.Tokenize(text);

        Assert.AreEqual(expected, string.Join('|', tokens.Select(token => token.Kind == WordTokenKind.Whitespace ? "_" : text[token.Start..token.End])));
        Assert.AreEqual(text, string.Concat(tokens.Select(token => text[token.Start..token.End])));
    }

    [TestMethod]
    [DataRow("Sales grow", "Sales grow", "")]
    [DataRow("Sales grow", "Sales really grow", "+6..6:6..13")]
    [DataRow("Sales really grow", "Sales grow", "-6..13:6..6")]
    [DataRow("Sales grow fast", "Sales fall fast", "~6..10:6..10")]
    [DataRow("one two three", "1 two 3", "~0..3:0..1 ~8..13:6..7")]
    [DataRow("", "new", "+0..0:0..3")]
    [DataRow("old", "", "-0..3:0..0")]
    [DataRow("a", "b", "~0..1:0..1")]
    [DataRow("Yes.", "Yes!", "~3..4:3..4")]
    [DataRow(Rain, Sun, "~3..4:3..5")]
    public void Words_AreInsertedDeletedAndReplaced(string before, string after, string expected)
    {
        Assert.AreEqual(expected, Text(TextDiff.Compare(before, after, DiffOptions.Default)));
    }

    [TestMethod]
    public void CaseAndWhiteSpace_CanBeLeftOut()
    {
        DiffOptions options = DiffOptions.Default with { CaseSensitive = false };

        Assert.AreEqual("~0..5:0..5", Text(TextDiff.Compare("SALES grow", "Sales grow", DiffOptions.Default)));
        Assert.AreEqual(string.Empty, Text(TextDiff.Compare("SALES grow", "Sales grow", options)));
        Assert.AreEqual("~5..6:5..7", Text(TextDiff.Compare("Sales grow", "Sales  grow", options)));
        Assert.AreEqual(string.Empty, Text(TextDiff.Compare(" Sales grow", "Sales \t grow  ", DiffOptions.Default with { WhitespaceSensitive = false })));
        Assert.AreEqual("~0..10:0..9", Text(TextDiff.Compare("Sales grow", "Salesgrow", DiffOptions.Default with { WhitespaceSensitive = false })));
    }

    [TestMethod]
    public void FormattingOverTheSameText_IsListedApart()
    {
        Paragraph before = Paragraph("Sales grow", null);
        Paragraph after = Paragraph("Sales ", null, "grow", s_bold);

        Assert.AreEqual("f6..10:6..10", Text(TextDiff.Compare(before, after, DiffOptions.Default)));
        Assert.AreEqual(string.Empty, Text(TextDiff.Compare(before, after, DiffOptions.Default with { IncludeFormatting = false })));
        Assert.AreEqual("f6..10:6..10", Text(TextDiff.Compare(after, before, DiffOptions.Default)));
    }

    [TestMethod]
    public void FormattingOfNewWords_IsNoChangeOfFormatting()
    {
        Paragraph before = Paragraph("Sales grow", null);
        Paragraph after = Paragraph("Sales ", null, "really ", s_italic, "grow", s_bold);

        Assert.AreEqual("+6..6:6..13 f6..10:13..17", Text(TextDiff.Compare(before, after, DiffOptions.Default)));
    }

    [TestMethod]
    public void FormattingInsideAWord_AndAcrossRunsWithTheSameChange_HasExactRanges()
    {
        Paragraph before = Paragraph("abcdef gh", null);
        Paragraph inside = Paragraph("ab", null, "cd", s_bold, "ef gh", null);
        Paragraph split = Paragraph("abc", s_bold, "def ", s_bold, "gh", s_italic);

        Assert.AreEqual("f2..4:2..4", Text(TextDiff.Compare(before, inside, DiffOptions.Default)));
        Assert.AreEqual("f0..7:0..7 f7..9:7..9", Text(TextDiff.Compare(before, split, DiffOptions.Default)));
    }

    [TestMethod]
    public void TheEditScript_RebuildsTheOtherText_AndIsTheShortest()
    {
        var random = new Random(4005);
        for (int round = 0; round < 500; round++)
        {
            string before = Words(random);
            string after = Words(random);

            IReadOnlyList<TextChange> changes = TextDiff.Compare(before, after, DiffOptions.Default);

            string rebuilt = string.Empty;
            int position = 0;
            int kept = 0;
            foreach (TextChange change in changes)
            {
                kept += change.Before.Start - position;
                rebuilt += before[position..change.Before.Start] + after[change.After.Start..change.After.End];
                position = change.Before.End;
            }

            kept += before.Length - position;
            Assert.AreEqual(after, rebuilt + before[position..]);

            // Every token is one character long.
            Assert.AreEqual(LongestCommon(before, after), kept, before + " / " + after);
        }
    }

    [TestMethod]
    public void TextsWithLittleInCommon_AreOneReplacement()
    {
        string before = string.Concat(Enumerable.Range(0, 3000).Select(static i => "a" + i.ToString(CultureInfo.InvariantCulture) + " "));
        string after = string.Concat(Enumerable.Range(0, 3000).Select(static i => "b" + i.ToString(CultureInfo.InvariantCulture) + " "));

        TextChange change = TextDiff.Compare("Start " + before + "end", "Start " + after + "end", DiffOptions.Default).Single();

        Assert.AreEqual(TextChangeKind.Replaced, change.Kind);
        Assert.AreEqual(6, change.Before.Start);
    }

    private static string Words(Random random)
    {
        return string.Concat(Enumerable.Range(0, random.Next(0, 14)).Select(_ => ",.!?"[random.Next(4)]));
    }

    private static int LongestCommon(string a, string b)
    {
        int[,] length = new int[a.Length + 1, b.Length + 1];
        for (int i = 1; i <= a.Length; i++)
        {
            for (int j = 1; j <= b.Length; j++)
            {
                length[i, j] = a[i - 1] == b[j - 1] ? length[i - 1, j - 1] + 1 : Math.Max(length[i - 1, j], length[i, j - 1]);
            }
        }

        return length[a.Length, b.Length];
    }

    private static string Text(IEnumerable<TextChange> changes)
    {
        return string.Join(' ', changes.Select(static change => string.Create(
            CultureInfo.InvariantCulture, $"{"+-~f"[(int)change.Kind]}{change.Before.Start}..{change.Before.End}:{change.After.Start}..{change.After.End}")));
    }

    // A paragraph of runs: a text and what is set on its run, by turns.
    private static Paragraph Paragraph(params object?[] runs)
    {
        Presentation deck = ScanDecks.Create();
        AutoShape box = deck.Slides[0].Shapes.Shapes.AddTextBox(ScanDecks.Box, string.Empty);
        Paragraph paragraph = box.TextBody!.Paragraphs[0];
        for (int i = 0; i < runs.Length; i += 2)
        {
            Run run = paragraph.AppendRun((string)runs[i]!);
            ((Action<Run>?)runs[i + 1])?.Invoke(run);
        }

        return paragraph;
    }
}
