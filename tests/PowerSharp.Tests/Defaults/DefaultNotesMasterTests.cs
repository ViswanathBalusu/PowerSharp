// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Defaults;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Defaults;

/// <summary>Tests of the default notes and handout masters (T07.12.04). The placeholder sets are those of spec 07 section 6.12.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-065")]
public sealed class DefaultNotesMasterTests
{
    [TestMethod]
    public void Create_MakesNeitherMaster()
    {
        using var presentation = Presentation.Create();

        Assert.IsNull(presentation.NotesMaster);
        Assert.IsNull(presentation.HandoutMaster);
    }

    [TestMethod]
    public void EnsureNotesMaster_HasThePlaceholdersTheStyleAndItsOwnTheme_AndReturnsTheSameOne()
    {
        using var presentation = Presentation.Create();

        NotesMaster master = DefaultTemplate.EnsureNotesMaster(presentation);

        Assert.AreSame(master, presentation.NotesMaster);
        Assert.AreSame(master, DefaultTemplate.EnsureNotesMaster(presentation));
        CollectionAssert.AreEqual(
            new[] { PlaceholderType.Header, PlaceholderType.DateTime, PlaceholderType.SlideImage, PlaceholderType.Body, PlaceholderType.Footer, PlaceholderType.SlideNumber },
            Types(master));
        Assert.AreNotSame(presentation.Masters[0].Theme, master.Theme);
        Assert.AreEqual("PowerSharp", master.Theme.Name);
        Assert.AreEqual(152_400L, master.NotesStyle.GetLevel(0)!.DefaultRunProperties!.Size!.Value.Emu);
    }

    [TestMethod]
    public void EnsureHandoutMaster_HasThePlaceholdersAndItsOwnTheme()
    {
        using var presentation = Presentation.Create();

        HandoutMaster master = DefaultTemplate.EnsureHandoutMaster(presentation);

        Assert.AreSame(master, DefaultTemplate.EnsureHandoutMaster(presentation));
        CollectionAssert.AreEqual(new[] { PlaceholderType.Header, PlaceholderType.DateTime, PlaceholderType.Footer, PlaceholderType.SlideNumber }, Types(master));
        Assert.AreNotSame(presentation.Masters[0].Theme, master.Theme);
        Assert.AreNotSame(DefaultTemplate.EnsureNotesMaster(presentation).Theme, master.Theme);
    }

    [TestMethod]
    public void SaveAndLoad_KeepsBothMastersWithTheirPlaceholdersAndThemes()
    {
        using var presentation = Presentation.Create();
        _ = DefaultTemplate.EnsureNotesMaster(presentation);
        _ = DefaultTemplate.EnsureHandoutMaster(presentation);
        using var stream = new MemoryStream();

        presentation.Save(stream, DocumentFormat.Pptx);
        stream.Position = 0;
        using var loaded = Presentation.Load(stream);

        Assert.HasCount(6, Types(loaded.NotesMaster!));
        Assert.HasCount(4, Types(loaded.HandoutMaster!));
        Assert.AreEqual("PowerSharp", loaded.NotesMaster!.Theme.Name);
        Assert.AreEqual("PowerSharp", loaded.HandoutMaster!.Theme.Name);
        Assert.AreEqual(152_400L, loaded.NotesMaster.NotesStyle.GetLevel(0)!.DefaultRunProperties!.Size!.Value.Emu);
    }

    private static PlaceholderType[] Types(SlideBase page)
    {
        return [.. page.Shapes.Shapes.Select(static s => s.Placeholder!.Value.Type)];
    }
}
