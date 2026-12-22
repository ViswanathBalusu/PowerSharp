// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Shapes;
using PowerSharp.Themes;
using static PowerSharp.Tests.RichText.Effective.TextDeck;

namespace PowerSharp.Tests.RichText.Effective;

/// <summary>The choice of the presentation-wide text style (T11.03.02), as measured with PowerPoint 2019.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-134")]
[Requirement("FR-TXT-135")]
public sealed class MasterStyleSelectorTests
{
    [TestMethod]
    [DataRow(PlaceholderType.Title, TextStyleSelection.Title)]
    [DataRow(PlaceholderType.CenteredTitle, TextStyleSelection.Title)]
    [DataRow(PlaceholderType.Subtitle, TextStyleSelection.Body)]
    [DataRow(PlaceholderType.Body, TextStyleSelection.Body)]
    [DataRow(PlaceholderType.Object, TextStyleSelection.Body)]
    [DataRow(PlaceholderType.Chart, TextStyleSelection.Body)]
    [DataRow(PlaceholderType.Table, TextStyleSelection.Body)]
    [DataRow(PlaceholderType.ClipArt, TextStyleSelection.Body)]
    [DataRow(PlaceholderType.Diagram, TextStyleSelection.Body)]
    [DataRow(PlaceholderType.Media, TextStyleSelection.Body)]
    [DataRow(PlaceholderType.Picture, TextStyleSelection.Body)]
    [DataRow(PlaceholderType.DateTime, TextStyleSelection.PresentationDefault)]
    [DataRow(PlaceholderType.Footer, TextStyleSelection.PresentationDefault)]
    [DataRow(PlaceholderType.SlideNumber, TextStyleSelection.PresentationDefault)]
    [DataRow(PlaceholderType.Header, TextStyleSelection.PresentationDefault)]
    [DataRow(null, TextStyleSelection.PresentationDefault)]
    public void APlaceholderType_SelectsItsStyle(PlaceholderType? type, object expected)
    {
        foreach (PageKind page in new[] { PageKind.Slide, PageKind.Layout, PageKind.Master })
        {
            Assert.AreEqual((TextStyleSelection)expected, MasterStyleSelector.Select(page, type, isTableCell: false));
        }

        Assert.AreEqual(TextStyleSelection.PresentationDefault, MasterStyleSelector.Select(PageKind.HandoutMaster, type, isTableCell: false));
        TextStyleSelection onNotes = (TextStyleSelection)expected == TextStyleSelection.PresentationDefault ? TextStyleSelection.PresentationDefault : TextStyleSelection.Notes;
        Assert.AreEqual(onNotes, MasterStyleSelector.Select(PageKind.NotesSlide, type, isTableCell: false));
        Assert.AreEqual(onNotes, MasterStyleSelector.Select(PageKind.NotesMaster, type, isTableCell: false));
    }

    [TestMethod]
    public void ATableCell_UsesTheOtherStyle()
    {
        Assert.AreEqual(TextStyleSelection.Other, MasterStyleSelector.Select(PageKind.Slide, null, isTableCell: true));
    }

    // Exactly one of the styles applies: the text of a title does not fall back to the default text style.
    [TestMethod]
    public void OneStyleApplies()
    {
        var deck = new TextDeck();
        deck.MasterStyles.Title.GetOrCreateLevel(0).DefaultRunProperties.Size = Points(17);
        deck.MasterStyles.Body.GetOrCreateLevel(0).DefaultRunProperties.Size = Points(20);
        deck.MasterStyles.Other.GetOrCreateLevel(0).DefaultRunProperties.Size = Points(19);
        deck.DefaultStyle.GetOrCreateLevel(0).DefaultRunProperties.Size = Points(22);
        deck.DefaultStyle.GetOrCreateLevel(0).DefaultRunProperties.Bold = true;
        var table = new PowerSharp.Tables.Table([new Length(1000)], [new Length(500)]);
        deck.Slide.Shapes.Shapes.Add(table);

        EffectiveRunProperties title = RunOf(Add(deck.Slide, PlaceholderType.Title)).GetEffective();
        EffectiveRunProperties body = RunOf(Add(deck.Slide, PlaceholderType.Body)).GetEffective();
        EffectiveRunProperties footer = RunOf(Add(deck.Slide, PlaceholderType.Footer)).GetEffective();
        EffectiveRunProperties box = RunOf(Add(deck.Slide)).GetEffective();
        EffectiveRunProperties cell = table[0, 0].EnsureTextBody().Paragraphs[0].GetEffectiveEndProperties();

        Assert.AreEqual((Points(17), false), (title.Size, title.Bold));
        Assert.AreEqual((Points(20), false), (body.Size, body.Bold));
        Assert.AreEqual((Points(22), true), (footer.Size, footer.Bold));
        Assert.AreEqual((Points(22), true), (box.Size, box.Bold));
        Assert.AreEqual((Points(19), false), (cell.Size, cell.Bold));
        Assert.AreEqual(SourceLevel.PresentationDefault, box.Explain(RunProperty.Size).Source);
    }

    [TestMethod]
    public void ANotesBody_UsesTheNotesStyle()
    {
        var deck = new TextDeck();
        _ = deck.Presentation.SetNotesMaster(new NotesMaster(deck.Presentation));
        var notes = new NotesSlide(deck.Presentation);
        deck.Slide.Notes = notes;
        deck.NotesStyle.GetOrCreateLevel(0).DefaultRunProperties.Size = Points(21);
        deck.DefaultStyle.GetOrCreateLevel(0).DefaultRunProperties.Size = Points(22);

        Assert.AreEqual(Points(21), RunOf(Add(notes, PlaceholderType.Body)).GetEffective().Size);
        Assert.AreEqual(Points(22), RunOf(Add(notes, PlaceholderType.SlideNumber)).GetEffective().Size);
        Assert.AreEqual(Points(22), RunOf(Add(notes)).GetEffective().Size);
    }

    [TestMethod]
    public void MissingLinks_AreSkipped()
    {
        var deck = new TextDeck();
        deck.MasterStyles.Body.GetOrCreateLevel(0).DefaultRunProperties.Size = Points(20);
        AutoShape alone = Add(deck.Slide, PlaceholderType.Body);
        Assert.AreEqual(Points(20), RunOf(alone).GetEffective().Size);

        deck.Slide.Layout = null;

        Assert.AreEqual(Points(18), RunOf(alone).GetEffective().Size);
    }
}
