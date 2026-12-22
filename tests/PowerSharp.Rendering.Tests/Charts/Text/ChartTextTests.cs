// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.RichText;

namespace PowerSharp.Rendering.Tests.Charts.Text;

[TestClass]
public sealed class ChartTextTests
{
    // Of the font of the deck: 5 pt for a character and 12 pt for a line at 10 pt.
    [TestMethod]
    [DataRow("abcd", 20.0, 12.0)]
    [DataRow("ab\ncdef", 20.0, 24.0)]
    [DataRow("abcdef", 30.0, 12.0)]
    public void Measure_PlainText_HasTheSizeOfItsLines(string text, double width, double height)
    {
        using var deck = new ChartTestDeck();
        ChartTextBlock block = deck.NewMeasurer(deck.AddChart()).Measure(new ChartTextInput(text, ChartTestDeck.Style()));

        Assert.AreEqual(width, block.Width, 0.01);
        Assert.AreEqual(height, block.Height, 0.01);
        Assert.AreEqual(12, block.LineHeight, 0.01);
    }

    [TestMethod]
    public void Measure_LineOfAChart_IsAsHighAsItsFontAndNotAsOnASlide()
    {
        // The ascent and the descent of this font are 0.8 and 0.2 em; a line of a slide has 1.2 em with every font.
        using var deck = new FitTestDeck(ascent: 800);
        ChartFrame frame = ChartTestDeck.NewFrame();
        deck.Slide.Shapes.Shapes.Add(frame);

        Assert.AreEqual(10, ChartTextMeasurer.Create(deck.Fonts, frame).Measure(new ChartTextInput("a", ChartTestDeck.Style())).Height, 0.01);
    }

    [TestMethod]
    public void Measure_WithWidth_BreaksLines()
    {
        using var deck = new ChartTestDeck();
        ChartTextBlock block = deck.NewMeasurer(deck.AddChart()).Measure(new ChartTextInput("abcd efgh", ChartTestDeck.Style()), 30);

        Assert.AreEqual(2, block.LineCount);
        Assert.AreEqual(24, block.TextHeight, 0.01);
    }

    [TestMethod]
    [DataRow(-90.0, 12.0, 40.0)]
    [DataRow(90.0, 12.0, 40.0)]
    [DataRow(180.0, 40.0, 12.0)]

    // (40 + 12) / sqrt(2)
    [DataRow(-45.0, 36.77, 36.77)]
    public void Measure_Turned_HasTheBoxAroundTheTurnedText(double degrees, double width, double height)
    {
        using var deck = new ChartTestDeck();
        ChartTextBlock block = deck.NewMeasurer(deck.AddChart()).Measure(new ChartTextInput("abcdefgh", ChartTestDeck.Style()), rotationDegrees: degrees);

        Assert.AreEqual(width, block.Width, 0.01);
        Assert.AreEqual(height, block.Height, 0.01);
    }

    [TestMethod]
    [DataRow(VerticalTextKind.Vertical, 0.0, 90.0)]
    [DataRow(VerticalTextKind.Vertical270, 0.0, -90.0)]
    [DataRow(VerticalTextKind.Horizontal, 30.0, 30.0)]

    // The value of files for an automatic rotation.
    [DataRow(VerticalTextKind.Horizontal, -1000.0, 0.0)]
    public void Rotation_DirectionAndRotation_AddUp(VerticalTextKind direction, double rotation, double expected)
    {
        Chart chart = ChartTestDeck.NewFrame().Chart;
        chart.TextFormat.Body.VerticalType = direction;
        chart.TextFormat.Body.Rotation = Angle.FromDegrees(rotation);

        Assert.AreEqual(expected, new ChartTextInput("a", new ChartTextStyle(10, false, ChartTestDeck.Solid(0), chart.TextFormat)).RotationDegrees, 1e-6);
    }

    [TestMethod]
    public void Style_ClosestFormat_Wins()
    {
        Chart chart = ChartTestDeck.NewFrame().Chart;
        Legend legend = chart.ShowLegend();
        chart.TextFormat.DefaultRun.Size = Length.FromPoints(14);
        chart.TextFormat.DefaultRun.Bold = true;
        legend.TextFormat.DefaultRun.Size = Length.FromPoints(8);

        var style = new ChartTextStyle(10, false, ChartTestDeck.Solid(7), legend.TextFormat, chart.TextFormat);

        Assert.AreEqual(8, style.Size, 1e-9);
        Assert.IsTrue(style.IsBold);
        Assert.AreEqual(ChartTestDeck.Solid(7), style.Color);
    }

    [TestMethod]
    public void Measure_RichText_KeepsTheSizesOfItsRuns()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        ChartTitle title = chart.SetTitle("ab");
        title.Text!.Rich!.Paragraphs[0].AppendRun("cd").Properties.Size = Length.FromPoints(20);

        ChartTextBlock block = deck.NewMeasurer(chart).Measure(new ChartTextInput(title.Text.Rich, ChartTestDeck.Style()));

        // Two characters of 10 pt and two of 20 pt.
        Assert.AreEqual(30, block.Width, 0.01);
        Assert.AreEqual(24, block.Height, 0.01);
    }

    [TestMethod]
    [DataRow(0.0)]
    [DataRow(-90.0)]
    public void Emit_Text_IsCenteredAndKeepsItsSource(double degrees)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        ScenePage page = deck.Draw(chart, scene =>
        {
            ChartTextBlock block = scene.Text.Measure(new ChartTextInput("abcd", ChartTestDeck.Style()), rotationDegrees: degrees);
            new ChartTextEmitter(scene.Element, scene.ToPage).Emit(block, new ChartRect(100, 100, 60, 40));
        });

        ChartTestDeck.AssertItems("abcd", ChartTestDeck.Texts(page));

        // The middle of the box is at (130, 120) of the chart, which is at (100, 50) of the slide; the text is 20 pt long.
        Command transform = page.DisplayList.Commands.ToArray().First(static command => command.Opcode == Opcode.PushTransform);
        Primitives.Geometry.PointF start = ((Graphics.Text.GlyphRun)page.DisplayList.Resources.GlyphRuns[page.DisplayList.Commands.ToArray().Single(static command => command.Opcode == Opcode.DrawGlyphRun).AsDrawGlyphRun(page.DisplayList.Payloads).GlyphRun]).Origin;
        var origin = System.Numerics.Vector2.Transform(new System.Numerics.Vector2(start.X, start.Y), transform.AsPushTransform(page.DisplayList.Payloads).Transform);
        Assert.AreEqual(degrees == 0 ? 220 : 180, degrees == 0 ? origin.X : origin.Y, 0.02);
    }
}
