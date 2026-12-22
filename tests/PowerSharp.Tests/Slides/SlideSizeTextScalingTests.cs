// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.History;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Slides;

/// <summary>
/// T07.13.03: SetSlideSize scales declared font sizes and tables. From widescreen to 4:3 with EnsureFit the factor is 3/4, as in PowerPoint 16.0 build 20625, which made 23.25 pt of 31 pt,
/// 33 pt of the 44 pt of the title style and 1428750 EMU of a column of 1905000 EMU.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-083")]
public sealed class SlideSizeTextScalingTests
{
    private static readonly SlideSize s_screen = new(new Length(9_144_000), new Length(6_858_000), SlideSizePreset.Screen4x3);
    private static readonly SlideSize s_wide = new(new Length(12_192_000), new Length(6_858_000), SlideSizePreset.Widescreen);

    [TestMethod]
    [DataRow(31, 23.25)]
    [DataRow(17, 12.75)]
    [DataRow(18.01, 13.51)]
    [DataRow(1, 1)]
    public void EnsureFit_ScalesTheSizesOfRunsEndsAndLists(double before, double after)
    {
        using Presentation presentation = Deck(out Slide slide);
        AutoShape shape = slide.Shapes.Shapes.AddTextBox(Rect(0, 0, 900_000, 900_000), "text");
        Paragraph paragraph = shape.TextBody!.Paragraphs[0];
        RunProperties[] all =
        [
            ((Run)paragraph.Items[0]).Properties,
            paragraph.AppendField(FieldType.SlideNumber).Properties,
            paragraph.EndProperties,
            shape.TextBody.ListStyle.GetOrCreateLevel(8).DefaultRunProperties,
            presentation.Masters[0].TextStyles.Title.GetOrCreateLevel(0).DefaultRunProperties,
            presentation.Masters[0].TextStyles.Body.GetOrCreateLevel(3).DefaultRunProperties,
            presentation.Masters[0].TextStyles.Other.GetOrCreateLevel(1).DefaultRunProperties,
        ];
        foreach (RunProperties properties in all)
        {
            properties.Size = Length.FromPoints(before);
        }

        presentation.SetSlideSize(s_screen, SlideSizeScaling.EnsureFit);

        foreach (RunProperties properties in all)
        {
            Assert.AreEqual(Length.FromPoints(after), properties.Size);
        }
    }

    [TestMethod]
    public void Maximize_ClampsAt4000Points()
    {
        using Presentation presentation = Deck(out Slide slide);
        presentation.SetSlideSize(s_screen);
        AutoShape shape = slide.Shapes.Shapes.AddTextBox(Rect(0, 0, 900_000, 900_000), "text");
        RunProperties run = ((Run)shape.TextBody!.Paragraphs[0].Items[0]).Properties;
        run.Size = Length.FromPoints(3999);

        presentation.SetSlideSize(s_wide, SlideSizeScaling.Maximize);

        Assert.AreEqual(Length.FromPoints(4000), run.Size);
    }

    [TestMethod]
    public void Tables_ScaleTheirColumnsRowsAndCellText_AlsoInOneUndoStep()
    {
        using Presentation presentation = Deck(out Slide slide);
        var table = new Table([new Length(1_905_000), new Length(1_905_000)], [new Length(508_000), new Length(508_000)]);
        slide.Shapes.Shapes.Add(table);
        table.Transform = new DeclaredTransform(new Point2D(new Length(1_270_000), new Length(3_810_000)), new Size2D(new Length(3_810_000), new Length(1_016_000)), null, null, null);
        RunProperties cell = table.Rows[0].Cells[0].EnsureTextBody().Paragraphs[0].AppendRun("cell").Properties;
        cell.Size = Length.FromPoints(20);
        PresentationHistory history = presentation.EnableHistory(HistoryOptions.Default);
        long version = presentation.Version;

        presentation.SetSlideSize(s_screen, SlideSizeScaling.EnsureFit);

        Assert.AreEqual(version + 1, presentation.Version);
        Assert.AreEqual("1428750 1428750 381000 381000", Sizes(table));
        Assert.AreEqual(new Size2D(new Length(2_857_500), new Length(762_000)), table.Transform!.Extent);
        Assert.AreEqual(Length.FromPoints(15), cell.Size);
        _ = history.Undo();
        Assert.AreEqual("1905000 1905000 508000 508000", Sizes(table));
        Assert.AreEqual(Length.FromPoints(20), cell.Size);
    }

    [TestMethod]
    public void NotesInheritedSizesAndUnscaledChanges_StayAsTheyAre()
    {
        using Presentation presentation = Deck(out Slide slide);
        AutoShape shape = slide.Shapes.Shapes.AddTextBox(Rect(0, 0, 900_000, 900_000), "text");
        RunProperties inherited = ((Run)shape.TextBody!.Paragraphs[0].Items[0]).Properties;
        NotesSlide notes = slide.EnsureNotes();
        notes.Text = "said";
        RunProperties said = notes.Shapes.Descendants().OfType<AutoShape>().SelectMany(static s => s.TextBody?.Paragraphs ?? []).SelectMany(static p => p.Items).OfType<Run>().Single(static run => run.Text == "said").Properties;
        said.Size = Length.FromPoints(12);
        Length? before = presentation.NotesMaster!.NotesStyle?.GetLevel(0)?.DefaultRunProperties.Size;
        inherited.Size = null;

        presentation.SetSlideSize(s_screen, SlideSizeScaling.EnsureFit);

        Assert.IsNull(inherited.Size);
        Assert.AreEqual(Length.FromPoints(12), said.Size);
        Assert.AreEqual(before, presentation.NotesMaster.NotesStyle?.GetLevel(0)?.DefaultRunProperties.Size);

        inherited.Size = Length.FromPoints(40);
        presentation.SetSlideSize(s_wide);
        Assert.AreEqual(Length.FromPoints(40), inherited.Size);
    }

    private static string Sizes(Table table)
    {
        return string.Join(' ', table.Columns.Select(static c => c.Width.Emu).Concat(table.Rows.Select(static r => r.Height.Emu)));
    }

    private static Presentation Deck(out Slide slide)
    {
        var presentation = Presentation.Create();
        presentation.SetSlideSize(s_wide);
        slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        return presentation;
    }

    private static Rect2D Rect(long x, long y, long width, long height)
    {
        return new Rect2D(new Length(x), new Length(y), new Length(width), new Length(height));
    }
}
