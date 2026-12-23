// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Charts;

namespace PowerSharp.Tests.Charts.Effective;

/// <summary>Extended charts take their look from their style parts, as measured in PowerPoint 16.0 build 20625.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-092")]
public sealed class ExtendedStyleLookTests
{
    private static readonly ColorSpec s_text = ColorSpec.FromScheme(SchemeColor.Text1);

    private static ChartStyleEntry NewEntry(ChartStyleElement element, ShapeFormat? shape, RunProperties? run)
    {
        return new ChartStyleEntry(element, null, null, null, null, shape, run, null, null, default, null, null, null, null, null);
    }

    [TestMethod]
    public void EntriesThatSayNothing_HaveSmallTextAndThinLines()
    {
        var look = new ExtendedStyleLook(new ChartStylePart(1, [], []), ExtendedChartLayout.Pareto, null);

        Assert.AreEqual(Length.FromPoints(8), look.SizeOf(ChartTextRole.Other));
        Assert.AreEqual(s_text, look.ColorOf(ChartTextRole.ChartTitle));
        Assert.IsNull(look.Structure(ChartFormatRole.MajorGridlines).Line);
        Assert.AreEqual(new SolidFill(s_text), look.Pareto(s_text).Line!.Fill);
        Assert.IsNull(look.Data(s_text).Line);
    }

    [TestMethod]
    public void Entries_GiveSizeColorAndLine()
    {
        var red = ColorSpec.FromSrgb(255, 0, 0);
        var run = new RunProperties { Size = Length.FromPoints(12), Fill = new SolidFill(red) };
        var shape = new ShapeFormat { Line = new LineProperties(Length.FromPoints(2), fill: new SolidFill(red)) };
        var look = new ExtendedStyleLook(new ChartStylePart(1, [NewEntry(ChartStyleElement.CategoryAxis, null, run), NewEntry(ChartStyleElement.GridlineMajor, shape, null)], []), ExtendedChartLayout.Waterfall, null);

        Assert.AreEqual(Length.FromPoints(12), look.SizeOf(ChartTextRole.Other));
        Assert.AreEqual(red, look.ColorOf(ChartTextRole.Other));
        Assert.AreEqual(Length.FromPoints(2), look.Structure(ChartFormatRole.MajorGridlines).Line!.Width);
    }

    // PowerPoint draws no chart area for a chart that declares none, whatever its style part says.
    [TestMethod]
    public void ChartArea_IsNotTakenFromTheStyle()
    {
        var shape = new ShapeFormat { Fill = new SolidFill(ColorSpec.FromSrgb(255, 0, 0)) };
        var look = new ExtendedStyleLook(new ChartStylePart(1, [NewEntry(ChartStyleElement.ChartArea, shape, null)], []), ExtendedChartLayout.Treemap, null);

        Assert.IsNull(look.Structure(ChartFormatRole.ChartArea).Fill);
    }

    [TestMethod]
    public void DataColor_StartsAgainWithTheNextVariation()
    {
        var red = ColorSpec.FromSrgb(255, 0, 0);
        var blue = ColorSpec.FromSrgb(0, 0, 255);
        var darker = ColorTransform.LuminanceModulation(Ratio.FromPercent(60));
        var colors = new ChartColorStylePart(10, default, "cycle", [red, blue], [new ColorVariation([]), new ColorVariation([darker])], []);

        Assert.AreEqual(red, ExtendedStyleLook.DataColor(colors, 0));
        Assert.AreEqual(blue, ExtendedStyleLook.DataColor(colors, 1));
        Assert.AreEqual(red.AddTransform(darker), ExtendedStyleLook.DataColor(colors, 2));
        Assert.AreEqual(red, ExtendedStyleLook.DataColor(colors, 4));
    }

    // A new chart has no formats of its own that would hide the style part, which the file brings back.
    [TestMethod]
    [DataRow(ChartType.Waterfall)]
    [DataRow(ChartType.Treemap)]
    [DataRow(ChartType.Pareto)]
    public void NewChart_ReadsItsStylePartsAgain(ChartType type)
    {
        var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts.Single(static layout => layout.Name == "Blank"));
        _ = presentation.Slides[0].Shapes.Shapes.AddChart(type, new Rect2D(Length.Zero, Length.Zero, Length.FromPoints(400), Length.FromPoints(300)));

        Chart chart = ChartDeck.FrameOf(Presentation.Load(new MemoryStream(ChartDeck.Save(presentation)))).Chart;

        Assert.IsNotNull(chart.StylePart);
        Assert.IsNotNull(chart.ColorStylePart);
        Assert.IsNull(chart.Series[0].Format.Fill);
    }
}
