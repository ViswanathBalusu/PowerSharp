// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.RichText.EditFixture;

namespace PowerSharp.Tests.RichText;
/// <summary>Setting the text of bodies and paragraphs over the formatting they have (T11.10.01, spec 11 section 6.6.1).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-230")]
[Requirement("FR-TXT-231")]
public sealed class SetTextTests
{
    private const string First = "<a:pPr lvl=\"1\"/>";
    private const string Second = "<a:pPr algn=\"ctr\"/>";

    private static readonly string s_two =
        P(First, R("one", "b=\"1\""), R("more", "i=\"1\""), "<a:endParaRPr sz=\"1100\"/>") + P(Second, R("two", "u=\"sng\""), "<a:endParaRPr sz=\"1200\"/>");

    [TestMethod]
    public void SetText_WithAsManyParagraphs_KeepsEachFormat()
    {
        TextBody body = Read(s_two);
        Paragraph first = body.Paragraphs[0];

        body.SetText("a\nb");

        Assert.AreEqual(
            P(First, R("a", "b=\"1\""), "<a:endParaRPr sz=\"1100\"/>") + P(Second, R("b", "u=\"sng\""), "<a:endParaRPr sz=\"1200\"/>"), Write(body));
        Assert.AreSame(first, body.Paragraphs[0]);
    }

    [TestMethod]
    public void SetText_WithMoreParagraphs_FormatsThemLikeTheLast()
    {
        TextBody body = Read(s_two);

        body.SetText("a\r\nb\rc\u2029d");

        string like = "<a:endParaRPr sz=\"1200\"/>";
        Assert.AreEqual(
            P(First, R("a", "b=\"1\""), "<a:endParaRPr sz=\"1100\"/>") + P(Second, R("b", "u=\"sng\""), like) + P(Second, R("c", "u=\"sng\""), like) + P(Second, R("d", "u=\"sng\""), like),
            Write(body));
    }

    [TestMethod]
    public void SetText_WithFewerParagraphs_RemovesTheOthers()
    {
        TextBody body = Read(s_two);

        body.SetText("a");

        Assert.AreEqual(P(First, R("a", "b=\"1\""), "<a:endParaRPr sz=\"1100\"/>"), Write(body));
    }

    [TestMethod]
    [DataRow("a\u000Bb")]
    [DataRow("a\u2028b")]
    public void SetText_WithALineSeparator_WritesABreakWithTheRunFormat(string text)
    {
        TextBody body = Read(s_two);

        body.SetText(text);

        Assert.AreEqual(P(First, R("a", "b=\"1\""), "<a:br><a:rPr b=\"1\"/></a:br>", R("b", "b=\"1\""), "<a:endParaRPr sz=\"1100\"/>"), Write(body));
    }

    [TestMethod]
    public void SetText_WithBreaksAtTheEnds_WritesNoEmptyRuns()
    {
        TextBody body = Read(P(R("x", "b=\"1\"")));

        body.SetText("\va\v\vb\v");

        const string Break = "<a:br><a:rPr b=\"1\"/></a:br>";
        Assert.AreEqual(P(Break, R("a", "b=\"1\""), Break, Break, R("b", "b=\"1\""), Break), Write(body));
    }

    [TestMethod]
    public void SetText_Empty_LeavesOneEmptyParagraphWithTheFormatOfTheFirst()
    {
        TextBody body = Read(s_two);

        body.SetText(string.Empty);

        Assert.AreEqual(P(First, "<a:endParaRPr sz=\"1100\"/>"), Write(body));
    }

    [TestMethod]
    public void SetText_WithEmptyLines_WritesEmptyParagraphs()
    {
        TextBody body = Read(P(R("x")));

        body.SetText("\n\na\n");

        Assert.AreEqual(P() + P() + P(R("a")) + P(), Write(body));
    }

    [TestMethod]
    public void SetText_ClearFormatting_DeclaresNothing()
    {
        TextBody body = Read(s_two);

        body.SetText("a\vb\nc", TextSetMode.ClearFormatting);

        Assert.AreEqual(P(R("a"), "<a:br/>", R("b")) + P(R("c")), Write(body));
    }

    [TestMethod]
    public void SetText_OnAParagraphWithoutARun_UsesTheEndOfParagraphFormat()
    {
        TextBody body = Read(P("<a:endParaRPr sz=\"1100\"/>"));

        body.SetText("a\nb");

        string expected = P(R("a", "sz=\"1100\""), "<a:endParaRPr sz=\"1100\"/>");
        Assert.AreEqual(expected + expected.Replace(">a<", ">b<", StringComparison.Ordinal), Write(body));
    }

