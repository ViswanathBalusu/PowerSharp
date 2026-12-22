// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.History;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Slides;

/// <summary>Tests of the creation and removal of notes slides (T07.11.01). The expected shapes are those that PowerPoint 16 gives a new notes page.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-061")]
[Requirement("FR-DOM-063")]
public sealed class NotesSlideTests
{
    [TestMethod]
    public void EnsureNotes_WithoutANotesMaster_MakesBothAsOneUndoStep()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[1]);
        PresentationHistory history = SlideEditDeck.History(presentation);
        long version = presentation.Version;

        NotesSlide notes = slide.EnsureNotes();

        Assert.AreEqual(version + 1, presentation.Version);
        Assert.AreSame(notes, slide.EnsureNotes());
        Assert.AreSame(notes, slide.Notes);
        Assert.AreSame(slide, notes.Slide);
        Assert.IsNotNull(presentation.NotesMaster);
        Assert.AreEqual("Slide Image Placeholder 1:sldImg; Notes Placeholder 2:body@1; Slide Number Placeholder 3:sldNum@5", Describe(notes));
        _ = history.Undo();
        Assert.IsNull(slide.Notes);
        Assert.IsNull(presentation.NotesMaster);
        _ = history.Redo();
        Assert.AreSame(notes, slide.Notes);
    }

    [TestMethod]
    [DataRow(true, true, true, true, "hdr dt ftr sldNum")]
    [DataRow(true, false, false, false, "hdr")]
    [DataRow(false, false, false, false, "")]
    public void EnsureNotes_FollowsTheFlagsOfTheNotesMaster(bool header, bool date, bool footer, bool number, string items)
    {
        using var presentation = Presentation.Create();
        presentation.EnsureNotesMaster().HeaderFooter = new HeaderFooterFlags(SlideNumber: number, Header: header, Footer: footer, DateTime: date);

        NotesSlide notes = presentation.Slides.Add(presentation.Layouts[1]).EnsureNotes();

        Assert.AreEqual(("sldImg body " + items).TrimEnd(), string.Join(' ', notes.Shapes.Shapes.Select(static shape => shape.Placeholder!.Value.TypeToken)));
    }

    [TestMethod]
    public void RemoveNotes_KeepsTheSlideAndTheMaster_AndTheSavedDeckLosesThePart()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[1]);
        slide.EnsureNotes().Text = "Kept";
        using Presentation loaded = MasterLifecycleTests.Reload(presentation);
        Assert.AreEqual("Kept", loaded.Slides[0].Notes!.Text);
        PresentationHistory history = SlideEditDeck.History(loaded);
        NotesSlide notes = loaded.Slides[0].Notes!;

        loaded.Slides[0].RemoveNotes();
        loaded.Slides[0].RemoveNotes();

        Assert.IsNull(notes.Slide);
        Assert.HasCount(1, history.ChangeSets);
        using Presentation saved = MasterLifecycleTests.Reload(loaded);
        Assert.IsNull(saved.Slides[0].Notes);
        Assert.IsNotNull(saved.NotesMaster);
        Assert.AreEqual(0, saved.LoadReport.Repairs.Count);
        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(MasterLifecycleTests.Save(loaded)));
        Assert.IsFalse(zip.Entries.Any(static entry => entry.FullName.Contains("notesSlide", StringComparison.Ordinal)));
        _ = history.Undo();
        Assert.AreSame(notes, loaded.Slides[0].Notes);
    }

    [TestMethod]
    public void EnsureNotes_OnALoadedDeck_WritesTheNotesAndLeavesOtherSlidePartsAlone()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Layouts[1]);
        _ = presentation.Slides.Add(presentation.Layouts[1]);
        byte[] before = MasterLifecycleTests.Save(presentation);
        using var loaded = Presentation.Load(before);

        loaded.Slides[1].EnsureNotes().Text = "Second";
        byte[] after = MasterLifecycleTests.Save(loaded);

        Assert.AreEqual(Read(before, "ppt/slides/slide1.xml"), Read(after, "ppt/slides/slide1.xml"));
        Assert.AreEqual(Read(before, "ppt/slideMasters/slideMaster1.xml"), Read(after, "ppt/slideMasters/slideMaster1.xml"));
        using var saved = Presentation.Load(after);
        Assert.AreEqual("Second", saved.Slides[1].Notes!.Text);
        Assert.IsNull(saved.Slides[0].Notes);
        Assert.AreEqual(0, saved.LoadReport.Repairs.Count);
    }

    [TestMethod]
    public void EnsureNotes_OfARemovedSlide_Throws()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[1]);
        slide.Remove();

        Assert.ThrowsExactly<InvalidOperationException>(() => slide.EnsureNotes());
        Assert.IsNull(presentation.NotesMaster);
    }

    private static string Read(byte[] package, string name)
    {
        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(package));
        using var reader = new StreamReader(zip.GetEntry(name)!.Open());
        return reader.ReadToEnd();
    }

    private static string Describe(SlideBase page)
    {
        return string.Join("; ", page.Shapes.Shapes.Select(static shape => shape.Name + ":" + shape.Placeholder!.Value.TypeToken
            + (shape.Placeholder!.Value.Index is { } index ? "@" + index.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty)));
    }
}
