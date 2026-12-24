// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Diffing;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Vision;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Rendering.Tests.VisualDiff;

/// <summary>The highlights and the legend of a visual diff (T40.03.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("RR-ENH-001")]
public sealed class DiffOverlayTests
{
    private const string Snapshots = "tests/PowerSharp.Rendering.Tests/VisualDiff/Snapshots/";

    private static readonly DiffChangeKind[] s_kinds = Enum.GetValues<DiffChangeKind>();

    [TestMethod]
    public void TheOverlayOfEveryKind_IsThatOfTheSnapshot()
    {
        var view = new VisionView(new RectangleF(0, 0, 400, 200), 800, 400);
        var overlay = new DiffOverlay(null);
        overlay.SetHighlights([.. s_kinds.Select(static (kind, i) => new DiffHighlight(i + 1, kind, new PixelBounds(20 + (190 * i), 30, 160, 90), new PixelBounds(20 + (190 * i), 30, 18, 18)))], view);
        var builder = new DisplayListBuilder(new SizeF(400, 200));

        overlay.Render(builder, new SceneMetrics([], new SizeF(400, 200)), default);

        DisplayListSnapshot.AssertMatches(builder.Build(), RepositoryFiles.Path(Snapshots + "overlay.dl.txt"));
    }

    [TestMethod]
    public void TheLegend_IsThatOfTheSnapshot()
    {
        DiffLegendRow[] rows =
        [
            DiffLegend.Describe(1, [Changed("slide:256/shape:2", "fill")]),
            DiffLegend.Describe(2, [DiffChange.Added(DiffElementKind.Shape, ElementRef.Parse("slide:256/shape:3"))]),
            DiffLegend.Describe(null, [Changed("slide:256", "hidden")]),
        ];
        var builder = new DisplayListBuilder(new SizeF(500, 100));

        DiffLegend.Draw(builder, rows, 4, new PixelBounds(10, 10, 480, 80), builder.AddPaint(new SolidPaint(new ColorF(0, 0, 0, 1))));

        DisplayListSnapshot.AssertMatches(builder.Build(), RepositoryFiles.Path(Snapshots + "legend.dl.txt"));
    }

    [TestMethod]
    public void EveryKind_HasItsOwnColorAndDashes()
    {
        Assert.HasCount(s_kinds.Length, s_kinds.Select(DiffOverlay.GetColor).Distinct());
        Assert.HasCount(s_kinds.Length, s_kinds.Select(static kind => string.Join(' ', DiffOverlay.GetDashes(kind).ToArray())).Distinct());
    }

    [TestMethod]
    public void ARow_NamesTheKindTheRefAndWhatChanged()
    {
        DiffChange fill = Changed("slide:256/shape:2", "fill");
        DiffChange name = Changed("slide:256/shape:4", "name");
        var added = DiffChange.Added(DiffElementKind.Shape, ElementRef.Parse("slide:256/shape:3"));

        Assert.AreEqual("changed slide:256/shape:2  shape fill", DiffLegend.Describe(1, [fill]).Text);
        Assert.AreEqual("changed slide:256/shape:2 +1  shape fill, shape name", DiffLegend.Describe(1, [fill, name]).Text);
        Assert.AreEqual("added slide:256/shape:3  shape  not shown", DiffLegend.Describe(null, [added]).Text);

        // Changes of different kinds in one region are a change of it.
        Assert.AreEqual(DiffChangeKind.Changed, DiffLegend.Describe(1, [added, fill]).Kind);
    }

    [TestMethod]
    public void ALongRow_IsCut()
    {
        string cut = DiffLegend.Shorten(new string('n', 200), 100);

        Assert.EndsWith("n...", cut);
        Assert.IsLessThanOrEqualTo(100f, MarkGlyphs.Measure(cut, 9));
        Assert.AreEqual("short", DiffLegend.Shorten("short", 100));
        Assert.AreEqual(string.Empty, DiffLegend.Shorten("nothing", 3));
    }

    [TestMethod]
    public void EveryCharacterOfARef_IsDrawn()
    {
        foreach (char c in "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789:/.,-+_[]")
        {
            var builder = new DisplayListBuilder(new SizeF(20, 20));
            MarkGlyphs.Draw(builder, c.ToString(), 2, 2, 12, 1, builder.AddPaint(new SolidPaint(new ColorF(0, 0, 0, 1))));

            Assert.IsGreaterThan(0f, MarkGlyphs.Measure(c.ToString(), 12), c.ToString());
            Assert.IsFalse(builder.Build().Commands.IsEmpty, c.ToString());
        }
    }

    private static DiffChange Changed(string reference, string property)
    {
        var element = ElementRef.Parse(reference);
        return DiffChange.Changed(reference.Contains('/', StringComparison.Ordinal) ? DiffElementKind.Shape : DiffElementKind.Slide, element, element, property, System.Text.Json.JsonElement.Parse("1"), System.Text.Json.JsonElement.Parse("2"));
    }
}
