// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Charts;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Charts.Effective;

/// <summary>TR-CHM-008, T16.16.02: the chains of spec 16 section 6.1.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-005")]
[Requirement("FR-CHM-010")]
[Requirement("FR-CHM-194")]
[Requirement("FR-CHM-401")]
public sealed class ChartFormatResolverTests
{
    private const string Red = "<c:spPr><a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill></c:spPr>";

    private static string Describe(Chart chart, EffectiveValue<Fill> fill)
    {
        return ChartStyleDeck.Hex(chart, fill.Value) + " " + fill.Source;
    }

    [TestMethod]
    public void APoint_InheritsFromItsSeries()
    {
        Chart chart = ChartStyleDeck.Load(inSeries: Red, afterSeries: "<c:dPt><c:idx val=\"1\"/><c:spPr><a:ln w=\"25400\"/></c:spPr></c:dPt>");
        ChartSeries series = chart.Series[0];
        EffectiveShapeFormat point = series.PointFormats[0].Format.GetEffective();

        Assert.AreEqual("FF0000 Declared", Describe(chart, series.Format.GetEffective().Fill));
        Assert.AreEqual("FF0000 Inherited", Describe(chart, point.Fill));
        Assert.AreSame(series.Format, point.Fill.SourceNode);
        Assert.AreEqual((Length.FromPoints(2), SourceLevel.Declared), (point.Line.Width.Value, point.Line.Width.Source));
        Assert.AreEqual("FF0000 Inherited", Describe(chart, chart.GetEffective().Series[0].GetPoint(0).Format.Fill));
    }

    [TestMethod]
    public void ADeclaredNoFill_StopsTheChain()
    {
        Chart chart = ChartStyleDeck.Load(inSeries: Red, afterSeries: "<c:dPt><c:idx val=\"1\"/><c:spPr><a:noFill/></c:spPr></c:dPt>");
        EffectiveShapeFormat point = chart.Series[0].PointFormats[0].Format.GetEffective();
        Assert.IsInstanceOfType<NoFill>(point.Fill.Value);
        Assert.AreEqual(SourceLevel.Declared, point.Fill.Source);

        chart.Format.Fill = Fill.None;
        chart.Style = new ChartStyle(42);
        Assert.IsInstanceOfType<NoFill>(chart.Format.GetEffective().Fill.Value);
        chart.Format.Fill = null;
        Assert.AreEqual("000000 Automatic", Describe(chart, chart.Format.GetEffective().Fill));
    }

    [TestMethod]
    public void AMarker_InheritsFromTheMarkerOfTheSeries()
    {
        const string SeriesMarker = "<c:marker><c:symbol val=\"star\"/><c:size val=\"9\"/>" + Red + "</c:marker>";
        Chart chart = ChartStyleDeck.Load(group: ChartStyleDeck.Lines, inSeries: SeriesMarker, afterSeries: "<c:dPt><c:idx val=\"1\"/><c:marker><c:symbol val=\"x\"/></c:marker></c:dPt><c:dPt><c:idx val=\"2\"/><c:marker><c:symbol val=\"none\"/></c:marker></c:dPt>");
        EffectiveChartSeries series = chart.GetEffective().Series[0];

        Assert.AreEqual((MarkerSymbol.Star, SourceLevel.Declared, 9), (series.Marker!.Symbol.Value, series.Marker.Symbol.Source, series.Marker.Size.Value));
        EffectiveMarker first = series.GetPoint(0).Marker!;
        Assert.AreEqual((MarkerSymbol.Star, SourceLevel.Inherited, "FF0000 Inherited"), (first.Symbol.Value, first.Symbol.Source, Describe(chart, first.Format.Fill)));
        EffectiveMarker second = series.GetPoint(1).Marker!;
        Assert.AreEqual((MarkerSymbol.X, SourceLevel.Declared, 9, SourceLevel.Inherited), (second.Symbol.Value, second.Symbol.Source, second.Size.Value, second.Size.Source));
        Assert.AreEqual((true, false), (second.IsVisible, series.GetPoint(2).Marker!.IsVisible));
        Assert.AreEqual("FF0000 Inherited", Describe(chart, chart.Series[0].PointFormats[0].Marker!.Format.GetEffective().Fill));
    }

    [TestMethod]
    public void AMarkerWithASymbolOnly_HasFivePoints()
    {
        Chart chart = ChartStyleDeck.Load(group: ChartStyleDeck.Lines, inSeries: "<c:marker><c:symbol val=\"star\"/></c:marker>");
        EffectiveMarker marker = chart.GetEffective().Series[0].Marker!;
        Assert.AreEqual((5, SourceLevel.BuiltInDefault), (marker.Size.Value, marker.Size.Source));
        chart.Series[0].Marker!.Symbol = MarkerSymbol.Auto;
        marker = chart.GetEffective().Series[0].Marker!;
        Assert.AreEqual((MarkerSymbol.Diamond, SourceLevel.Automatic, 6, SourceLevel.Automatic), (marker.Symbol.Value, marker.Symbol.Source, marker.Size.Value, marker.Size.Source));
    }

