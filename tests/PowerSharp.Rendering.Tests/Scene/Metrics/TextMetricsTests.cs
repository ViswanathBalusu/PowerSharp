// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Scene.Tables;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Tests.Tables;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Metrics;

/// <summary>How texts fit (T24.16.02, FR-SCN-451). The default insets are 7.2 points at the sides and 3.6 above and below.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-451")]
public sealed class TextMetricsTests
{
    private const float Tolerance = 0.02f;

    /// <summary>The place of the text on the page does not depend on the direction of its lines.</summary>
    [TestMethod]
    [DataRow(VerticalTextKind.Horizontal)]
    [DataRow(VerticalTextKind.Vertical)]
    [DataRow(VerticalTextKind.Vertical270)]
    [DataRow(VerticalTextKind.EastAsianVertical)]
    public void Available_IsTheTextRectangleInsideTheInsets(VerticalTextKind direction)
    {
        using TestSceneEnvironment scene = NewScene(200, 100, out AutoShape shape);
        Write(shape, 12, "word");
        shape.TextBody!.Properties.VerticalType = direction;

        TextMetrics text = Get(scene, shape);

        AssertBounds(107.2f, 53.6f, 185.6f, 92.8f, text.AvailableBounds);
        Assert.IsTrue(text.ContentBounds.Left >= 107 && text.ContentBounds.Right <= 293 && text.ContentBounds.Top >= 53 && text.ContentBounds.Bottom <= 147, text.ToString());
        Assert.AreEqual((0f, 0, 1, 12f, 1f), (text.OverflowPoints, text.OverflowLines, text.LineCount, text.MinFontSize, text.FontScaleApplied));
    }

    [TestMethod]
    public void ATurnedShape_HasTheBoundsOfItsTurnedText()
    {
        using TestSceneEnvironment scene = NewScene(200, 100, out AutoShape shape);
        Write(shape, 12, "word");
        shape.Transform = shape.Transform! with { Rotation = Angle.FromDegrees(90) };

        // Around (200, 100).
        AssertBounds(153.6f, 7.2f, 92.8f, 185.6f, Get(scene, shape).AvailableBounds);
    }

    /// <summary>Five lines in a place of 22.8 points: as many as fit from the top, and none of those from the middle on both sides.</summary>
    [TestMethod]
    [DataRow(TextAnchor.Top)]
    [DataRow(TextAnchor.Center)]
    [DataRow(TextAnchor.Bottom)]
    public void Overflow_CountsTheLinesThatReachOut(TextAnchor anchor)
    {
        using TestSceneEnvironment scene = NewScene(200, 30, out AutoShape shape);
        Write(shape, 12, "a", "b", "c", "d", "e");
        shape.TextBody!.Properties.Anchor = anchor;

        TextMetrics text = Get(scene, shape);

        float line = text.ContentBounds.Height / 5;
        int fits = anchor == TextAnchor.Center ? 1 : (int)(22.8f / line);
        Assert.AreEqual(5, text.LineCount);
        Assert.AreEqual(text.ContentBounds.Height - 22.8f, text.OverflowPoints, Tolerance);
        Assert.AreEqual(5 - fits, text.OverflowLines);
    }

    /// <summary>A superscript is drawn smaller, but its size is that of its run.</summary>
    [TestMethod]
    public void MinFontSize_IsTheSizeOfTheRuns()
    {
        using TestSceneEnvironment scene = NewScene(200, 100, out AutoShape shape);
        Write(shape, 20, "big");
        RunProperties raised = Format(14);
        raised.Baseline = Ratio.FromPercent(30);
        _ = shape.TextBody!.Paragraphs[0].AppendRun("2", raised);

        Assert.AreEqual(14, Get(scene, shape).MinFontSize, Tolerance);
    }

    [TestMethod]
    public void Autofit_GivesTheScaleAndTheSizesThatAreDrawn()
    {
        using TestSceneEnvironment scene = NewScene(200, 100, out AutoShape shape);
        Write(shape, 20, "word");
        shape.TextBody!.Properties.Autofit = new Autofit.Normal(Ratio.FromPercent(50));

        TextMetrics text = Get(scene, shape);

        Assert.AreEqual(text.FontScaleApplied * 20, text.MinFontSize, 0.51f);
    }

    [TestMethod]
    public void Cells_HaveTheirOwnText_AndShapesWithoutTextNone()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100, 50], [40]);
        TableTestDeck.Write(table[0, 1], "7");

        SceneMetrics metrics = TableDrawing.Build(deck).Metrics;

        Assert.IsNull(metrics.Find(ElementRef.Of(table))!.Text);
        Assert.IsNull(metrics.Find(ElementRef.Of(table[0, 0]))!.Text);
        AssertBounds(207.2f, 53.6f, 35.6f, 32.8f, metrics.Find(ElementRef.Of(table[0, 1]))!.Text!.AvailableBounds);
    }

    private static TestSceneEnvironment NewScene(double width, double height, out AutoShape shape)
    {
        var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
        shape = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestSceneEnvironment.Box(100, 50, width, height), "x");
        shape.TextBody!.Paragraphs[0].RemoveItemAt(0);
        return scene;
    }

    private static void Write(AutoShape shape, double size, params string[] paragraphs)
    {
        for (int i = 0; i < paragraphs.Length; i++)
        {
            Paragraph paragraph = i == 0 ? shape.TextBody!.Paragraphs[0] : shape.TextBody!.AddParagraph();
            _ = paragraph.AppendRun(paragraphs[i], Format(size));
        }
    }

    private static RunProperties Format(double size)
    {
        return new RunProperties { Language = "en-US", Size = Length.FromPoints(size), Latin = new TextFont(TestFonts.DefaultRegularFamily) };
    }

    private static TextMetrics Get(TestSceneEnvironment scene, Shape shape)
    {
        return scene.BuildSlide(0).Metrics.Find(ElementRef.Of(shape))!.Text!;
    }

    private static void AssertBounds(float x, float y, float width, float height, RectangleF actual)
    {
        Assert.AreEqual(x, actual.X, Tolerance, actual.ToString());
        Assert.AreEqual(y, actual.Y, Tolerance, actual.ToString());
        Assert.AreEqual(width, actual.Width, Tolerance, actual.ToString());
        Assert.AreEqual(height, actual.Height, Tolerance, actual.ToString());
    }
}
