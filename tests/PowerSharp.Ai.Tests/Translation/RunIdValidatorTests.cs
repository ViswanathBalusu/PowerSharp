// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Ai.Translation;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Translation;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-041")]
public sealed class RunIdValidatorTests
{
    [TestMethod]
    public void Read_EveryMarkOnce_GivesTheTextsInTheNewOrder()
    {
        IReadOnlyList<string> errors = RunIdValidator.Read(Segment(), "<r id=\"3\">des Plans</r> <r id=\"1\">Seite &amp; &lt;Teil&gt; </r><f id=\"2\">8</f>\n<br id=\"4\"/>", out IReadOnlyList<TranslatedMark> marks);
        Assert.IsEmpty(errors);
        Assert.AreEqual("3 1 2 4", string.Join(' ', marks.Select(static mark => mark.Mark.Id)));
        Assert.AreEqual("des Plans |Seite & <Teil> ||", string.Join('|', marks.Select(static mark => mark.Text)), "The text of a field is not the model's.");
    }

    [TestMethod]
    public void Read_TheMarkupItself_IsAccepted()
    {
        TranslationSegment segment = Segment();
        Assert.IsEmpty(RunIdValidator.Read(segment, segment.Markup, out IReadOnlyList<TranslatedMark> marks));
        CollectionAssert.AreEqual(segment.Marks.ToArray(), marks.Select(static mark => mark.Mark).ToArray());
        Assert.AreEqual("Page ", marks[0].Text);
    }

    [TestMethod]
    [DataRow("<r id=\"1\">a</r><f id=\"2\"/><r id=\"3\">b</r>", "the mark 4 is missing")]
    [DataRow("<r id=\"1\">a</r><f id=\"2\"/><r id=\"3\">b</r><r id=\"3\">c</r><br id=\"4\"/>", "the mark 3 is there more than once")]
    [DataRow("<r id=\"1\">a</r><f id=\"2\"/><r id=\"3\">b</r><br id=\"4\"/><r id=\"5\">c</r>", "the mark 5 does not belong")]
    [DataRow("<r id=\"1\">a</r><r id=\"2\">7</r><r id=\"3\">b</r><br id=\"4\"/>", "the mark 2 must be a <f>")]
    [DataRow("<r id=\"1\">a</r> and <f id=\"2\"/><r id=\"3\">b</r><br id=\"4\"/>", "text outside")]
    [DataRow("<r id=\"1\">a<f id=\"2\"/></r><r id=\"3\">b</r><br id=\"4\"/>", "text outside")]
    [DataRow("<r id=\"1\">a", "not closed")]
    [DataRow("<r id=\"1\">a\nb</r><f id=\"2\"/><r id=\"3\">b</r><br id=\"4\"/>", "line break")]
    [DataRow("<r id=\"1\"> </r><f id=\"2\"/><r id=\"3\"></r><br id=\"4\"/>", "no text")]
    public void Read_WrongMarks_SaysWhatIsWrong(string answer, string expected)
    {
        IReadOnlyList<string> errors = RunIdValidator.Read(Segment(), answer, out IReadOnlyList<TranslatedMark> marks);
        Assert.HasCount(1, errors);
        Assert.StartsWith("segment 1: ", errors[0]);
        Assert.Contains(expected, errors[0]);
        Assert.IsEmpty(marks);
    }

    [TestMethod]
    public void Read_EmptyAnswer_NamesEveryMark()
    {
        Assert.HasCount(4, RunIdValidator.Read(Segment(), string.Empty, out _));
    }

    private static TranslationSegment Segment()
    {
        var paragraph = new Paragraph();
        _ = paragraph.AppendRun("Page ");
        paragraph.InsertItem(1, new TextField(FieldType.SlideNumber) { CachedText = "7" });
        _ = paragraph.AppendRun("of the plan");
        _ = paragraph.AppendLineBreak();
        return new RunSegmenter().Add(paragraph)!;
    }
}
