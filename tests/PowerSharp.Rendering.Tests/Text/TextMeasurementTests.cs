// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Tests.Text;

/// <summary>Measuring text (T12.13.01). At 20 pt a character is 10 pt wide and a line 24 pt high with its baseline at 16 / 20 of the font size and the gap above it.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-310")]
public sealed class TextMeasurementTests
{
    [TestMethod]
    public void Paragraphs_HaveTheirLinesAndBoxes()
    {
        using var deck = new FitTestDeck();
        TextBody body = deck.AddTextBox("aaaa aaaa\nbb", 60, 72);
        long version = deck.Presentation.Version;

        TextMeasurement result = Measure(deck, body);

        Assert.HasCount(2, result.Paragraphs);
        Assert.AreEqual((0, 2), (result.Paragraphs[0].ParagraphIndex, result.Paragraphs[0].LineCount));
        AssertBox(new RectangleF(0, 0, 40, 48), result.Paragraphs[0].Bounds!.Value.Frame);
        AssertBox(new RectangleF(100, 100, 40, 48), result.Paragraphs[0].Bounds!.Value.Slide);
        AssertBox(new RectangleF(100, 148, 20, 24), result.Paragraphs[1].Bounds!.Value.Slide);
        AssertBox(new RectangleF(100, 100, 40, 72), result.Bounds.Slide);
        Assert.IsTrue(result.Overflow.Fits);
        Assert.AreEqual(LayoutAutofitKind.Shape, result.Autofit!.Kind, "A text box grows with its text.");
        Assert.AreEqual(version, deck.Presentation.Version);
    }

    [TestMethod]
    public void EmuValues_AreThePointsOfTheSlide()
    {
        using var deck = new FitTestDeck();
        MeasuredBox box = Measure(deck, deck.AddTextBox("aa")).Paragraphs[0].Bounds!.Value;

        Assert.AreEqual(FitTestDeck.Bounds(100, 100, 20, 24), box.SlideBounds);
        Assert.AreEqual(new Point2D(Length.FromPoints(1.5), Length.FromPoints(2)), new MeasuredPoint(default, new PointF(1.5f, 2)).SlidePosition);
    }

    [TestMethod]
    public void Runs_AreSplitAtLinesAndAtOtherRuns()
    {
        using var deck = new FitTestDeck();
        TextBody body = deck.AddTextBox("aa", 50, 48);
        body.Paragraphs[0].AppendRun("bb bb");
        FitTestDeck.SetSize(body, 20);

        IReadOnlyList<RunMeasurement> runs = Measure(deck, body).Paragraphs[0].Runs;

        // "aabb " and "bb"
        CollectionAssert.AreEqual(new[] { (0, 0, 0, 2), (0, 1, 2, 2), (1, 1, 5, 2) }, runs.Select(static r => (r.LineIndex, r.ItemIndex, r.Start, r.Length)).ToArray());
        AssertBox(new RectangleF(20, 0, 20, 24), runs[1].Bounds.Frame);
        AssertBox(new RectangleF(100, 124, 20, 24), runs[2].Bounds.Slide);
        Assert.AreEqual(runs[0].Baseline.Slide.Y + 24, runs[2].Baseline.Slide.Y, 0.01f);
    }

    [TestMethod]
    public void OverflowAndAutofit_AreThoseOfTheLayout()
    {
        using var deck = new FitTestDeck();
        TextMeasurement tooHigh = Measure(deck, deck.AddTextBox("a\nb\nc", 100, 48));
        TextMeasurement scaled = Measure(deck, deck.AddTextBox("a", 100, 48, new Autofit.Normal(Ratio.FromPercent(50))));

        Assert.IsFalse(tooHigh.Overflow.Fits);
        Assert.AreEqual(24f, tooHigh.Overflow.ExcessHeightPt, 0.01f);
        Assert.AreEqual(LayoutAutofitKind.Normal, scaled.Autofit!.Kind);
    }

