// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.RichText;
using static PowerSharp.Tests.RichText.EditFixture;

#pragma warning disable CA1861 // Expected values read best where they are asserted.

using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText;

[TestClass]
[Requirement("FR-TXT-270")]
[Requirement("FR-TXT-272")]
[Requirement("FR-TXT-275")]
public sealed class RunNormalizerTests
{
    private const string Field = "<a:fld id=\"{B6F15528-21DE-4FAA-801E-634DDDAF4B2B}\" type=\"slidenum\"><a:t>7</a:t></a:fld>";

    [TestMethod]
    public void EqualRunsJoinIntoTheFirstAndEmptyRunsGo()
    {
        TextBody body = Read(P(R("ab", "b=\"1\""), R("", "i=\"1\""), R("cd", "b=\"1\""), R("e"), R("f")));

        RunNormalizationResult result = body.NormalizeRuns();

        Assert.AreEqual(new RunNormalizationResult(2, 1), result);
        Assert.AreEqual(P(R("abcd", "b=\"1\""), R("ef")), Write(body));
        Assert.AreEqual(new RunNormalizationResult(0, 0), body.NormalizeRuns());
    }

    [TestMethod]
    public void RunsNeverJoinAcrossBreaksAndFields()
    {
        TextBody body = Read(P(R("a"), "<a:br/>", R("b"), Field, R("c")));
        string before = Write(body);

        Assert.AreEqual(new RunNormalizationResult(0, 0), body.NormalizeRuns());
        Assert.AreEqual(before, Write(body));
    }

    [TestMethod]
    public void ProofingMarksDoNotCountButLanguageDoes()
    {
        TextBody body = Read(P(R("a", "lang=\"en-US\" dirty=\"0\""), R("b", "lang=\"en-US\" err=\"1\""), R("c", "lang=\"de-DE\"")));

        Assert.AreEqual(1, body.NormalizeRuns().Merged);
        CollectionAssert.AreEqual(new[] { "ab", "c" }, body.Paragraphs[0].Items.Cast<Run>().Select(static run => run.Text).ToArray());
    }

    [TestMethod]
    public void TheCallerChoosesWhatDoesNotCount()
    {
        var strict = new RunNormalizationOptions { IgnoredProperties = [] };
        var loose = new RunNormalizationOptions { IgnoredProperties = [nameof(RunProperties.Bold)] };

        Assert.AreEqual(0, Read(P(R("a", "dirty=\"0\""), R("b"))).NormalizeRuns(strict).Merged);
        Assert.AreEqual(1, Read(P(R("a", "b=\"1\""), R("b"))).NormalizeRuns(loose).Merged);
        _ = Assert.ThrowsExactly<System.ArgumentException>(static () => new RunNormalizationOptions { IgnoredProperties = ["Colour"] }.Validate());
    }

    [TestMethod]
    public void EquivalentEffectiveRunsJoinOnlyWhenAskedAndKeepTheFirstDeclarations()
    {
        // 18 pt is what a shape text inherits, so declaring it changes nothing that shows.
        string paragraphs = P(R("a", "sz=\"1800\""), R("b"));
        using Presentation deck = LoadDeck(paragraphs);

        Assert.AreEqual(0, BodyOf(deck).NormalizeRuns().Merged);
        Assert.AreEqual(1, BodyOf(deck).NormalizeRuns(new RunNormalizationOptions { MergeEquivalentEffective = true }).Merged);
        Assert.AreEqual(P(R("ab", "sz=\"1800\"")), Write(BodyOf(deck)));
    }

    [TestMethod]
    public void ShapesPagesAndPresentationsAreNormalizedAsOneChange()
    {
        using Presentation deck = LoadDeck(P(R("a"), R("b")));
        using Presentation other = LoadDeck(P(R("a"), R("b")));
        long version = deck.Version;

        Assert.AreEqual(1, deck.NormalizeRuns().Merged);
        Assert.AreEqual(version + 1, deck.Version);
        Assert.AreEqual(1, other.Slides[0].NormalizeRuns().Merged);
        Assert.AreEqual(0, other.Slides[0].Shapes.Shapes[0].NormalizeRuns().Merged);
    }
}
