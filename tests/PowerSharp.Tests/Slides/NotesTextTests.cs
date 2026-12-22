// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.History;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Slides;

/// <summary>Tests of the notes text accessors (T07.11.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-062")]
public sealed class NotesTextTests
{
    [TestMethod]
    [DataRow("one\ntwo\nthree")]
    [DataRow("one\r\ntwo\r\nthree")]
    [DataRow("one\rtwo\rthree")]
    public void Text_MakesAParagraphOfEachLine(string value)
    {
        using var presentation = Presentation.Create();
        NotesSlide notes = Notes(presentation);

        notes.Text = value;

        Assert.HasCount(3, notes.NotesText!.Paragraphs);
        Assert.AreEqual("one\ntwo\nthree", notes.Text);
    }

    [TestMethod]
    public void Text_Empty_LeavesOneEmptyParagraph_AndIsOneUndoStep()
    {
        using var presentation = Presentation.Create();
        NotesSlide notes = Notes(presentation);
        notes.Text = "a\nb";
        PresentationHistory history = SlideEditDeck.History(presentation);

        notes.Text = string.Empty;

        Assert.HasCount(1, notes.NotesText!.Paragraphs);
        Assert.AreEqual(string.Empty, notes.Text);
        Assert.HasCount(1, history.ChangeSets);
        _ = history.Undo();
        Assert.AreEqual("a\nb", notes.Text);
    }

    [TestMethod]
    public void Text_GivesEveryLineTheFormattingOfTheFirstRun()
    {
        using var presentation = Presentation.Create();
        NotesSlide notes = Notes(presentation);
        TextBody body = notes.NotesText!;
        Paragraph second = body.AddParagraph();
        second.AppendRun("bold").Properties.Bold = true;
        body.AddParagraph().AppendRun("plain");

        notes.Text = "x\ny";

        Assert.IsTrue(body.Paragraphs.All(static paragraph => paragraph.Items.OfType<Run>().Single().Properties.Bold == true));
        Assert.AreEqual("x\ny", notes.Text);
    }

    [TestMethod]
    public void Text_OfAPageWithoutABody_IsEmpty_AndSettingAddsOne()
    {
        using var presentation = Presentation.Create();
        NotesSlide notes = Notes(presentation);
        notes.Shapes.Shapes.RemoveAt(1);
        Assert.IsNull(notes.NotesText);
        Assert.AreEqual(string.Empty, notes.Text);

        notes.Text = "back";

        Assert.AreEqual("back", notes.Text);
    }

    private static NotesSlide Notes(Presentation presentation)
    {
        return presentation.Slides.Add(presentation.Layouts[1]).EnsureNotes();
    }
}
