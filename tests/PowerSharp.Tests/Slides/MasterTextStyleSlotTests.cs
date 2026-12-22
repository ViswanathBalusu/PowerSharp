// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;

namespace PowerSharp.Tests.Slides;

/// <summary>Tests of the text style slots of the masters and the presentation (T07.10.01, FR-DOM-040, FR-DOM-064).</summary>
[TestClass]
public sealed class MasterTextStyleSlotTests
{
    [TestMethod]
    public void SlideMaster_NewMaster_OwnsThreeEmptyStyles()
    {
        var presentation = new Presentation();
        var master = new SlideMaster(presentation);

        foreach (ListStyle style in new[] { master.TitleStyle, master.BodyStyle, master.OtherStyle })
        {
            Assert.IsNotNull(style);
            Assert.IsTrue(style.IsEmpty);
            Assert.AreSame(master.TextStyles, style.Parent);
        }

        Assert.AreSame(master, master.TextStyles.Parent);
        Assert.AreSame(master.TextStyles.Title, master.TitleStyle);
        Assert.AreSame(master.TextStyles.Body, master.BodyStyle);
        Assert.AreSame(master.TextStyles.Other, master.OtherStyle);
        Assert.AreNotSame(master.TitleStyle, master.BodyStyle);
        Assert.AreNotSame(master.BodyStyle, master.OtherStyle);
    }

    [TestMethod]
    public void NotesMaster_NewMaster_OwnsAnEmptyStyle()
    {
        var master = new NotesMaster(new Presentation());

        Assert.IsTrue(master.NotesStyle.IsEmpty);
        Assert.AreSame(master, master.NotesStyle.Parent);
    }

    [TestMethod]
    public void Presentation_DefaultTextStyle_BelongsToThePresentation()
    {
        var presentation = new Presentation();

        Assert.IsTrue(presentation.DefaultTextStyle.IsEmpty);
        Assert.AreSame(presentation, presentation.DefaultTextStyle.Presentation);
        AssertRecords(presentation, presentation.DefaultTextStyle);
    }

    [TestMethod]
    public void Edit_OfEachStyleOfAnAttachedMaster_IncreasesTheVersion()
    {
        var presentation = new Presentation();
        var master = new SlideMaster(presentation);
        presentation.PageIds.AssignNewId(master);
        presentation.Masters.AttachLast(master);
        var notes = new NotesMaster(presentation);
        _ = presentation.SetNotesMaster(notes);

        AssertRecords(presentation, master.TitleStyle);
        AssertRecords(presentation, master.BodyStyle);
        AssertRecords(presentation, master.OtherStyle);
        AssertRecords(presentation, notes.NotesStyle);
    }

    [TestMethod]
    public void EffectiveText_ReadsTheStylesOfTheModel()
    {
        var presentation = new Presentation();
        var master = new SlideMaster(presentation);
        var notes = new NotesMaster(presentation);
        ITextStyleSource source = presentation.TextStyles!;

        Assert.AreSame(master.TextStyles, source.GetMasterTextStyles(master));
        Assert.AreSame(notes.NotesStyle, source.GetNotesTextStyle(notes));
        Assert.AreSame(presentation.DefaultTextStyle, source.GetDefaultTextStyle(presentation));
    }

    private static void AssertRecords(Presentation presentation, ListStyle style)
    {
        long before = presentation.Version;
        ParagraphProperties level = style.GetOrCreateLevel(2);
        Assert.AreEqual(before + 1, presentation.Version);
        level.RightToLeft = true;
        Assert.AreEqual(before + 2, presentation.Version);
        style.ClearLevel(2);
        Assert.AreEqual(before + 3, presentation.Version);
        style.ClearLevel(2);
        Assert.AreEqual(before + 3, presentation.Version);
    }
}
