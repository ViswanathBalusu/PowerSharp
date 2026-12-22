// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>The values of the chart schema: numbers, the unions of an integer and a percentage, and the tokens of the enumerations.</summary>
internal static class ChartSimpleTypes
{
    public static ImmutableArray<(string Token, BarDirection Value)> BarDirections { get; } = [("bar", BarDirection.Bar), ("col", BarDirection.Column)];

    public static ImmutableArray<(string Token, BarGrouping Value)> BarGroupings { get; } =
        [("percentStacked", BarGrouping.PercentStacked), ("clustered", BarGrouping.Clustered), ("standard", BarGrouping.Standard), ("stacked", BarGrouping.Stacked)];

    public static ImmutableArray<(string Token, LineGrouping Value)> LineGroupings { get; } =
        [("percentStacked", LineGrouping.PercentStacked), ("standard", LineGrouping.Standard), ("stacked", LineGrouping.Stacked)];

    public static ImmutableArray<(string Token, BarShape Value)> BarShapes { get; } =
        [("cone", BarShape.Cone), ("coneToMax", BarShape.ConeToMax), ("box", BarShape.Box), ("cylinder", BarShape.Cylinder), ("pyramid", BarShape.Pyramid), ("pyramidToMax", BarShape.PyramidToMax)];

    public static ImmutableArray<(string Token, OfPieType Value)> OfPieTypes { get; } = [("pie", OfPieType.Pie), ("bar", OfPieType.Bar)];

    public static ImmutableArray<(string Token, OfPieSplitType Value)> SplitTypes { get; } =
        [("auto", OfPieSplitType.Auto), ("cust", OfPieSplitType.Custom), ("percent", OfPieSplitType.Percent), ("pos", OfPieSplitType.Position), ("val", OfPieSplitType.Value)];

    public static ImmutableArray<(string Token, RadarStyle Value)> RadarStyles { get; } = [("standard", RadarStyle.Standard), ("marker", RadarStyle.Marker), ("filled", RadarStyle.Filled)];

    public static ImmutableArray<(string Token, ScatterStyle Value)> ScatterStyles { get; } =
    [
        ("none", ScatterStyle.None), ("line", ScatterStyle.Line), ("lineMarker", ScatterStyle.LineMarker), ("marker", ScatterStyle.Marker), ("smooth", ScatterStyle.Smooth),
        ("smoothMarker", ScatterStyle.SmoothMarker),
    ];

    public static ImmutableArray<(string Token, BubbleSizeRepresents Value)> BubbleSizes { get; } = [("area", BubbleSizeRepresents.Area), ("w", BubbleSizeRepresents.Width)];

    public static ImmutableArray<(string Token, BlanksDisplay Value)> BlankDisplays { get; } = [("span", BlanksDisplay.Span), ("gap", BlanksDisplay.Gap), ("zero", BlanksDisplay.Zero)];

    public static ImmutableArray<(string Token, AxisPosition Value)> AxisPositions { get; } =
        [("b", AxisPosition.Bottom), ("l", AxisPosition.Left), ("r", AxisPosition.Right), ("t", AxisPosition.Top)];

    /// <summary>Gets the tokens of <c>ST_Orientation</c>.</summary>
    public static ImmutableArray<(string Token, AxisOrientation Value)> AxisOrientations { get; } = [("maxMin", AxisOrientation.MaxMin), ("minMax", AxisOrientation.MinMax)];

    /// <summary>Gets the tokens of <c>ST_TickMark</c>.</summary>
    public static ImmutableArray<(string Token, TickMark Value)> TickMarks { get; } = [("cross", TickMark.Cross), ("in", TickMark.Inside), ("none", TickMark.None), ("out", TickMark.Outside)];

    /// <summary>Gets the tokens of <c>ST_TickLblPos</c>.</summary>
    public static ImmutableArray<(string Token, TickLabelPosition Value)> TickLabelPositions { get; } =
        [("high", TickLabelPosition.High), ("low", TickLabelPosition.Low), ("nextTo", TickLabelPosition.NextTo), ("none", TickLabelPosition.None)];

