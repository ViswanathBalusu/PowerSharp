// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.RichText.EditFixture;

namespace PowerSharp.Tests.RichText;
/// <summary>Deleting the text of a range (T11.10.04, spec 11 section 6.6.3).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-234")]
public sealed class DeleteTextTests
{
    private const string First = "<a:pPr lvl=\"1\"/>";
    private const string Last = "<a:pPr lvl=\"2\"/>";
    private const string EndOfFirst = "<a:endParaRPr sz=\"1100\"/>";
    private const string EndOfLast = "<a:endParaRPr sz=\"1200\"/>";

    private static readonly string s_three = P(First, R("abc", "b=\"1\""), EndOfFirst) + P(R("mid")) + P(Last, R("def", "i=\"1\""), EndOfLast);

    private static string Delete(string paragraphs, int start, int length)
    {
        TextBody body = Read(paragraphs);
        string text = AgentText.GetText(body);
        body.GetRange(start, length).Delete();
        Assert.AreEqual(text.Remove(start, length), AgentText.GetText(body));
        return Write(body);
    }

    [TestMethod]
    public void Delete_InsideARun_KeepsTheRun()
    {
        Assert.AreEqual(P(R("ad", "b=\"1\"")), Delete(P(R("abcd", "b=\"1\"")), 1, 2));
    }

    [TestMethod]
    public void Delete_AcrossRuns_RemovesTheCoveredItems()
    {
        string paragraph = P(R("ab", "b=\"1\""), "<a:br/>", R(string.Empty), R("cd"), R("ef", "i=\"1\""));

        Assert.AreEqual(P(R("a", "b=\"1\""), R("f", "i=\"1\"")), Delete(paragraph, 1, 5));
        Assert.AreEqual(P(R("ab", "b=\"1\""), "<a:br/>", R(string.Empty), R("ef", "i=\"1\"")), Delete(paragraph, 3, 2));
    }

    [TestMethod]
    public void Delete_AParagraphMark_JoinsTwoParagraphs()
    {
        Assert.AreEqual(P(First, R("abc", "b=\"1\""), R("mid")) + P(Last, R("def", "i=\"1\""), EndOfLast), Delete(s_three, 3, 1));
    }

    [TestMethod]
    public void Delete_AcrossTwoParagraphs_KeepsTheFirstPropertiesAndTheLastEnd()
    {
        Assert.AreEqual(P(R("mi"), R("ef", "i=\"1\""), EndOfLast), Delete(P(R("mid")) + P(Last, R("def", "i=\"1\""), EndOfLast), 2, 3));
    }

    [TestMethod]
    public void Delete_AcrossThreeParagraphs_RemovesTheMiddleOne()
    {
        Assert.AreEqual(P(First, R("ab", "b=\"1\""), R("ef", "i=\"1\""), EndOfLast), Delete(s_three, 2, 7));
    }

    [TestMethod]
    public void Delete_TheWholeBody_KeepsOneParagraph()
    {
        Assert.AreEqual(P(First, EndOfLast), Delete(s_three, 0, 11));
    }

    [TestMethod]
    public void Delete_OneWholeParagraphOfText_KeepsTheParagraph()
    {
        Assert.AreEqual(P(First, EndOfFirst) + P(R("mid")) + P(Last, R("def", "i=\"1\""), EndOfLast), Delete(s_three, 0, 3));
    }

    [TestMethod]
    public void Delete_AnEmptyRange_ChangesNothing()
    {
        TextBody body = Read(s_three);
        TextRange range = body.GetRange(2, 0);

        range.Delete();

        Assert.AreEqual(s_three, Write(body));
        Assert.AreEqual(string.Empty, range.Text);
    }

    [TestMethod]
    [Requirement("FR-TXT-340")]
    public void Delete_ThatWouldJoinTooManyItems_ChangesNothing()
    {
        TextBody body = Read(P(R("a")) + P(R("b")));
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            paragraph.Text = new string('\v', 60_000);
        }

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => body.GetRange(60_000, 1).Delete());

        Assert.HasCount(2, body.Paragraphs);
        Assert.HasCount(60_000, body.Paragraphs[0].Items);
        body.GetRange(0, 60_001).Delete();
        Assert.HasCount(1, body.Paragraphs);
        Assert.HasCount(60_000, body.Paragraphs[0].Items);
    }
}
