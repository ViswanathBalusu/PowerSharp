// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Defaults;
using PowerSharp.Formatting;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using static PowerSharp.Rendering.Tests.Visual.Drawing;

namespace PowerSharp.Rendering.Tests.Visual.DocumentModel;

/// <summary>Notes pages and handouts of 1, 2, 3, 4, 6 and 9 slides with their header, footer, date and number (T07.23.03).</summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("RR-DOM-007")]
[Requirement("RR-DOM-008")]
public sealed class NotesHandoutVisualTests
{
    internal static readonly VisualFixture Notes = new("notes-pages", "DocumentModel", CreateDeck, 0.97) { PageKind = "notes", Width = 540 };

    internal static readonly IReadOnlyList<VisualFixture> Handouts =
    [
        .. new[] { HandoutKind.One, HandoutKind.Two, HandoutKind.Three, HandoutKind.FourHorizontal, HandoutKind.SixHorizontal, HandoutKind.NineHorizontal, HandoutKind.NineVertical }
            .Select(static kind => new VisualFixture("handout-" + kind, "DocumentModel", CreateDeck, 0.97) { PageKind = "handout", Width = 540, Layout = new HandoutPageLayout { Kind = kind } }),
    ];

    public TestContext TestContext { get; set; } = null!;

    public static IEnumerable<string> HandoutNames => Handouts.Select(static handout => handout.Name);

    [TestMethod]
    [DataRow(1, DisplayName = "short notes")]
    [DataRow(2, DisplayName = "notes in several paragraphs, own shape")]
    [DataRow(3, DisplayName = "without the shapes of the master")]
    public void NotesPages_LookAsExpected(int page)
    {
        Notes.AssertExpected(page);
    }

    [TestMethod]
    [DynamicData(nameof(HandoutNames))]
    public void Handouts_LookAsExpected(string name)
    {
        Handouts.Single(handout => handout.Name == name).AssertExpected(1);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void NotesPages_LookAsInPowerPoint()
    {
        Notes.AssertLooksAsInPowerPoint(TestContext);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DynamicData(nameof(HandoutNames))]
    public void Handouts_LookAsInPowerPoint(string name)
    {
        Handouts.Single(handout => handout.Name == name).AssertLooksAsInPowerPoint(TestContext);
    }

    private static Presentation CreateDeck()
    {
        var deck = Presentation.Create();
        for (int i = 0; i < 10; i++)
        {
            Slide slide = AddSlide(deck);
            slide.Background.Properties = new BackgroundProperties(Fill.Solid(i % 2 == 0 ? Pale : Rgb(0xF6, 0xEE, 0xE0)));
            _ = AddText(slide, "number", 60, 40, 500, 120, $"Slide {i + 1}", 72, frame: false);
            _ = AddShape(slide, "shape", (i % 3) switch { 0 => PresetShape.Rectangle, 1 => PresetShape.Ellipse, _ => PresetShape.Triangle }, 560, 200, 300, 260, i % 2 == 0 ? Blue : Orange);
        }

        deck.Slides[0].EnsureNotes().Text = "Short notes of the first slide.";
        NotesSlide own = deck.Slides[1].EnsureNotes();
        own.Text = "The first paragraph is long enough to be broken into more than one line of the box below the slide.\nThe second one is short.\nA third one.";
        AutoShape mark = own.Shapes.Shapes.AddAutoShape(PresetShape.Star5, Bounds(30, 60, 40, 40));
        mark.Style = null;
        mark.Format.Fill = Fill.Solid(Orange);
        NotesSlide plain = deck.Slides[2].EnsureNotes();
        plain.Text = "Without the shapes of the master.";
        plain.ShowMasterShapes = false;
        AutoShape band = deck.NotesMaster!.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, Bounds(0, 10, 540, 6));
        band.Style = null;
        band.Format.Fill = Fill.Solid(Green);

        _ = DefaultTemplate.EnsureHandoutMaster(deck);
        foreach (HeaderFooterScope scope in new[] { HeaderFooterScope.Notes, HeaderFooterScope.Handouts })
        {
            deck.HeaderFooter.Apply(new HeaderFooterSettings(true, "The footer", true, true, DateTimeItem.Fixed("25 December 2026"), true, "The header", Scope: scope));
        }

        return deck;
    }
}
