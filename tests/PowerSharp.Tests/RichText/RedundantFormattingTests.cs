// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.RichText;
using static PowerSharp.Tests.RichText.EditFixture;

using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText;

[TestClass]
[Requirement("FR-TXT-147")]
public sealed class RedundantFormattingTests
{
    [TestMethod]
    public void DeclarationsThatRepeatTheInheritedValueAreRemovedAndOthersStay()
    {
        // A shape text inherits 18 pt, upright, left aligned.
        using Presentation deck = LoadDeck("<a:p><a:pPr algn=\"l\"/><a:r><a:rPr sz=\"1800\" b=\"1\" i=\"0\"/><a:t>x</a:t></a:r></a:p>");

        int removed = BodyOf(deck).RemoveRedundantFormatting();

        Assert.AreEqual(3, removed, Write(BodyOf(deck)));
        Run run = BodyOf(deck).Paragraphs[0].Items.Cast<Run>().Single();
        Assert.IsNull(run.Properties.Size);
        Assert.IsNull(run.Properties.Italic);
        Assert.IsTrue(run.Properties.Bold);
        Assert.IsNull(BodyOf(deck).Paragraphs[0].Properties.Alignment);
        Assert.AreEqual(0, deck.RemoveRedundantFormatting());
    }

    [TestMethod]
    public void EveryCharacterLooksAsBefore()
    {
        using Presentation deck = LoadDeck(
            "<a:p><a:pPr lvl=\"1\" marL=\"457200\" indent=\"0\"/><a:r><a:rPr sz=\"1800\" u=\"none\" strike=\"noStrike\"/><a:t>a</a:t></a:r>"
            + "<a:r><a:rPr sz=\"2400\" b=\"0\"/><a:t>b</a:t></a:r><a:br><a:rPr sz=\"1800\"/></a:br></a:p>");
        Paragraph paragraph = BodyOf(deck).Paragraphs[0];
        EffectiveRunProperties?[] runs = paragraph.Items.Select(static item => item switch { Run run => run.GetEffective(), LineBreak line => line.GetEffective(), _ => null }).ToArray();
        EffectiveParagraphProperties before = paragraph.GetEffective();

        Assert.IsGreaterThan(0, deck.Slides[0].RemoveRedundantFormatting());

        paragraph = BodyOf(deck).Paragraphs[0];
        Assert.AreEqual(before.ToString(), paragraph.GetEffective().ToString());
        Assert.AreEqual(before, paragraph.GetEffective());
        CollectionAssert.AreEqual(runs, paragraph.Items.Select(static item => item switch { Run run => run.GetEffective(), LineBreak line => line.GetEffective(), _ => null }).ToArray());
    }
}