    /// <summary>Gets the tokens of <c>ST_Crosses</c>.</summary>
    public static ImmutableArray<(string Token, AxisCrosses Value)> AxisCrossings { get; } = [("autoZero", AxisCrosses.AutoZero), ("max", AxisCrosses.Maximum), ("min", AxisCrosses.Minimum)];

    /// <summary>Gets the tokens of <c>ST_CrossBetween</c>.</summary>
    public static ImmutableArray<(string Token, CrossBetween Value)> CrossingPlaces { get; } = [("between", CrossBetween.Between), ("midCat", CrossBetween.MidpointOfCategory)];

    /// <summary>Gets the tokens of <c>ST_LblAlgn</c>.</summary>
    public static ImmutableArray<(string Token, LabelAlignment Value)> LabelAlignments { get; } = [("ctr", LabelAlignment.Center), ("l", LabelAlignment.Left), ("r", LabelAlignment.Right)];

    /// <summary>Gets the tokens of <c>ST_TimeUnit</c>.</summary>
    public static ImmutableArray<(string Token, TimeUnit Value)> TimeUnits { get; } = [("days", TimeUnit.Days), ("months", TimeUnit.Months), ("years", TimeUnit.Years)];

    /// <summary>Gets the tokens of <c>ST_BuiltInUnit</c>.</summary>
    public static ImmutableArray<(string Token, BuiltInDisplayUnit Value)> DisplayUnits { get; } =
    [
        ("hundreds", BuiltInDisplayUnit.Hundreds), ("thousands", BuiltInDisplayUnit.Thousands), ("tenThousands", BuiltInDisplayUnit.TenThousands), ("hundredThousands", BuiltInDisplayUnit.HundredThousands),
        ("millions", BuiltInDisplayUnit.Millions), ("tenMillions", BuiltInDisplayUnit.TenMillions), ("hundredMillions", BuiltInDisplayUnit.HundredMillions), ("billions", BuiltInDisplayUnit.Billions),
        ("trillions", BuiltInDisplayUnit.Trillions),
    ];

    /// <summary>Gets the tokens of <c>ST_LegendPos</c>.</summary>
    public static ImmutableArray<(string Token, LegendPosition Value)> LegendPositions { get; } =
        [("b", LegendPosition.Bottom), ("tr", LegendPosition.TopRight), ("l", LegendPosition.Left), ("r", LegendPosition.Right), ("t", LegendPosition.Top)];

    /// <summary>Gets the tokens of <c>ST_LayoutTarget</c>.</summary>
    public static ImmutableArray<(string Token, LayoutTarget Value)> LayoutTargets { get; } = [("inner", LayoutTarget.Inner), ("outer", LayoutTarget.Outer)];

    /// <summary>Gets the tokens of <c>ST_LayoutMode</c>.</summary>
    public static ImmutableArray<(string Token, LayoutMode Value)> LayoutModes { get; } = [("edge", LayoutMode.Edge), ("factor", LayoutMode.Factor)];

    /// <summary>Gets the tokens of <c>ST_MarkerStyle</c>.</summary>
    public static ImmutableArray<(string Token, MarkerSymbol Value)> MarkerSymbols { get; } =
    [
        ("auto", MarkerSymbol.Auto), ("circle", MarkerSymbol.Circle), ("dash", MarkerSymbol.Dash), ("diamond", MarkerSymbol.Diamond), ("dot", MarkerSymbol.Dot), ("none", MarkerSymbol.None),
        ("picture", MarkerSymbol.Picture), ("plus", MarkerSymbol.Plus), ("square", MarkerSymbol.Square), ("star", MarkerSymbol.Star), ("triangle", MarkerSymbol.Triangle), ("x", MarkerSymbol.X),
    ];

    /// <summary>Gets the tokens of <c>ST_PictureFormat</c>.</summary>
    public static ImmutableArray<(string Token, PictureFormat Value)> PictureFormats { get; } =
        [("stretch", PictureFormat.Stretch), ("stack", PictureFormat.Stack), ("stackScale", PictureFormat.StackScale)];

