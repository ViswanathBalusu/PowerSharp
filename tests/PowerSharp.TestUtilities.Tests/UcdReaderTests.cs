// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing.Suites;
using PowerSharp.Testing.Suites.Ucd;

namespace PowerSharp.Testing.Tests;

/// <summary>The readers of the Unicode conformance files (T36.17.02, FR-TST-370), on excerpts of each file format.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-370")]
public sealed class UcdReaderTests
{
    [TestMethod]
    public void ReadBidiTest_GivesEachLineTheLevelsAndTheOrderBeforeIt()
    {
        string[] lines = ["# BidiTest-17.0.0.txt", "", "@Levels:\tx", "@Reorder:\t", "LRE; 7", "", "@Type: reserved", "@Levels:\t1 x 0", "@Reorder:\t2 0", "R LRE L; 2", "\tAL  BN\tEN ; 5 # comment"];

        BidiTestCase[] cases = [.. UcdTestFileReader.ReadBidiTest(lines)];

        Assert.HasCount(3, cases);
        Assert.AreEqual((5, 7), (cases[0].Line, cases[0].ParagraphDirections));
        CollectionAssert.AreEqual(new int?[] { null }, cases[0].Levels.ToArray());
        Assert.IsEmpty(cases[0].VisualOrder);
        Assert.AreEqual((10, 2), (cases[1].Line, cases[1].ParagraphDirections));
        Assert.AreEqual("R LRE L", string.Join(' ', cases[1].Classes));
        CollectionAssert.AreEqual(new int?[] { 1, null, 0 }, cases[1].Levels.ToArray());
        int[] order = [2, 0];
        CollectionAssert.AreEqual(order, cases[1].VisualOrder.ToArray());
        Assert.AreEqual("AL BN EN", string.Join(' ', cases[2].Classes));
        Assert.AreEqual(5, cases[2].ParagraphDirections);
    }

    [TestMethod]
    public void ReadBidiCharacterTest_ReadsTheFiveFields()
    {
        BidiCharacterTestCase item = UcdTestFileReader.ReadBidiCharacterTest(["# Field 0", "0061 202A 10800 05D0;2;0;0 x 1 1;0 3 2"]).Single();

        Assert.AreEqual(2, item.Line);
        Assert.AreEqual("a\u202A\U00010800\u05D0", item.Text);
        Assert.AreEqual((2, 0), (item.ParagraphDirection, item.ParagraphLevel));
        CollectionAssert.AreEqual(new int?[] { 0, null, 1, 1 }, item.Levels.ToArray());
        int[] order = [0, 3, 2];
        CollectionAssert.AreEqual(order, item.VisualOrder.ToArray());
    }

    [TestMethod]
    [DataRow("\u00F7 0020 \u00F7 0020 \u00F7\t#  \u00F7 [0.2] SPACE", "  ", "0 1 2", DisplayName = "a boundary everywhere")]
    [DataRow("\u00D7 000D \u00D7 000A \u00F7 1F1E6 \u00F7\t#", "\r\n\U0001F1E6", "2 4", DisplayName = "no boundary at the start, a character of two code units")]
    public void ReadBreakTest_GivesTheBoundariesInCodeUnits(string line, string text, string boundaries)
    {
        BreakTestCase item = UcdTestFileReader.ReadBreakTest(["# comment", line]).Single();

        Assert.AreEqual(2, item.Line);
        Assert.AreEqual(text, item.Text);
        Assert.AreEqual(boundaries, string.Join(' ', item.Boundaries));
    }

    [TestMethod]
    public void ReadBreakTest_KeepsTheComment()
    {
        Assert.AreEqual("\u00F7 [0.2] SPACE (Other)", UcdTestFileReader.ReadBreakTest(["\u00F7 0020 \u00F7 #  \u00F7 [0.2] SPACE (Other) "]).Single().Comment);
    }

    [TestMethod]
    public void ReadNormalizationTest_KnowsThePartOfEachCase()
    {
        string[] lines = ["@Part0 # Specific cases", "1E0A;1E0A;0044 0307;1E0A;0044 0307; # (\u1E0A; ) LATIN CAPITAL LETTER D WITH DOT ABOVE", "@Part1", "FB01;FB01;FB01;0066 0069;0066 0069;"];

        NormalizationTestCase[] cases = [.. UcdTestFileReader.ReadNormalizationTest(lines)];

        Assert.AreEqual(new NormalizationTestCase(2, 0, "\u1E0A", "\u1E0A", "D\u0307", "\u1E0A", "D\u0307"), cases[0]);
        Assert.AreEqual(new NormalizationTestCase(4, 1, "\uFB01", "\uFB01", "\uFB01", "fi", "fi"), cases[1]);
        string[] columns = ["\uFB01", "\uFB01", "\uFB01", "fi", "fi"];
        CollectionAssert.AreEqual(columns, cases[1].Columns.ToArray());
    }

