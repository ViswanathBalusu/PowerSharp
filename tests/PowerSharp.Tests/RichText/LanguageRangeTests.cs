// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.RichText.EditFixture;

namespace PowerSharp.Tests.RichText;

/// <summary>Setting languages and no-proof on ranges (T11.09.02, spec 11 FR-TXT-211 and FR-TXT-213).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-211")]
[Requirement("FR-TXT-213")]
public sealed class LanguageRangeTests
{
    [TestMethod]
    public void SetLanguage_PartOfARun_LeavesTheParagraphMark()
    {
        TextBody body = Read(P(R("abcd"), "<a:br/>", R("e")));

        body.GetRange(1, 2).SetLanguage("de-DE");

        Assert.AreEqual(P(R("a"), R("bc", "lang=\"de-DE\""), R("d"), "<a:br/>", R("e")), Write(body));
    }

    [TestMethod]
    public void SetLanguage_WholeParagraphs_SetsTheMarksAndTheAlternate()
    {
        TextBody body = Read(P(R("ab"), "<a:br/>") + P(R("cd")));

        body.GetRange(0, 6).SetLanguage("de-DE", "en-US");

        const string Tags = "lang=\"de-DE\" altLang=\"en-US\"";
        Assert.AreEqual(
            P(R("ab", Tags), "<a:br><a:rPr " + Tags + "/></a:br>", "<a:endParaRPr " + Tags + "/>") + P(R("cd", Tags), "<a:endParaRPr " + Tags + "/>"),
            Write(body));
    }

    [TestMethod]
    public void SetNoProof_CoveringASeparator_SetsThatParagraphMarkOnly()
    {
        TextBody body = Read(P(R("ab")) + P(R("cd")));

        body.GetRange(2, 1).SetNoProof();

        Assert.AreEqual(P(R("ab"), "<a:endParaRPr noProof=\"1\"/>") + P(R("cd")), Write(body));
    }

    [TestMethod]
    public void MalformedTag_Throws()
    {
        TextBody body = Read(P(R("ab")));

        _ = Assert.ThrowsExactly<ArgumentException>(() => body.GetRange(0, 1).SetLanguage("en_US"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => body.GetRange(0, 1).SetLanguage("en-US", ""));

        Assert.AreEqual(P(R("ab")), Write(body));
    }
}