    [TestMethod]
    public void ALabel_InheritsFromTheSeriesAndTheGroup()
    {
        Chart chart = ChartStyleDeck.Load();
        ChartSeries series = chart.Series[0];
        DataLabel label = series.GetOrCreateDataLabels().GetOrCreateLabel(1);
        Assert.IsInstanceOfType<NoFill>(label.Format.GetEffective().Fill.Value);
        Assert.AreEqual(SourceLevel.BuiltInDefault, label.Format.GetEffective().Fill.Source);

        series.Group.GetOrCreateDataLabels().Format.Fill = new SolidFill(ColorSpec.FromSrgb(0, 0, 255));
        Assert.AreEqual("0000FF Inherited", Describe(chart, label.Format.GetEffective().Fill));
        Assert.AreEqual("0000FF Inherited", Describe(chart, series.DataLabels!.Format.GetEffective().Fill));
        series.DataLabels.Format.Fill = new SolidFill(ColorSpec.FromSrgb(0, 255, 0));
        Assert.AreEqual("00FF00 Inherited", Describe(chart, label.Format.GetEffective().Fill));
        label.Format.Fill = new SolidFill(ColorSpec.FromSrgb(255, 0, 0));
        Assert.AreEqual("FF0000 Declared", Describe(chart, label.Format.GetEffective().Fill));
    }

    [TestMethod]
    public void TheOverridesOfTheChart_ChangeItsColors()
    {
        Chart chart = ChartStyleDeck.Load();
        EffectiveChart before = chart.GetEffective();
        var colors = new ThemeOverride { Colors = before.Theme!.Colors };
        colors.Colors!.Accent1 = ColorSpec.FromSrgb(1, 2, 3);
        chart.LoadThemeOverride(colors);
        chart.RoundedCorners = !chart.RoundedCorners;
        Assert.AreEqual("010203", ChartStyleDeck.Hex(chart, chart.Series[0].GetAutomaticColor()));
        Assert.AreEqual(SourceLevel.Declared, chart.GetEffective().Theme!.ColorsSource);

        ColorMap map = before.Theme.ColorMap;
        map.Accent1 = ThemeColorSlot.Accent2;
        chart.ColorMapOverride = map;
        Assert.AreEqual("ED7D31", ChartStyleDeck.Hex(chart, chart.Series[0].GetAutomaticColor()));
    }

    [TestMethod]
    public void ASnapshot_IsKeptUntilSomethingChanges()
    {
        Chart chart = ChartStyleDeck.Load(3);
        EffectiveChart first = chart.GetEffective();
        Assert.AreSame(first, chart.GetEffective());
        Assert.AreSame(chart.Series[0].Format.GetEffective(), chart.Series[0].Format.GetEffective());

        chart.Series[0].Format.Fill = new SolidFill(ColorSpec.FromSrgb(255, 0, 0));
        Assert.AreNotSame(first, chart.GetEffective());
        Assert.AreEqual("4472C4 Automatic", Describe(chart, first.Series[0].GetPoint(0).Format.Fill));
        Assert.AreEqual("FF0000 Inherited", Describe(chart, chart.GetEffective().Series[0].GetPoint(0).Format.Fill));
    }

    [TestMethod]
    public void AnExplanation_HasEveryLevelInOrder()
    {
        Chart chart = ChartStyleDeck.Load(inSeries: Red, afterSeries: "<c:dPt><c:idx val=\"1\"/><c:spPr><a:ln w=\"25400\"/></c:spPr></c:dPt>");
        ChartElementFormat point = chart.Series[0].PointFormats[0].Format;

        EffectiveExplanation fill = point.Explain(ShapeFormatProperty.Fill);
        Assert.AreEqual("Declared Inherited Automatic BuiltInDefault", string.Join(' ', fill.Steps.Select(static step => step.Level)));
        Assert.AreEqual("Inherit Declared Declared Declared", string.Join(' ', fill.Steps.Select(static step => step.State)));
        Assert.AreEqual((SourceLevel.Inherited, 1), (fill.Source, fill.EffectiveStepIndex));
        Assert.AreSame(chart.Series[0].Format, fill.SourceNode);

        Assert.AreEqual((SourceLevel.Declared, (object)Length.FromPoints(2)), (point.Explain(ShapeFormatProperty.LineWidth).Source, point.Explain(ShapeFormatProperty.LineWidth).Value));
        foreach (ShapeFormatProperty property in Enum.GetValues<ShapeFormatProperty>())
        {
            Assert.IsGreaterThan(1, point.Explain(property).Steps.Count);
        }

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => point.Explain((ShapeFormatProperty)99));
    }

    [TestMethod]
    public void AChartOutsideAPresentation_HasNoTheme()
    {
        var chart = new Chart();
        Assert.IsNull(chart.GetEffective().Theme);
        Assert.IsInstanceOfType<NoFill>(chart.GetEffective().ChartArea.Fill.Value);
        Assert.AreEqual(SourceLevel.BuiltInDefault, chart.GetEffective().ChartArea.Fill.Source);
    }

    [TestMethod]
    public void AStylePart_ChangesNothing()
    {
        // The parts for styles are kept with the chart and never read for a value.
        Chart plain = ChartStyleDeck.Load(2, 5);
        var deck = new ChartDeck
        {
            Theme = ChartStyleDeck.Theme,
            Space = "<c:style val=\"5\"/><c:chart><c:plotArea><c:barChart>" + ChartDeck.Series + ChartDeck.AxisIds + "</c:barChart>" + ChartDeck.Axes + "</c:plotArea></c:chart>",
            More = static (builder, slide, chart) =>
            {
                _ = builder.AddPart("/ppt/charts/style1.xml", "application/vnd.ms-office.chartstyle+xml", "<cs:chartStyle xmlns:cs=\"http://schemas.microsoft.com/office/drawing/2012/chartStyle\" id=\"201\"/>");
                _ = chart.AddRelationship("http://schemas.microsoft.com/office/2011/relationships/chartStyle", "style1.xml", id: "rId1");
            },
        };
        Chart styled = deck.LoadChart();
        Assert.AreEqual(plain.Series[0].GetAutomaticColor().Scheme, styled.Series[0].GetAutomaticColor().Scheme);
        Assert.AreEqual(plain.GetEffective().ChartArea.Fill.Value, styled.GetEffective().ChartArea.Fill.Value);
    }
}
