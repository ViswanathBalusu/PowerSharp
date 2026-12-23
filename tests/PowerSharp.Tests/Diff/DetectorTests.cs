// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Diffing;
using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Diff;

/// <summary>Tests of the change detectors (T40.01.04, FR-ENH-001, FR-ENH-010): one generated deck pair per detector and the changes expected of it.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-001")]
[Requirement("FR-ENH-010")]
public sealed class DetectorTests
{
    private static readonly Rect2D s_box = new(new Length(100), new Length(200), new Length(300_000), new Length(400_000));

    [TestMethod]
    public void Shape_ReportsBoundsFillAndAltText_AndFormattingOnlyWhenAsked()
    {
        using var before = Presentation.Create();
        _ = before.Slides.Add(before.Masters[0].Layouts[6]);
        using var after = Presentation.Create();
        _ = after.Slides.Add(after.Masters[0].Layouts[6]);
        AutoShape a = before.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, s_box);
        AutoShape b = after.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Ellipse, s_box);
        b.Transform = new DeclaredTransform(new Point2D(new Length(150), new Length(200)), new Size2D(new Length(300_000), new Length(400_000)), null, null, null);
        b.Format.Fill = new SolidFill(ColorSpec.FromSrgb(255, 0, 0));
        b.AltText = "A circle";

        List<DiffChange> changes = Run(new ShapeDetector(), (Shape)a, b, DiffOptions.Default);
        List<DiffChange> plain = Run(new ShapeDetector(), (Shape)a, b, DiffOptions.Default with { IncludeFormatting = false });

        Assert.AreEqual("geometry bounds.x fill altText", string.Join(' ', Paths(changes)));
        Assert.AreEqual("geometry bounds.x altText", string.Join(' ', Paths(plain)));
        Assert.AreEqual(150, changes[1].AfterValue!.Value.GetInt64());
        Assert.AreEqual("A circle", changes[3].AfterValue!.Value.GetString());
    }

    [TestMethod]
    public void Table_ReportsCellTextMergeAndRowCount()
    {
        using var before = Presentation.Create();
        _ = before.Slides.Add(before.Masters[0].Layouts[6]);
        using var after = Presentation.Create();
        _ = after.Slides.Add(after.Masters[0].Layouts[6]);
        Table a = before.Slides[0].Shapes.Shapes.AddTable(2, 2);
        Table b = after.Slides[0].Shapes.Shapes.AddTable(3, 2);
        a[0, 0].TextBody!.SetText("Total");
        b[0, 0].TextBody!.SetText("total");

        List<DiffChange> changes = Run(new TableDetector(), a, b, DiffOptions.Default);
        List<DiffChange> loose = Run(new TableDetector(), a, b, DiffOptions.Default with { CaseSensitive = false });

        Assert.AreEqual("rowCount rows[0].cells[0].text", string.Join(' ', Paths(changes)));
        Assert.AreEqual("rowCount", string.Join(' ', Paths(loose)));
    }

    [TestMethod]
    public void Media_ReportsContentAndPlayback_AndNothingOutsideTheScope()
    {
        using var before = Presentation.Create();
        _ = before.Slides.Add(before.Masters[0].Layouts[6]);
        using var after = Presentation.Create();
        _ = after.Slides.Add(after.Masters[0].Layouts[6]);
        VideoFrame a = before.Slides[0].Shapes.Shapes.AddVideo(new byte[] { 0, 0, 0, 1 }, s_box, "video/mp4");
        VideoFrame b = after.Slides[0].Shapes.Shapes.AddVideo(new byte[] { 0, 0, 0, 2 }, s_box, "video/mp4");
        b.Playback = b.Playback with { Loop = true };

        List<DiffChange> changes = Run(new MediaDetector(), a, b, DiffOptions.Default);

        Assert.AreEqual("content playback.loop", string.Join(' ', Paths(changes)));
        Assert.IsEmpty(Run(new MediaDetector(), a, b, DiffOptions.Default with { Scopes = DiffScopes.Slides }));
    }

    [TestMethod]
    public void NotesAndComments_ReportTextAndAddedComments()
    {
        using var before = Presentation.Create();
        _ = before.Slides.Add(before.Masters[0].Layouts[6]);
        using var after = Presentation.Create();
        _ = after.Slides.Add(after.Masters[0].Layouts[6]);
        var time = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        before.Slides[0].EnsureNotes().Text = "Old notes";
        after.Slides[0].EnsureNotes().Text = "New notes";
        _ = after.Slides[0].Comments.Add(after.CommentAuthors.Add("Ann", "AN"), "Check this", new CommentOptions { Created = time });

        List<DiffChange> changes = Run(new NotesCommentsDetector(), before.Slides[0], after.Slides[0], DiffOptions.Default);

        Assert.HasCount(2, changes);
        Assert.AreEqual("notes.text", changes[0].PropertyPath);
        Assert.AreEqual(DiffChangeKind.Added, changes[1].Kind);
        Assert.AreEqual(DiffElementKind.Comment, changes[1].ElementKind);
    }

    [TestMethod]
    public void DeckLevel_ReportsThemeColorsAndTitle()
    {
        using var before = Presentation.Create();
        _ = before.Slides.Add(before.Masters[0].Layouts[6]);
        using var after = Presentation.Create();
        _ = after.Slides.Add(after.Masters[0].Layouts[6]);
        before.Properties.Core.Title = "A";
        after.Properties.Core.Title = "B";
        after.Masters[0].Theme.Colors[ThemeColorSlot.Accent1] = ColorSpec.FromSrgb(1, 2, 3);

        List<DiffChange> changes = Run(new DeckLevelDetector(), before, after, DiffOptions.Default);

        Assert.AreEqual("themes[0].colors.Accent1 title", string.Join(' ', Paths(changes)));
        Assert.IsEmpty(Run(new DeckLevelDetector(), before, before, DiffOptions.Default));
    }

    private static List<DiffChange> Run<T>(IChangeDetector<T> detector, T before, T after, DiffOptions options)
    {
        var changes = new List<DiffChange>();
        detector.Detect(before, after, options, changes);
        return changes;
    }

    private static string?[] Paths(List<DiffChange> changes)
    {
        return [.. changes.Select(static change => change.PropertyPath)];
    }
}
