// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Defaults;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Notes;

/// <summary>Notes pages of slides without notes and their header and footer items (T24.09.03, FR-SCN-281, FR-SCN-282, SR-SCN-005, SR-SCN-008).</summary>
/// <remarks>The expected items were measured in PowerPoint 16.0 build 20625.</remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class NotesHeaderFooterTests
{
    [TestMethod]
    [Requirement("FR-SCN-281")]
    [Requirement("FR-SCN-282")]
    [DataRow(null, "SlideNumber")]
    [DataRow("", "Header DateTime Footer SlideNumber")]
    [DataRow("ftr", "Header DateTime SlideNumber")]
    [DataRow("hdr ftr sldNum", "DateTime")]
    public void ASlideWithoutNotes_HasTheItemsOfTheMaster(string? off, string expected)
    {
        using TestSceneEnvironment scene = CreateDeck(out NotesMaster master, out List<string> drawn);
        master.HeaderFooter = off is null ? null : new HeaderFooterFlags(
            SlideNumber: !off.Contains("sldNum", StringComparison.Ordinal),
            Header: !off.Contains("hdr", StringComparison.Ordinal),
            Footer: !off.Contains("ftr", StringComparison.Ordinal));

        _ = NotesPageTests.Build(scene);

        Assert.AreEqual("SlideImage " + expected, string.Join(' ', drawn.Order(Comparer<string>.Create(Compare))));
    }

    /// <summary>The page shows what the notes slide has, whatever the master enables.</summary>
    [TestMethod]
    [Requirement("FR-SCN-282")]
    public void ASlideWithNotes_HasItsOwnItems()
    {
        using TestSceneEnvironment scene = CreateDeck(out NotesMaster master, out List<string> drawn);

        // Without p:hf a new notes slide gets the page number and no other item, as in PowerPoint.
        master.HeaderFooter = null;
        _ = scene.Presentation.Slides[0].EnsureNotes();
        master.HeaderFooter = new HeaderFooterFlags(SlideNumber: false);

        _ = NotesPageTests.Build(scene);

        Assert.AreEqual("SlideImage SlideNumber", string.Join(' ', drawn));
    }

    /// <summary>The first slide has number 5, so that the seventh has 11.</summary>
    [TestMethod]
    [Requirement("FR-SCN-282")]
    [DataRow(false)]
    [DataRow(true)]
    public void ThePageNumber_IsThatOfTheSlide(bool withNotes)
    {
        using var scene = new TestSceneEnvironment(slides: 7) { Fonts = TestFonts.Provider };
        scene.Presentation.FirstSlideNumber = 5;
        _ = DefaultTemplate.EnsureNotesMaster(scene.Presentation);
        if (withNotes)
        {
            _ = scene.Presentation.Slides[6].EnsureNotes();
        }

        ScenePage page = NotesPageTests.Build(scene, 6);

        Assert.AreEqual("11", page.DisplayList.Info.Label);
        Assert.Contains("text \"11\"", TestSceneEnvironment.Text(page));
    }

    [TestMethod]
    [Requirement("FR-SCN-281")]
    public void WithoutANotesMaster_TheDefaultOneIsUsedAndThePresentationIsNotChanged()
    {
        using var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
        long version = scene.Presentation.Version;

        ScenePage page = NotesPageTests.Build(scene);

        Assert.HasCount(1, page.Commands(PowerSharp.Graphics.Commands.Opcode.DrawList));
        Assert.Contains("text \"1\"", TestSceneEnvironment.Text(page));
        Assert.IsNull(scene.Presentation.NotesMaster);
        Assert.AreEqual(version, scene.Presentation.Version);
    }

    private static TestSceneEnvironment CreateDeck(out NotesMaster master, out List<string> drawn)
    {
        List<string> log = [];
        SceneComponents components = SceneComponents.Default with { Fill = new TestPart(element => log.Add(element.Shape.Placeholder!.Value.Type.ToString())) };
        var scene = new TestSceneEnvironment(slides: 1) { Builder = new SceneBuilder(components) };
        master = DefaultTemplate.EnsureNotesMaster(scene.Presentation);
        drawn = log;
        return scene;
    }

    private static int Compare(string? a, string? b)
    {
        string[] order = ["SlideImage", "Header", "DateTime", "Footer", "SlideNumber"];
        return Array.IndexOf(order, a) - Array.IndexOf(order, b);
    }
}
