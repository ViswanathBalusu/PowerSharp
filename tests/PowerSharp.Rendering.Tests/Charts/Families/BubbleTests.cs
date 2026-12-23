// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Charts.Labels;

namespace PowerSharp.Rendering.Tests.Charts.Families;

/// <summary>
/// T17.13.03. The diameter of the largest bubble was measured in PowerPoint 16.0 build 20625 with scales from 1 to 300 and four sizes of charts:
/// (shorter side - 10) · s / (s + 1000 / 3), where s is the scale in percent.
/// </summary>
[TestClass]
public sealed class BubbleTests
{
    private static (BubbleChartGroup Group, ChartSeries Series) Add(ChartTestDeck deck, params double?[] sizes)
    {
        BubbleChartGroup group = FamilyTestChart.Add(deck, new BubbleChartGroup(), categories: AxisKind.Value);
        ChartSeries series = FamilyTestChart.AddSeries(group, 1, 2, [.. sizes.Select(static _ => (double?)5)]);
        series.XValues.SetContent(ChartTestDeck.Numbers([.. Enumerable.Range(1, sizes.Length).Select(static i => (double?)(2 * i))]));
        series.GetOrCreateDimension(ChartDimension.BubbleSizes).SetContent(ChartTestDeck.Numbers(sizes));
        return (group, series);
    }

    private static string Diameters(ChartTestDeck deck, BubbleChartGroup group)
    {
        ChartFamilyContext context = LabelTestChart.NewContext(deck, group);
        var bubbles = (System.Collections.Immutable.ImmutableArray<System.Collections.Immutable.ImmutableArray<PlottedBubble>>)context.Group.Renderer!.Layout(context)!;
        return string.Join('|', bubbles[0].Select(static bubble => $"{bubble.Point}:{bubble.Diameter.ToString("0.0", CultureInfo.InvariantCulture)}"));
    }

    [TestMethod]
    [DataRow(50, false, "0:32.9|1:16.4|2:16.4")]
    [DataRow(100, false, "0:58.2|1:29.1|2:29.1")]
    [DataRow(300, false, "0:119.4|1:59.7|2:59.7")]
    [DataRow(50, true, "0:32.9|1:8.2|2:8.2")]
    [DataRow(100, true, "0:58.2|1:14.5|2:14.5")]
    [DataRow(300, true, "0:119.4|1:29.8|2:29.8")]
    public void Layout_ScaleAndMode_GiveTheDiameters(int scale, bool isWidth, string expected)
    {
        using var deck = new ChartTestDeck();
        (BubbleChartGroup group, _) = Add(deck, 8, 2, 2);
        group.BubbleScale = scale;
        group.SizeRepresents = isWidth ? BubbleSizeRepresents.Width : BubbleSizeRepresents.Area;

        Assert.AreEqual(expected, Diameters(deck, group));
    }

    // A negative size counts with its number when it is shown; 0 and a missing size are nothing.
    [TestMethod]
    [DataRow(false, "0:58.2")]
    [DataRow(true, "0:29.1|1:58.2")]
    public void Layout_NegativeSize_IsDrawnWhenTheFileSaysSo(bool isShown, string expected)
    {
        using var deck = new ChartTestDeck();
        (BubbleChartGroup group, _) = Add(deck, 2, -8, 0, null);
        group.ShowNegativeBubbles = isShown;

        Assert.AreEqual(expected, Diameters(deck, group));
    }

    [TestMethod]
    public void Draw_Bubble_IsACircleAroundThePoint()
    {
        using var deck = new ChartTestDeck();
        _ = Add(deck, 4);

        string[] items = FamilyTestChart.List(deck.Build());

        // The middle is at (130, 150).
        Assert.HasCount(2, items);
        Assert.Contains("159.08,150", items[0]);
        Assert.Contains("100.92,150", items[0]);
        deck.Sink.AssertNone();
    }

    [TestMethod]
    public void AsSphere_SolidFill_IsAGradient()
    {
        Assert.IsInstanceOfType<Formatting.GradientFill>(BubbleFamilyRenderer.AsSphere(ChartTestDeck.Filled(5)).Fill);
        Assert.IsNull(BubbleFamilyRenderer.AsSphere(ChartElementStyle.None).Fill);
    }
}
