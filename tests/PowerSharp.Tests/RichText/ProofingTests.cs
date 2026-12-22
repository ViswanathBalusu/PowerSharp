// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.RichText.EditFixture;

namespace PowerSharp.Tests.RichText;

/// <summary>T11.09.03: proofing maintenance on edits (spec 11 FR-TXT-212 and FR-TXT-214).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-212")]
[Requirement("FR-TXT-214")]
public sealed class ProofingTests
{
    private const string Extension = "<a:extLst><a:ext uri=\"{AAAAAAAA-0000-0000-0000-000000000001}\"><x:thing v=\"1\"/></a:ext></a:extLst>";

    [TestMethod]
    public void NewRunText_RemovesErrAndDirty_AsOneChange()
    {
        using Presentation deck = LoadDeck(P(R("teh", "lang=\"en-US\" dirty=\"0\" err=\"1\"")));
        var run = (Run)BodyOf(deck).Paragraphs[0].Items[0];
        Assert.IsTrue(run.Properties.SpellingError);
        long version = deck.Version;

        run.Text = "the";

        Assert.AreEqual(version + 1, deck.Version);
        Assert.IsNull(run.Properties.Dirty);
        Assert.IsNull(run.Properties.SpellingError);
        Assert.AreEqual("en-US", run.Properties.Language);
    }

    [TestMethod]
    public void TheSameText_KeepsTheMarks()
    {
        TextBody body = Read(P(R("teh", "err=\"1\"")));

        ((Run)body.Paragraphs[0].Items[0]).Text = "teh";

        Assert.AreEqual(P(R("teh", "err=\"1\"")), Write(body));
    }

    [TestMethod]
    public void Splitting_CopiesEverythingToBothHalves_ExceptTheBookmark()
    {
        TextBody body = Read(P("<a:r><a:rPr lang=\"en-US\" dirty=\"0\" err=\"1\" bmk=\"m\">" + Extension + "</a:rPr><a:t>abcd</a:t></a:r>"));

        _ = body.Paragraphs[0].SplitAt(2);

        var left = (Run)body.Paragraphs[0].Items[0];
        var right = (Run)body.Paragraphs[1].Items[0];
        foreach (Run half in new[] { left, right })
        {
            Assert.AreEqual(false, half.Properties.Dirty);
            Assert.AreEqual(true, half.Properties.SpellingError);
            Assert.AreEqual("en-US", half.Properties.Language);
            Assert.HasCount(1, half.Properties.Preserved);
        }

        Assert.AreEqual("m", left.Properties.Bookmark);
        Assert.IsNull(right.Properties.Bookmark);
    }
}