    [TestMethod]
    public void SetText_ReplacesFieldsAndTakesTheFormatOfTheFirstRunWithText()
    {
        TextBody body = Read(P("<a:fld id=\"{B6F15528-21DE-4FAA-801E-634DDDAF4B2B}\" type=\"slidenum\"><a:rPr b=\"1\"/><a:t>7</a:t></a:fld>", R(string.Empty, "sz=\"900\""), R("x", "i=\"1\"")));

        body.SetText("a");

        Assert.AreEqual(P(R("a", "i=\"1\"")), Write(body));
    }

    [TestMethod]
    [Requirement("FR-TXT-212")]
    public void SetText_DropsTheProofingMarksAndGivesABookmarkOnce()
    {
        TextBody body = Read(P(R("wrogn", "b=\"1\" dirty=\"0\" err=\"1\" bmk=\"m\"")));

        body.SetText("a\nb");

        Assert.AreEqual(P(R("a", "b=\"1\" bmk=\"m\"")) + P(R("b", "b=\"1\"")), Write(body));
    }

    [TestMethod]
    public void SetText_WithTheSameText_ChangesNothing()
    {
        TextBody body = Read(P(R("abc", "b=\"1\" err=\"1\"")));
        string before = Write(body);

        body.SetText("abc");

        Assert.AreEqual(before, Write(body));
    }

    [TestMethod]
    public void SetText_WithAnInvalidCharacter_NamesItsIndexAndChangesNothing()
    {
        TextBody body = Read(s_two);
        string before = Write(body);

        ArgumentException control = Assert.ThrowsExactly<ArgumentException>(() => body.SetText("a\n\vb\u0001c"));
        ArgumentException surrogate = Assert.ThrowsExactly<ArgumentException>(() => body.SetText("a\n\uD83D\nc"));

        Assert.Contains("4", control.Message);
        Assert.Contains("2", surrogate.Message);
        Assert.ThrowsExactly<ArgumentNullException>(() => body.SetText(null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => body.SetText("a", (TextSetMode)7));
        Assert.AreEqual(before, Write(body));
    }

    [TestMethod]
    [Requirement("FR-TXT-340")]
    public void SetText_OverALimit_ChangesNothing()
    {
        TextBody body = Read(s_two);
        string before = Write(body);

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => body.SetText(new string('\n', TextLimits.MaxParagraphsPerBody)));
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => body.SetText(new string('a', TextLimits.MaxRunLength + 1)));
        Assert.AreEqual(before, Write(body));
    }

    [TestMethod]
    public void ParagraphText_Set_KeepsTheFormatOfTheFirstRun()
    {
        TextBody body = Read(s_two);

        body.Paragraphs[0].Text = "a\vb";

        Assert.AreEqual("a\nb", body.Paragraphs[0].Text);
        Assert.AreEqual(
            P(First, R("a", "b=\"1\""), "<a:br><a:rPr b=\"1\"/></a:br>", R("b", "b=\"1\""), "<a:endParaRPr sz=\"1100\"/>") + P(Second, R("two", "u=\"sng\""), "<a:endParaRPr sz=\"1200\"/>"),
            Write(body));
    }

    [TestMethod]
    public void ParagraphText_SetOnAnEmptyRun_KeepsItsFormat()
    {
        TextBody body = Read(P(R(string.Empty, "b=\"1\""), "<a:endParaRPr sz=\"1100\"/>"));

        body.Paragraphs[0].Text = "a";

        Assert.AreEqual(P(R("a", "b=\"1\""), "<a:endParaRPr sz=\"1100\"/>"), Write(body));
    }

    [TestMethod]
    [DataRow("a\nb")]
    [DataRow("a\rb")]
    [DataRow("a\u2029b")]
    public void ParagraphText_SetWithAParagraphSeparator_Throws(string text)
    {
        TextBody body = Read(s_two);
        string before = Write(body);

        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => body.Paragraphs[0].Text = text);

        Assert.Contains("1", error.Message);
        Assert.AreEqual(before, Write(body));
    }

    [TestMethod]
    public void ParagraphText_OfADetachedParagraph_CanBeSet()
    {
        var paragraph = new Paragraph();
        _ = paragraph.AppendRun("abc");

        paragraph.Text = "x";

        Assert.AreEqual("x", paragraph.Text);
        Assert.HasCount(1, paragraph.Items);
    }
}