    /// <summary>Gets the tokens of <c>ST_DLblPos</c>.</summary>
    public static ImmutableArray<(string Token, DataLabelPosition Value)> LabelPositions { get; } =
    [
        ("bestFit", DataLabelPosition.BestFit), ("b", DataLabelPosition.Bottom), ("ctr", DataLabelPosition.Center), ("inBase", DataLabelPosition.InsideBase), ("inEnd", DataLabelPosition.InsideEnd),
        ("l", DataLabelPosition.Left), ("outEnd", DataLabelPosition.OutsideEnd), ("r", DataLabelPosition.Right), ("t", DataLabelPosition.Top),
    ];

    /// <summary>Gets the tokens of <c>ST_TrendlineType</c>.</summary>
    public static ImmutableArray<(string Token, TrendlineType Value)> TrendlineTypes { get; } =
    [
        ("exp", TrendlineType.Exponential), ("linear", TrendlineType.Linear), ("log", TrendlineType.Logarithmic), ("movingAvg", TrendlineType.MovingAverage), ("poly", TrendlineType.Polynomial),
        ("power", TrendlineType.Power),
    ];

    /// <summary>Gets the tokens of <c>ST_ErrDir</c>.</summary>
    public static ImmutableArray<(string Token, ErrorBarDirection Value)> ErrorBarDirections { get; } = [("x", ErrorBarDirection.X), ("y", ErrorBarDirection.Y)];

    /// <summary>Gets the tokens of <c>ST_ErrBarType</c>.</summary>
    public static ImmutableArray<(string Token, ErrorBarType Value)> ErrorBarTypes { get; } = [("both", ErrorBarType.Both), ("minus", ErrorBarType.Minus), ("plus", ErrorBarType.Plus)];

    /// <summary>Gets the tokens of <c>ST_ErrValType</c>.</summary>
    public static ImmutableArray<(string Token, ErrorBarValueType Value)> ErrorBarValueTypes { get; } =
    [
        ("cust", ErrorBarValueType.Custom), ("fixedVal", ErrorBarValueType.Fixed), ("percentage", ErrorBarValueType.Percentage), ("stdDev", ErrorBarValueType.StandardDeviation),
        ("stdErr", ErrorBarValueType.StandardError),
    ];

    /// <summary>Reads an <c>xsd:boolean</c>.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The value, or <see langword="null"/> for text that is none.</returns>
    public static bool? ParseBoolean(string text)
    {
        return text.AsSpan().Trim() switch
        {
            "1" or "true" => true,
            "0" or "false" => false,
            _ => null,
        };
    }

    /// <summary>Reads an integer.</summary>
    /// <param name="text">The text.</param>
    /// <param name="allowsPercent">Whether the percentage form of a union (<c>150%</c>) is allowed (SR-CHM-032).</param>
    /// <returns>The value, limited to 64 bits, or <see langword="null"/> for text that is none.</returns>
    public static long? ParseInteger(string text, bool allowsPercent = false)
    {
        ReadOnlySpan<char> span = text.AsSpan().Trim();
        if (allowsPercent && span.EndsWith("%"))
        {
            // The schema has whole percentages; a fraction rounds to the nearest one.
            return double.TryParse(span[..^1], NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double percent) && Math.Abs(percent) < 1e15
                ? (long)Math.Round(percent, MidpointRounding.AwayFromZero)
                : null;
        }

        return long.TryParse(span, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long value) ? value : null;
    }

    /// <summary>Reads an <c>xsd:double</c> that is finite.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The value, or <see langword="null"/> for text that is none.</returns>
    public static double? ParseDouble(ReadOnlySpan<char> text)
    {
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && double.IsFinite(value) ? value : null;
    }

    /// <summary>Finds the value of a token.</summary>
    /// <typeparam name="T">The type of the enumeration.</typeparam>
    /// <param name="text">The token.</param>
    /// <param name="tokens">The tokens of the enumeration.</param>
    /// <returns>The value, or <see langword="null"/> for an unknown token.</returns>
    public static T? ParseToken<T>(string text, ImmutableArray<(string Token, T Value)> tokens)
        where T : struct, Enum
    {
        ReadOnlySpan<char> span = text.AsSpan().Trim();
        foreach ((string token, T value) in tokens)
        {
            if (span.SequenceEqual(token))
            {
                return value;
            }
        }

        return null;
    }
}