    [TestMethod]
    public void ReadEmojiTest_KnowsTheStatusAndTheGroups()
    {
        string[] lines =
        [
            "# group: Smileys & Emotion", "", "# subgroup: face-smiling", "1F600                                      ; fully-qualified     # \U0001F600 E1.0 grinning face",
            "# subgroup: heart", "2764                                       ; unqualified         # \u2764 E0.6 red heart", "1F3FB ; component # x", "1F636 200D 1F32B ; minimally-qualified # y",
        ];

        EmojiTestCase[] cases = [.. UcdTestFileReader.ReadEmojiTest(lines)];

        Assert.AreEqual(new EmojiTestCase(4, "\U0001F600", EmojiTestStatus.FullyQualified, "Smileys & Emotion", "face-smiling", "\U0001F600 E1.0 grinning face"), cases[0]);
        Assert.AreEqual(new EmojiTestCase(6, "\u2764", EmojiTestStatus.Unqualified, "Smileys & Emotion", "heart", "\u2764 E0.6 red heart"), cases[1]);
        Assert.AreEqual(EmojiTestStatus.Component, cases[2].Status);
        Assert.AreEqual((EmojiTestStatus.MinimallyQualified, "\U0001F636\u200D\U0001F32B"), (cases[3].Status, cases[3].Text));
    }

    [TestMethod]
    [DataRow("bidi", "@Levels: 0\nL R; 7", DisplayName = "another number of levels than of classes")]
    [DataRow("bidi", "@Levels: 0\nL; 8", DisplayName = "an unknown paragraph direction")]
    [DataRow("character", "0061;0;0;0", DisplayName = "a missing field")]
    [DataRow("character", "0061;0;0;0 0;0", DisplayName = "more levels than characters")]
    [DataRow("break", "\u00F7 0020", DisplayName = "no mark at the end")]
    [DataRow("break", "0020 \u00F7", DisplayName = "no mark at the start")]
    [DataRow("break", "\u00F7 D800 \u00F7", DisplayName = "a surrogate")]
    [DataRow("normalization", "0061;0061;0061;0061", DisplayName = "a missing column")]
    [DataRow("normalization", "@Something", DisplayName = "an unknown part")]
    [DataRow("emoji", "1F600 ; qualified", DisplayName = "an unknown status")]
    public void MalformedLine_IsAnErrorWithItsNumber(string format, string text)
    {
        string[] lines = text.Split('\n');
        System.Collections.IEnumerable cases = format switch
        {
            "bidi" => UcdTestFileReader.ReadBidiTest(lines),
            "character" => UcdTestFileReader.ReadBidiCharacterTest(lines),
            "break" => UcdTestFileReader.ReadBreakTest(lines),
            "normalization" => UcdTestFileReader.ReadNormalizationTest(lines),
            _ => UcdTestFileReader.ReadEmojiTest(lines),
        };

        FormatException exception = Assert.ThrowsExactly<FormatException>(() => cases.Cast<object>().Count());

        Assert.StartsWith($"Line {lines.Length} ", exception.Message);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void PublishedFiles_HaveTheNumberOfCasesOfTheRegistry()
    {
        var suites = ExternalSuites.Open(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory));
        ExternalSuite suite = suites.Get(UcdTestFileReader.SuiteName("17.0.0"));

        foreach (ExternalSuitePass pass in suite.ExpectedPass)
        {
            IEnumerable<string> lines = suites.ReadLines(suite.Name, pass.Name);
            int cases = pass.Name switch
            {
                // Each paragraph direction of a line is a case.
                "BidiTest.txt" => UcdTestFileReader.ReadBidiTest(lines).Sum(static item => int.PopCount(item.ParagraphDirections)),
                "BidiCharacterTest.txt" => UcdTestFileReader.ReadBidiCharacterTest(lines).Count(),
                "NormalizationTest.txt" => UcdTestFileReader.ReadNormalizationTest(lines).Count(),
                "emoji-test.txt" => UcdTestFileReader.ReadEmojiTest(lines).Count(),
                _ => UcdTestFileReader.ReadBreakTest(lines).Count(),
            };
            Assert.AreEqual(pass.Cases, cases, pass.Name);
        }

        Assert.AreEqual(512, UcdTestFileReader.ReadBreakTest(suites.ReadLines(suite.Name, "SentenceBreakTest.txt")).Count());
    }
}
