// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.RichText.EditFixture;

namespace PowerSharp.Tests.RichText;
/// <summary>Inserting text and replacing the text of a range (T11.10.03, spec 11 section 6.6.2).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-232")]
[Requirement("FR-TXT-233")]
public sealed class InsertTextTests
{
    private const string Field = "<a:fld id=\"{B6F15528-21DE-4FAA-801E-634DDDAF4B2B}\" type=\"slidenum\"><a:rPr i=\"1\"/><a:t>7</a:t></a:fld>";

    [TestMethod]
    [DataRow(0, "XaaBB", DisplayName = "at the start of a paragraph: like the first run")]
    [DataRow(1, "aXaBB", DisplayName = "inside a run")]
    [DataRow(2, "aaXBB", DisplayName = "between two runs: like the one in front")]
    public void SetText_AtAnEmptyRange_JoinsTheRunItIsFormattedLike(int offset, string expected)
    {
        TextBody body = Read(P(R("aa", "b=\"1\""), R("BB", "i=\"1\"")));

        body.GetRange(offset, 0).SetText("X");

        Assert.AreEqual(P(R(expected[..3], "b=\"1\""), R("BB", "i=\"1\"")), Write(body));
        Assert.AreEqual(expected, AgentText.GetText(body));
    }

    [TestMethod]
    public void SetText_AtTheEnd_JoinsTheLastRun()
    {
        TextBody body = Read(P(R("aa", "b=\"1\""), R("BB", "i=\"1\"")));

        body.GetRange(4, 0).SetText("X");

        Assert.AreEqual(P(R("aa", "b=\"1\""), R("BBX", "i=\"1\"")), Write(body));
    }

    [TestMethod]
    public void SetText_InAnEmptyParagraph_UsesTheEndOfParagraphFormat()
    {
        TextBody body = Read(P(R("a", "b=\"1\"")) + P("<a:endParaRPr sz=\"1100\"/>"));

        body.GetRange(2, 0).SetText("X");

        Assert.AreEqual(P(R("a", "b=\"1\"")) + P(R("X", "sz=\"1100\""), "<a:endParaRPr sz=\"1100\"/>"), Write(body));
    }

    [TestMethod]
    public void SetText_BehindAField_IsANewRunWithTheFormatOfTheField()
    {
        TextBody body = Read(P(Field, R("a", "b=\"1\"")));

        body.GetRange(1, 0).SetText("X");

        Assert.AreEqual(P(Field, R("X", "i=\"1\""), R("a", "b=\"1\"")), Write(body));
    }

    [TestMethod]
    public void SetText_BehindABreakWithTheFormatOfTheNextRun_JoinsThatRun()
    {
        TextBody body = Read(P(R("a", "b=\"1\""), "<a:br><a:rPr i=\"1\"/></a:br>", R("b", "i=\"1\"")));

        body.GetRange(2, 0).SetText("X");

        Assert.AreEqual(P(R("a", "b=\"1\""), "<a:br><a:rPr i=\"1\"/></a:br>", R("Xb", "i=\"1\"")), Write(body));
    }

    [TestMethod]
    [DataRow(1, "aXb{l|}c.")]
    [DataRow(2, "ab{l|}Xc.", DisplayName = "behind a link: the link does not grow")]
    [DataRow(3, "ab{l|}cX.")]
    [DataRow(0, "X.ab{l|}c.", DisplayName = "in front of a link")]
    public void SetText_NextToALink_CarriesItOnlyInside(int offset, string expected)
    {
        TextBody body = Read(P(R("abc")));
        body.GetRange(0, 2).SetHyperlink(Link("l"));

        body.GetRange(offset, 0).SetText("X");

        Assert.AreEqual(expected, Links(body));
    }

    [TestMethod]
    public void SetText_BetweenTwoRunsWithTheSameLink_CarriesIt()
    {
        TextBody same = Read(P(R("a", "b=\"1\""), R("b")));
        same.GetRange(0, 2).SetHyperlink(Link("l"));
        TextBody different = Read(P(R("a", "b=\"1\""), R("b")));
        different.GetRange(0, 1).SetHyperlink(Link("l"));
        different.GetRange(1, 1).SetHyperlink(Link("m"));

        same.GetRange(1, 0).SetText("X");
        different.GetRange(1, 0).SetText("X");

        Assert.AreEqual("aX{l|}b{l|}", Links(same));
        Assert.AreEqual("a{l|}X.b{m|}", Links(different));
    }

    [TestMethod]
    public void SetText_OverARange_IsFormattedLikeItsStart()
    {
        TextBody body = Read(P(R("abc", "b=\"1\""), R("def", "i=\"1\"")));

        body.GetRange(1, 4).SetText("X");

        Assert.AreEqual(P(R("aX", "b=\"1\""), R("f", "i=\"1\"")), Write(body));
    }

