// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.RichText.EditFixture;

namespace PowerSharp.Tests.RichText;
/// <summary>Splitting, merging, inserting and moving paragraphs and changing their level (T11.10.05, spec 11 FR-TXT-238 to FR-TXT-241).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-238")]
[Requirement("FR-TXT-239")]
[Requirement("FR-TXT-240")]
[Requirement("FR-TXT-241")]
public sealed class ParagraphStructureTests
{
    private const string Properties = "<a:pPr lvl=\"1\"/>";
    private const string End = "<a:endParaRPr sz=\"1100\"/>";
    private static readonly string s_source = P(Properties, R("ab", "b=\"1\""), "<a:br/>", R("cd", "i=\"1\""), End);

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(5)]
    public void SplitAt_MovesWhatFollowsToANewParagraph(int offset)
    {
        TextBody body = Read(s_source + P(R("next")));

        Paragraph added = body.Paragraphs[0].SplitAt(offset);

        (string left, string right) = offset switch
        {
            0 => (string.Empty, R("ab", "b=\"1\"") + "<a:br/>" + R("cd", "i=\"1\"")),
            1 => (R("a", "b=\"1\""), R("b", "b=\"1\"") + "<a:br/>" + R("cd", "i=\"1\"")),
            2 => (R("ab", "b=\"1\""), "<a:br/>" + R("cd", "i=\"1\"")),
            3 => (R("ab", "b=\"1\"") + "<a:br/>", R("cd", "i=\"1\"")),
            _ => (R("ab", "b=\"1\"") + "<a:br/>" + R("cd", "i=\"1\""), string.Empty),
        };
        Assert.AreEqual(P(Properties, left, End) + P(Properties, right, End) + P(R("next")), Write(body));
        Assert.AreSame(body.Paragraphs[1], added);
    }

    [TestMethod]
    [Requirement("FR-TXT-214")]
    public void SplitAt_InsideARun_KeepsItsBookmarkOnce()
    {
        TextBody body = Read(P(R("ab", "b=\"1\" bmk=\"m\"")));

        _ = body.Paragraphs[0].SplitAt(1);

        Assert.AreEqual(P(R("a", "b=\"1\" bmk=\"m\"")) + P(R("b", "b=\"1\"")), Write(body));
    }

    [TestMethod]
    public void SplitAt_AnInvalidOffset_Throws()
    {
        TextBody body = Read(P(R("a\U0001F600")));

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => body.Paragraphs[0].SplitAt(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => body.Paragraphs[0].SplitAt(4));
        Assert.ThrowsExactly<ArgumentException>(() => body.Paragraphs[0].SplitAt(2));
        Assert.ThrowsExactly<InvalidOperationException>(() => new Paragraph().SplitAt(0));
        Assert.HasCount(1, body.Paragraphs);
    }

    [TestMethod]
    public void MergeWithNext_AppendsTheItemsAndTakesTheEndOfTheNext()
    {
        TextBody body = Read(s_source + P("<a:pPr algn=\"ctr\"/>", R("ef"), "<a:endParaRPr sz=\"1200\"/>") + P(R("next")));

        body.Paragraphs[0].MergeWithNext();

        Assert.AreEqual(
            P(Properties, R("ab", "b=\"1\""), "<a:br/>", R("cd", "i=\"1\""), R("ef"), "<a:endParaRPr sz=\"1200\"/>") + P(R("next")), Write(body));
        Assert.AreSame(body.Paragraphs[0], body.Paragraphs[0].EndProperties.Parent);
    }

    [TestMethod]
    public void MergeWithNext_AfterSplitBetweenItems_RestoresTheParagraph()
    {
        TextBody body = Read(s_source);

        _ = body.Paragraphs[0].SplitAt(3);
        body.Paragraphs[0].MergeWithNext();

        Assert.AreEqual(s_source, Write(body));
    }

    [TestMethod]
    public void MergeWithNext_WithoutANext_Throws()
    {
        TextBody body = Read(s_source);

        Assert.ThrowsExactly<InvalidOperationException>(() => body.Paragraphs[0].MergeWithNext());
        Assert.ThrowsExactly<InvalidOperationException>(() => new Paragraph().MergeWithNext());
    }

    [TestMethod]
    [DataRow(0, FormatSource.Neighbor, "<a:pPr lvl=\"1\"/>")]
    [DataRow(1, FormatSource.Neighbor, "<a:pPr lvl=\"1\"/>")]
    [DataRow(2, FormatSource.Neighbor, "<a:pPr lvl=\"2\"/>")]
    [DataRow(1, FormatSource.None, "")]
    public void InsertParagraph_TakesTheFormatOfItsNeighbor(int index, FormatSource source, string expected)
    {
        string[] paragraphs = [P("<a:pPr lvl=\"1\"/>", R("a")), P("<a:pPr lvl=\"2\"/>", R("b"))];
        TextBody body = Read(string.Concat(paragraphs));

        _ = body.InsertParagraph(index, "X", source);

        List<string> all = [.. paragraphs];
        all.Insert(index, P(expected, R("X")));
        Assert.AreEqual(string.Concat(all), Write(body));
    }

    [TestMethod]
    public void MoveParagraph_KeepsTheParagraph()
    {
        TextBody body = Read(P(R("a", "b=\"1\"")) + P(R("b")) + P(R("c")));

        body.MoveParagraph(0, 2);

        Assert.AreEqual(P(R("b")) + P(R("c")) + P(R("a", "b=\"1\"")), Write(body));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => body.MoveParagraph(0, 3));
    }

    [TestMethod]
    public void Levels_StayWithinZeroToEight()
    {
        TextBody body = Read(P(R("a")));
        Paragraph paragraph = body.Paragraphs[0];

        paragraph.DecreaseLevel();
        Assert.AreEqual(P(R("a")), Write(body));
        for (int level = 1; level <= 8; level++)
        {
            paragraph.IncreaseLevel();
            Assert.AreEqual(P("<a:pPr lvl=\"" + level + "\"/>", R("a")), Write(body));
        }

        paragraph.IncreaseLevel();
        Assert.AreEqual(8, paragraph.Level);
        for (int i = 0; i < 9; i++)
        {
            paragraph.DecreaseLevel();
        }

        Assert.AreEqual(P(R("a")), Write(body));
    }

    // Measured with PowerPoint 16.0: IndentLevel 1 to 2, 1 to 3 and back to 1 of a paragraph that declares marL="381000" indent="-127000".
    [TestMethod]
    public void Levels_ShiftADeclaredMarginAsPowerPointDoes()
    {
        TextBody body = Read(P("<a:pPr marL=\"381000\" indent=\"-127000\"/>", R("a")));
        Paragraph paragraph = body.Paragraphs[0];

        paragraph.IncreaseLevel();
        Assert.AreEqual(P("<a:pPr marL=\"838200\" lvl=\"1\" indent=\"-127000\"/>", R("a")), Write(body));
        paragraph.IncreaseLevel();
        Assert.AreEqual(P("<a:pPr marL=\"1295400\" lvl=\"2\" indent=\"-127000\"/>", R("a")), Write(body));
        paragraph.DecreaseLevel();
        paragraph.DecreaseLevel();
        Assert.AreEqual(P("<a:pPr marL=\"381000\" indent=\"-127000\"/>", R("a")), Write(body));

        paragraph.IncreaseLevel();
        paragraph.Properties.MarginLeft = new Length(100_000);
        paragraph.DecreaseLevel();
        Assert.AreEqual(0, paragraph.Properties.MarginLeft!.Value.Emu);
    }
}
