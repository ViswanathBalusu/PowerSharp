// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using PowerSharp.Charts;
using PowerSharp.Diffing;
using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Diff;

/// <summary>A pair of decks: the after deck is the before deck, saved and loaded, with one edit.</summary>
/// <param name="Name">The name, which is also that of the snapshot.</param>
/// <param name="ArrangeBefore">What the before deck has more than the base deck; the after deck gets it with the copy.</param>
/// <param name="Edit">The edit of the after deck.</param>
/// <param name="EditBefore">An edit of the before deck after the copy, for elements that the after deck does not have.</param>
internal sealed record DiffFixture(string Name, Action<Presentation>? ArrangeBefore, Action<Presentation>? Edit, Action<Presentation>? EditBefore = null)
{
    internal (Presentation Before, Presentation After) Build()
    {
        Presentation before = DiffFixtureBuilder.BaseDeck();
        ArrangeBefore?.Invoke(before);
        using var stream = new MemoryStream();
        before.Save(stream, DocumentFormat.Pptx);
        var after = Presentation.Load(stream.ToArray());
        Edit?.Invoke(after);
        EditBefore?.Invoke(before);
        return (before, after);
    }

    internal DeckDiff Diff()
    {
        (Presentation before, Presentation after) = Build();
        using (before)
        using (after)
        {
            return Presentation.Diff(before, after);
        }
    }
}

/// <summary>Makes the deck pairs of the diff tests in code (T40.01.07, TR-ENH-001): every kind of change of every kind of element that has it.</summary>
internal static class DiffFixtureBuilder
{
    private static readonly DateTimeOffset s_time = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

    internal static Rect2D Box { get; } = new(Length.FromPoints(40), Length.FromPoints(60), Length.FromPoints(200), Length.FromPoints(80));

    internal static IReadOnlyList<DiffFixture> All { get; } =
    [
        new("slide-added", null, static deck => AddSlide(deck, "A fourth topic with words of its own")),
        new("slide-removed", null, static deck => deck.Slides[1].Remove()),
        new("slide-moved", null, static deck => deck.Slides.Move(deck.Slides[0], 2)),
        new("slide-changed", null, static deck =>
        {
            deck.Slides[1].Hidden = true;
            deck.Slides[1].Background.SetFill(new SolidFill(ColorSpec.FromSrgb(10, 20, 30)));
        }),
        new("shape-added", null, static deck => deck.Slides[1].Shapes.Shapes.AddAutoShape(PresetShape.Star5, Box).Name = "Star"),
        new("shape-removed", null, null, static deck => deck.Slides[1].Shapes.Shapes.AddAutoShape(PresetShape.Star5, Box).Name = "Star"),
        new("shape-moved", static deck => deck.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Star5, Box).Name = "Star", static deck => deck.Slides[0].Shapes.Shapes.Move(1, 0)),
        new("shape-changed", null, static deck =>
        {
            Shape shape = deck.Slides[0].Shapes.Shapes[0];
            shape.Transform = new DeclaredTransform(new Point2D(Length.FromPoints(50), Length.FromPoints(60)), new Size2D(Length.FromPoints(200), Length.FromPoints(90)), Angle.FromDegrees(15), null, null);
            shape.AltText = "A box";
            ((AutoShape)shape).Format.Fill = new SolidFill(ColorSpec.FromSrgb(255, 0, 0));
        }),
        new("text-added", null, static deck => _ = TextOf(deck, 0).AddParagraph("One more line")),
        new("text-removed", static deck => _ = TextOf(deck, 0).AddParagraph("One more line"), static deck => TextOf(deck, 0).RemoveParagraphAt(1)),
        new("text-changed", null, static deck =>
        {
            TextOf(deck, 0).SetText("The first subject # has | two lines");
            TextOf(deck, 1).Paragraphs[0].Runs.First().Properties.Bold = true;
        }),
        new("table-changed", static deck => AddTable(deck), static deck => ((Table)deck.Slides[2].Shapes.Shapes[1])[0, 0].TextBody!.SetText("Sum")),
        new("chart-changed", static deck => deck.Slides[2].Shapes.Shapes.AddChart(ChartType.ClusteredColumn, Box), static deck => ((ChartFrame)deck.Slides[2].Shapes.Shapes[1]).Chart.SetTitle("Sales")),
        new("media-changed", static deck => deck.Slides[2].Shapes.Shapes.AddVideo(new byte[] { 0, 0, 0, 1 }, Box, "video/mp4"), static deck =>
        {
            var video = (VideoFrame)deck.Slides[2].Shapes.Shapes[1];
            video.Playback = video.Playback with { Loop = true };
        }),
        new("notes-changed", static deck => deck.Slides[0].EnsureNotes().Text = "Old notes", static deck => deck.Slides[0].EnsureNotes().Text = "New notes"),
        new("comment-added", null, static deck => AddComment(deck, "Check this")),
        new("comment-removed", null, null, static deck => AddComment(deck, "Check this")),
        new("section-added", null, static deck => _ = deck.Sections.Add("Start", deck.Slides[0])),
        new("section-removed", null, null, static deck => _ = deck.Sections.Add("Start", deck.Slides[0])),
        new("section-changed", static deck => _ = deck.Sections.Add("Start", deck.Slides[0]), static deck => deck.Sections[0].Name = "Opening"),
        new("theme-changed", null, static deck => deck.Masters[0].Theme.Colors[ThemeColorSlot.Accent1] = ColorSpec.FromSrgb(1, 2, 3)),
        new("properties-changed", null, static deck => deck.Properties.Core.Title = "Fruit"),
        new("layout-changed", null, static deck => deck.Masters[0].Layouts[6].Name = "Empty"),
    ];

    /// <summary>Makes a deck of three slides, each with a box of text.</summary>
    internal static Presentation BaseDeck()
    {
        var deck = Presentation.Create();
        AddSlide(deck, "The first subject has two lines");
        AddSlide(deck, "Numbers of the second quarter");
        AddSlide(deck, "What we do next and who does it");
        return deck;
    }

    internal static TextBody TextOf(Presentation deck, int slide)
    {
        return ((AutoShape)deck.Slides[slide].Shapes.Shapes[0]).EnsureTextBody();
    }

    private static void AddSlide(Presentation deck, string text)
    {
        deck.Slides.Add(deck.Masters[0].Layouts[6]).Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, Box).EnsureTextBody().SetText(text);
    }

    private static void AddTable(Presentation deck)
    {
        Table table = deck.Slides[2].Shapes.Shapes.AddTable(2, 2);
        table[0, 0].TextBody!.SetText("Total");
    }

    private static void AddComment(Presentation deck, string text)
    {
        _ = deck.Slides[0].Comments.Add(deck.CommentAuthors.Add("Reviewer", "RE"), text, new CommentOptions { Created = s_time });
    }
}