    [TestMethod]
    public void SetText_OverWholeRuns_KeepsTheFormatAndLinkOfTheFirst()
    {
        TextBody body = Read(P(R("abc", "b=\"1\""), R("def", "i=\"1\"")));
        body.GetRange(0, 3).SetHyperlink(Link("l"));

        body.GetRange(0, 6).SetText("X");

        Assert.AreEqual("X{l|}", Links(body));
        Assert.IsTrue(((Run)body.Paragraphs[0].Items[0]).Properties.Bold);
    }

    [TestMethod]
    public void SetText_OverAField_WritesARunWithItsFormat()
    {
        TextBody body = Read(P(R("a"), Field, R("b")));

        body.GetRange(1, 1).SetText("X");

        Assert.AreEqual(P(R("a"), R("X", "i=\"1\""), R("b")), Write(body));
    }

    [TestMethod]
    public void SetText_AcrossParagraphs_JoinsThem()
    {
        TextBody body = Read(P("<a:pPr lvl=\"1\"/>", R("abc", "b=\"1\""), "<a:endParaRPr sz=\"1100\"/>") + P(R("mid")) + P("<a:pPr lvl=\"2\"/>", R("def", "i=\"1\""), "<a:endParaRPr sz=\"1200\"/>"));

        body.GetRange(2, 7).SetText("X");

        Assert.AreEqual(P("<a:pPr lvl=\"1\"/>", R("abX", "b=\"1\""), R("ef", "i=\"1\""), "<a:endParaRPr sz=\"1200\"/>"), Write(body));
    }

    [TestMethod]
    public void SetText_WithSeveralParagraphs_SplitsTheParagraph()
    {
        const string Properties = "<a:pPr lvl=\"1\"/>";
        const string End = "<a:endParaRPr sz=\"1100\"/>";
        TextBody body = Read(P(Properties, R("ab", "b=\"1\""), End));

        body.GetRange(1, 0).SetText("1\n2\v3\n4");

        Assert.AreEqual(
            P(Properties, R("a1", "b=\"1\""), End) + P(Properties, R("2", "b=\"1\""), "<a:br><a:rPr b=\"1\"/></a:br>", R("3", "b=\"1\""), End) + P(Properties, R("4b", "b=\"1\""), End),
            Write(body));
    }

    [TestMethod]
    public void SetText_WithAParagraphSeparatorOnly_SplitsTheParagraph()
    {
        TextBody body = Read(P(R("ab", "b=\"1\"")));

        body.GetRange(2, 0).SetText("\n");
        body.GetRange(0, 0).SetText("\n");

        Assert.AreEqual(P() + P(R("ab", "b=\"1\"")) + P(), Write(body));
    }

    [TestMethod]
    public void SetText_Empty_Deletes()
    {
        TextBody body = Read(P(R("abc", "b=\"1\"")));

        body.GetRange(0, 1).SetText(string.Empty);
        body.GetRange(0, 0).SetText(string.Empty);

        Assert.AreEqual(P(R("bc", "b=\"1\"")), Write(body));
    }

    [TestMethod]
    [Requirement("FR-TXT-212")]
    public void SetText_InsideARun_DropsItsProofingMarksOnly()
    {
        TextBody body = Read(P(R("ab", "b=\"1\" err=\"1\""), R("cd", "dirty=\"0\"")));

        body.GetRange(1, 0).SetText("X");

        Assert.AreEqual(P(R("aXb", "b=\"1\""), R("cd", "dirty=\"0\"")), Write(body));
    }

    [TestMethod]
    public void SetText_WithAnInvalidCharacter_ChangesNothing()
    {
        TextBody body = Read(P(R("abc")));
        TextRange range = body.GetRange(0, 2);

        Assert.ThrowsExactly<ArgumentException>(() => range.SetText("a\u0002"));
        Assert.ThrowsExactly<ArgumentNullException>(() => range.SetText(null!));

        Assert.AreEqual("ab", range.Text);
    }

    [TestMethod]
    [Requirement("FR-TXT-340")]
    public void SetText_IntoAFullRun_StartsANewRun()
    {
        TextBody body = Read(P(R("a", "b=\"1\"")));
        body.SetText(new string('a', TextLimits.MaxRunLength));

        body.GetRange(0, 0).SetText("X");

        Assert.HasCount(2, body.Paragraphs[0].Items);
        Assert.AreEqual("X", ((Run)body.Paragraphs[0].Items[0]).Text);
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => body.GetRange(0, 0).SetText(new string('a', TextLimits.MaxRunLength + 1)));
    }
}