    [TestMethod]
    [DataRow(0.0, VerticalTextKind.Horizontal)]
    [DataRow(30.0, VerticalTextKind.Horizontal)]
    [DataRow(200.0, VerticalTextKind.Vertical)]
    [DataRow(0.0, VerticalTextKind.Vertical270)]
    public void Baselines_AreWhereTheGlyphsAreDrawn(double rotation, VerticalTextKind direction)
    {
        using var deck = new FitTestDeck();
        TextBody body = deck.AddTextBox("aaaa aaaa\nbb", 60, 80);
        body.Properties.InsetLeft = Length.FromPoints(7);
        body.Properties.VerticalType = direction;
        var shape = (AutoShape)body.Owner!;
        shape.Transform = shape.Transform! with { Rotation = Angle.FromDegrees(rotation) };

        AssertLikeRendering(deck, Measure(deck, body));
    }

    [TestMethod]
    [Requirement("FR-TBL-008")]
    public void Cells_AreMeasuredInTheirTable()
    {
        using var deck = new FitTestDeck();
        Table table = deck.Slide.Shapes.Shapes.AddTable(2, 2, FitTestDeck.Bounds(100, 100, 200, 60));
        table.Rows[0].Cells[0].TextBody!.Paragraphs[0].AppendRun("a a a a a a a a a a a a a a a a a a a a");
        TextBody body = table.Rows[1].Cells[1].TextBody!;
        body.Paragraphs[0].AppendRun("bb");

        TextMeasurement result = Measure(deck, body);

        Assert.IsGreaterThan(130f, result.Bounds.Slide.Top, "The first row is higher than it says.");
        Assert.AreEqual(200f, result.FrameToSlide.M31, 0.01f);
        AssertLikeRendering(deck, result);
    }

    [TestMethod]
    public void BodyWithoutAnArea_IsRejected()
    {
        using var deck = new FitTestDeck();
        TextBody body = deck.AddTextBox("a", 0, 0);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => body.MeasureText(new MeasureOptions { Fonts = deck.Fonts }));
        _ = Assert.ThrowsExactly<OperationCanceledException>(() => body.MeasureText(null, new CancellationToken(canceled: true)));
    }

    private static TextMeasurement Measure(FitTestDeck deck, TextBody body)
    {
        return body.MeasureText(new MeasureOptions { Fonts = deck.Fonts });
    }

    private static void AssertBox(RectangleF expected, RectangleF actual)
    {
        Assert.AreEqual(expected.X, actual.X, 0.01f);
        Assert.AreEqual(expected.Y, actual.Y, 0.01f);
        Assert.AreEqual(expected.Width, actual.Width, 0.01f);
        Assert.AreEqual(expected.Height, actual.Height, 0.01f);
    }

    /// <summary>Every measured baseline is the origin of a glyph run of the rendered slide.</summary>
    private static void AssertLikeRendering(FitTestDeck deck, TextMeasurement measured)
    {
        List<Vector2> drawn = GetOrigins(deck);
        List<RunMeasurement> runs = [.. measured.Paragraphs.SelectMany(static p => p.Runs)];
        Assert.IsNotEmpty(runs);
        foreach (RunMeasurement run in runs)
        {
            var place = new Vector2(run.Baseline.Slide.X, run.Baseline.Slide.Y);
            Assert.IsTrue(drawn.Exists(origin => Vector2.Distance(origin, place) < 0.02f), $"{place} is not in {string.Join(' ', drawn)}");
        }
    }

    private static List<Vector2> GetOrigins(FitTestDeck deck)
    {
        using var session = RenderSession.Create(deck.Presentation, new RenderOptions(), deck.Fonts);
        ScenePage page = session.BuildPage(new PageRef(ScenePageKind.Slide, 0, AgentInterface.ElementRef.Of(deck.Slide)));
        var transforms = new Stack<Matrix3x2>([Matrix3x2.Identity]);
        var origins = new List<Vector2>();
        foreach (Command command in page.DisplayList.Commands)
        {
            switch (command.Opcode)
            {
                case Opcode.PushTransform:
                    transforms.Push(command.AsPushTransform(page.DisplayList.Payloads).Transform * transforms.Peek());
                    break;
                case Opcode.PopTransform:
                    _ = transforms.Pop();
                    break;
                case Opcode.DrawGlyphRun:
                    PointF origin = ((GlyphRun)page.DisplayList.Resources.GlyphRuns[command.AsDrawGlyphRun(page.DisplayList.Payloads).GlyphRun]).Origin;
                    origins.Add(Vector2.Transform(new Vector2(origin.X, origin.Y), transforms.Peek()));
                    break;
                default:
                    break;
            }
        }

        return origins;
    }
}
