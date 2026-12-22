// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using PowerSharp.AgentInterface.History;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.RichText.EditFixture;

namespace PowerSharp.Tests.RichText;

/// <summary>Range formatting and clearing (T11.11.01, spec 11 FR-TXT-235, FR-TXT-236, section 6.6.4).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-235")]
[Requirement("FR-TXT-236")]
public sealed class RangeFormatTests
{
    private static readonly RunFormatPatch s_bold = new() { Bold = true };

    [TestMethod]
    public void Apply_InsideOneRun_SplitsAtBothEnds()
    {
        TextBody body = Read(P(R("abcde", "i=\"1\""), "<a:endParaRPr sz=\"1200\"/>"));

        body.GetRange(1, 3).ApplyRunFormat(s_bold);

        Assert.AreEqual(P(R("a", "i=\"1\""), R("bcd", "b=\"1\" i=\"1\""), R("e", "i=\"1\""), "<a:endParaRPr sz=\"1200\"/>"), Write(body));
    }

    [TestMethod]
    public void Apply_AcrossRunsAndParagraphs_PatchesBreaksFieldsAndCoveredParagraphMarks()
    {
        const string Field = "<a:fld id=\"{B6F15528-21DE-4FAA-801E-634DDDAF4B2B}\" type=\"slidenum\"><a:rPr/><a:t>7</a:t></a:fld>";
        TextBody body = Read(P(R("ab"), Field, "<a:br/>", R("cd")) + P() + P(R("ef"), "<a:endParaRPr sz=\"1100\"/>"));

        // "ab7\ncd\n\nef": from "b" to "e".
        body.GetRange(1, 8).ApplyRunFormat(s_bold);

        string field = "<a:fld id=\"{B6F15528-21DE-4FAA-801E-634DDDAF4B2B}\" type=\"slidenum\"><a:rPr b=\"1\"/><a:t>7</a:t></a:fld>";
        Assert.AreEqual(
            P(R("a"), R("b", "b=\"1\""), field, "<a:br><a:rPr b=\"1\"/></a:br>", R("cd", "b=\"1\""), "<a:endParaRPr b=\"1\"/>")
            + P("<a:endParaRPr b=\"1\"/>")
            + P(R("e", "b=\"1\""), R("f"), "<a:endParaRPr sz=\"1100\"/>"),
            Write(body));
    }

    [TestMethod]
    public void Apply_UpToTheEndOfTheText_PatchesTheLastParagraphMark()
    {
        TextBody body = Read(P(R("ab")));

        body.GetRange(1, 1).ApplyRunFormat(s_bold);

        Assert.AreEqual(P(R("a"), R("b", "b=\"1\""), "<a:endParaRPr b=\"1\"/>"), Write(body));
    }

    [TestMethod]
    public void Apply_EmptyRangeOrNoDifference_ChangesNothing()
    {
        using Presentation deck = LoadDeck(P(R("abc", "b=\"1\""), R("d")));
        TextBody body = BodyOf(deck);
        long version = deck.Version;

        body.GetRange(1, 0).ApplyRunFormat(new RunFormatPatch { Italic = true });
        body.GetRange(1, 1).ApplyRunFormat(s_bold);

        Assert.AreEqual(version, deck.Version);
        Assert.HasCount(2, body.Paragraphs[0].Items);
    }

    [TestMethod]
    public void Apply_AnInvalidValue_ChangesNothing()
    {
        TextBody body = Read(P(R("abc")));

        _ = Assert.ThrowsExactly<ArgumentException>(() => body.GetRange(1, 1).ApplyRunFormat(new RunFormatPatch { Bold = true, Language = "en_US" }));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => body.GetRange(1, 1).ApplyRunFormat(new RunFormatPatch { Size = Length.FromPoints(0.5) }));

        Assert.AreEqual(P(R("abc")), Write(body));
    }

    [TestMethod]
    public void Clear_RemovesTheListedValuesSoThatTheyInherit()
    {
        TextBody body = Read(P("<a:r><a:rPr sz=\"2000\" b=\"1\" i=\"1\"><a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill><a:latin typeface=\"Arial\"/></a:rPr><a:t>abcd</a:t></a:r>"));

        body.GetRange(1, 2).ClearRunFormat(ImmutableHashSet.Create(RunProperty.Size, RunProperty.Bold, RunProperty.Fill, RunProperty.Latin));

        string kept = "<a:r><a:rPr sz=\"2000\" b=\"1\" i=\"1\"><a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill><a:latin typeface=\"Arial\"/></a:rPr>";
        Assert.AreEqual(P(kept + "<a:t>a</a:t></a:r>", R("bc", "i=\"1\""), kept + "<a:t>d</a:t></a:r>"), Write(body));
    }

    [TestMethod]
    public void Apply_PatchClearAndValue_TheValueWins_AndIsOneUndoStep()
    {
        using Presentation deck = LoadDeck(P(R("abcd", "b=\"1\" i=\"1\"")) + P(R("ef")));
        PresentationHistory history = deck.EnableHistory(HistoryOptions.Default);
        TextBody body = BodyOf(deck);
        string before = Write(body);
        long version = deck.Version;

        body.GetRange(1, 5).ApplyRunFormat(new RunFormatPatch { Bold = false, Clear = ImmutableHashSet.Create(RunProperty.Bold, RunProperty.Italic) });

        Assert.AreEqual(version + 1, deck.Version);
        Assert.AreEqual(P(R("a", "b=\"1\" i=\"1\""), R("bcd", "b=\"0\""), "<a:endParaRPr b=\"0\"/>") + P(R("e", "b=\"0\""), R("f")), Write(body));
        _ = history.Undo();
        Assert.AreEqual(before, Write(body));
    }
}
