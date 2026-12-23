// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Tests.Charts.Styles;

[TestClass]
public sealed class ChartPaletteTests
{
    // Machado, Oliveira and Fernandes (2009), severity 1.0, applied to linear RGB: normal sight, protanopia, deuteranopia, tritanopia.
    private static readonly double[][] s_vision =
    [
        [1, 0, 0, 0, 1, 0, 0, 0, 1],
        [0.152286, 1.052583, -0.204868, 0.114503, 0.786281, 0.099216, -0.003882, -0.048116, 1.051998],
        [0.367322, 0.860646, -0.227968, 0.280085, 0.672501, 0.047413, -0.011820, 0.042940, 0.968881],
        [1.255528, -0.076749, -0.178779, -0.078411, 0.930809, 0.147602, 0.004733, 0.691367, 0.303900],
    ];

    private static double Linear(byte value)
    {
        double share = value / 255.0;
        return share <= 0.04045 ? share / 12.92 : Math.Pow((share + 0.055) / 1.055, 2.4);
    }

    private static byte Encoded(double value)
    {
        value = Math.Clamp(value, 0, 1);
        return (byte)Math.Round(255 * (value <= 0.0031308 ? 12.92 * value : (1.055 * Math.Pow(value, 1 / 2.4)) - 0.055));
    }

    private static Rgb24 Seen(Rgb24 color, double[] m)
    {
        double r = Linear(color.R);
        double g = Linear(color.G);
        double b = Linear(color.B);
        return new Rgb24(Encoded((m[0] * r) + (m[1] * g) + (m[2] * b)), Encoded((m[3] * r) + (m[4] * g) + (m[5] * b)), Encoded((m[6] * r) + (m[7] * g) + (m[8] * b)));
    }

    [TestMethod]
    [DataRow("Accessible1")]
    [DataRow("Accessible2")]
    public void NeighboringSeriesStayApartForEveryKindOfSight(string palette)
    {
        Chart chart = StyleCharts.Series(10);

        chart.ApplyStyle(new ChartStyle(2), palette);

        ColorSpec[] specs = [.. chart.Series.Select(static series => ((SolidFill)series.Format.Shape.Fill!).Color)];
        Rgb24[] colors = [.. specs.Select(static spec => spec.Srgb)];
        for (int index = 1; index < colors.Length; index++)
        {
            foreach (double[] vision in s_vision)
            {
                Assert.IsGreaterThanOrEqualTo(10, ColorMetrics.DeltaE2000(Seen(colors[index - 1], vision), Seen(colors[index], vision)), palette + " " + index);
            }
        }
    }

    [TestMethod]
    public void EveryPaletteRecolorsTenSeriesAndIsDeterministic()
    {
        foreach (string palette in ChartPalettes.Names)
        {
            Chart chart = StyleCharts.Series(10);
            chart.ApplyStyle(new ChartStyle(2), palette);
            ColorSpec[] first = [.. chart.Series.Select(static series => ((SolidFill)series.Format.Shape.Fill!).Color)];
            chart.ApplyStyle(new ChartStyle(2), palette);

            CollectionAssert.AreEqual(first, chart.Series.Select(static series => ((SolidFill)series.Format.Shape.Fill!).Color).ToArray(), palette);
            Assert.IsGreaterThan(5, first.Distinct().Count(), palette);
        }
    }

    [TestMethod]
    public void AMonochromePaletteUsesOneAccent()
    {
        Chart chart = StyleCharts.Series(3);

        chart.ApplyStyle(new ChartStyle(2), "Monochrome3");

        Assert.IsTrue(chart.Series.All(static series => ((SolidFill)series.Format.Shape.Fill!).Color.Scheme == SchemeColor.Accent3));
    }
}
