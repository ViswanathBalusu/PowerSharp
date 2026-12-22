// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.History;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Slides;

/// <summary>Tests of the lifecycle of the notes master and the handout master (T07.11.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-065")]
[Requirement("FR-DOM-066")]
public sealed class MasterLifecycleTests
{
    [TestMethod]
    public void EnsureNotesMaster_CreatesOneAsOneUndoStep_AndReturnsIt()
    {
        using var presentation = Presentation.Create();
        PresentationHistory history = SlideEditDeck.History(presentation);
        long version = presentation.Version;

        NotesMaster master = presentation.EnsureNotesMaster();

        Assert.AreEqual(version + 1, presentation.Version);
        Assert.AreSame(master, presentation.EnsureNotesMaster());
        Assert.HasCount(1, history.ChangeSets);
        _ = history.Undo();
        Assert.IsNull(presentation.NotesMaster);
        _ = history.Redo();
        Assert.AreSame(master, presentation.NotesMaster);
    }

    [TestMethod]
    public void EnsureHandoutMaster_AndRemove_AreUndoSteps()
    {
        using var presentation = Presentation.Create();
        PresentationHistory history = SlideEditDeck.History(presentation);

        HandoutMaster master = presentation.EnsureHandoutMaster();
        presentation.RemoveHandoutMaster();
        presentation.RemoveHandoutMaster();

        Assert.IsNull(presentation.HandoutMaster);
        Assert.HasCount(2, history.ChangeSets);
        _ = history.Undo();
        Assert.AreSame(master, presentation.HandoutMaster);
    }

    [TestMethod]
    public void RemoveMasters_OfALoadedDeck_DropTheirPartsAndThemes()
    {
        using var presentation = Presentation.Create();
        _ = presentation.EnsureNotesMaster();
        _ = presentation.EnsureHandoutMaster();
        using Presentation loaded = Reload(presentation);

        loaded.RemoveNotesMaster();
        loaded.RemoveHandoutMaster();
        byte[] saved = Save(loaded);

        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(saved));
        string[] left = [.. zip.Entries.Select(static entry => entry.FullName).Where(static name => name.Contains("notesMaster", StringComparison.Ordinal) || name.Contains("handoutMaster", StringComparison.Ordinal))];
        Assert.AreEqual(string.Empty, string.Join(' ', left));
        Assert.HasCount(1, zip.Entries.Where(static entry => entry.FullName.StartsWith("ppt/theme/theme", StringComparison.Ordinal)).ToArray());
        using var again = Presentation.Load(saved);
        Assert.IsNull(again.NotesMaster);
        Assert.IsNull(again.HandoutMaster);
        Assert.AreEqual(0, again.LoadReport.Repairs.Count);
    }

    [TestMethod]
    public void RemoveNotesMaster_WhileNotesExist_Throws()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
        _ = slide.EnsureNotes();
        long version = presentation.Version;

        Assert.ThrowsExactly<InvalidOperationException>(presentation.RemoveNotesMaster);

        Assert.IsNotNull(presentation.NotesMaster);
        Assert.AreEqual(version, presentation.Version);
        slide.RemoveNotes();
        presentation.RemoveNotesMaster();
        Assert.IsNull(presentation.NotesMaster);
    }

    internal static byte[] Save(Presentation presentation)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    internal static Presentation Reload(Presentation presentation)
    {
        return Presentation.Load(Save(presentation));
    }
}
