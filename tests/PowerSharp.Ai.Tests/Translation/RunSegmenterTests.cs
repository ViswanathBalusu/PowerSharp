// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Ai.Translation;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Translation;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-040")]
[Requirement("FR-AIS-180")]
public sealed class RunSegmenterTests
{
    [TestMethod]
    public void Add_FormattedRuns_HaveAMarkEach()
    {
        var paragraph = new Paragraph();
        _ = paragraph.AppendRun("Sales grew by ");
        Run bold = paragraph.AppendRun("12 %", new RunProperties { Bold = true });
        _ = paragraph.AppendRun(" this year.");

        TranslationSegment segment = new RunSegmenter().Add(paragraph)!;
        Assert.AreEqual("<r id=\"1\">Sales grew by </r><r id=\"2\">12 %</r><r id=\"3\"> this year.</r>", segment.Markup);
        Assert.AreSame(bold, segment.Marks[1].Items.Single());
        Assert.AreSame(paragraph, segment.Paragraph);
    }

    [TestMethod]
    public void Add_RunsThatDifferOnlyInProofingAndLanguage_AreOneMark()
    {
        var paragraph = new Paragraph();
        _ = paragraph.AppendRun("Quar", new RunProperties { Bold = true, Language = "en-US" });
        _ = paragraph.AppendRun("terl", new RunProperties { Bold = true, Language = "en-GB", SpellingError = true });
        _ = paragraph.AppendRun("y", new RunProperties { Bold = true, NoProof = true, Dirty = true });
        _ = paragraph.AppendRun(" report");

        TranslationSegment segment = new RunSegmenter().Add(paragraph)!;
        Assert.AreEqual("<r id=\"1\">Quarterly</r><r id=\"2\"> report</r>", segment.Markup);
        Assert.HasCount(3, segment.Marks[0].Items);
        Assert.HasCount(4, paragraph.Items, "The paragraph itself is as it was.");
    }

    [TestMethod]
    public void Add_FieldsAndBreaks_StayBetweenTheirRuns()
    {
        var paragraph = new Paragraph();
        _ = paragraph.AppendRun("Page ");
        var field = new TextField(FieldType.SlideNumber) { CachedText = "7" };
        paragraph.InsertItem(1, field);
        LineBreak line = paragraph.AppendLineBreak();
        _ = paragraph.AppendRun("of the plan");

        TranslationSegment segment = new RunSegmenter().Add(paragraph)!;
        Assert.AreEqual("<r id=\"1\">Page </r><f id=\"2\">7</f><br id=\"3\"/><r id=\"4\">of the plan</r>", segment.Markup);
        Assert.AreSame(field, segment.Marks[1].Items.Single());
        Assert.AreSame(line, segment.Marks[2].Items.Single());
        CollectionAssert.AreEqual(paragraph.Items.ToArray(), segment.Marks.SelectMany(static mark => mark.Items).ToArray(), "No item is lost.");
    }

    [TestMethod]
    public void Add_HyperlinkInASentence_HasItsOwnMark()
    {
        var paragraph = new Paragraph();
        _ = paragraph.AppendRun("See ");
        Run link = paragraph.AppendRun("the report", new RunProperties { ClickHyperlink = Hyperlink.ToUrl("https://example.com/report") });
        _ = paragraph.AppendRun(" for more");

        TranslationSegment segment = new RunSegmenter().Add(paragraph)!;
        Assert.HasCount(3, segment.Marks);
        Assert.AreSame(link, segment.Marks[1].Items.Single());
    }

    [TestMethod]
    public void Add_TextThatLooksLikeMarks_IsEscaped()
    {
        var paragraph = new Paragraph();
        _ = paragraph.AppendRun("a</r><r id=\"9\">b & c");
        Assert.AreEqual("<r id=\"1\">a&lt;/r&gt;&lt;r id=\"9\"&gt;b &amp; c</r>", new RunSegmenter().Add(paragraph)!.Markup);
    }

    [TestMethod]
    public void Add_SeveralParagraphs_NumbersThroughAndLeavesOutThoseWithoutWords()
    {
        var segmenter = new RunSegmenter();
        Assert.AreEqual(1, segmenter.Add(TextParagraph("One"))!.Id);
        Assert.IsNull(segmenter.Add(new Paragraph()));
        Assert.IsNull(segmenter.Add(TextParagraph("12.5 % - 2026")));
        TranslationSegment second = segmenter.Add(TextParagraph("二"))!;
        Assert.AreEqual(2, second.Id);
        Assert.AreEqual("<r id=\"2\">二</r>", second.Markup, "No number is there twice, so that a run that comes back in another paragraph is noticed.");
        Assert.HasCount(2, segmenter.Segments);
    }

    private static Paragraph TextParagraph(string text)
    {
        var paragraph = new Paragraph();
        _ = paragraph.AppendRun(text);
        return paragraph;
    }
}
