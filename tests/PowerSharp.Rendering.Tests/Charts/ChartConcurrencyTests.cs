// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts;

/// <summary>Charts of one deck are drawn at the same time, and under any culture (T17.28.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-CHR-008")]
[Requirement("NFR-CHR-012")]
public sealed class ChartConcurrencyTests
{
    private static readonly ChartType[] s_types =
    [
        ChartType.ClusteredColumn, ChartType.Line, ChartType.Pie, ChartType.ScatterWithMarkers, ChartType.Column3D, ChartType.Treemap, ChartType.Waterfall, ChartType.Radar,
    ];

    private static readonly CultureInfo[] s_cultures = [CreateCulture(".", ",", "-", "/"), CreateCulture(",", ".", "\u2212", "."), CreateCulture("\u066B", "\u066C", "\u061C-", "\u200F/")];

    private static readonly ChartSnapshotRequest s_request = new(ChartSnapshotFormat.Png) { Dpi = 48 };

    // The tests run without the data of the cultures, so the separators of three of them (en-US, de-DE, ar-SA) are set here.
    private static CultureInfo CreateCulture(string point, string group, string minus, string date)
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = culture.NumberFormat.PercentDecimalSeparator = culture.NumberFormat.CurrencyDecimalSeparator = point;
        culture.NumberFormat.NumberGroupSeparator = culture.NumberFormat.PercentGroupSeparator = culture.NumberFormat.CurrencyGroupSeparator = group;
        culture.NumberFormat.NegativeSign = minus;
        culture.DateTimeFormat.DateSeparator = date;
        return culture;
    }

    private static Presentation CreateDeck(int slides)
    {
        var presentation = Presentation.Create();
        while (presentation.Slides.Count < slides)
        {
            _ = presentation.Slides.Add(presentation.Layouts[0]);
        }

        for (int i = 0; i < slides; i++)
        {
            ChartType type = s_types[i % s_types.Length];
            Chart chart = presentation.Slides[i].Shapes.Shapes.AddChart(type, Tests.Text.FitTestDeck.Bounds(20 + i, 40, 400, 240), ChartSampleData.Get(type)).Chart;
            _ = chart.SetTitle("Chart " + i.ToString(CultureInfo.InvariantCulture));
            chart.Series[0].GetOrCreateDataLabels().ShowValue = true;
            if (chart.PlotArea.Axes.FirstOrDefault(static axis => axis.Kind == AxisKind.Value) is { } axis)
            {
                axis.NumberFormat = new AxisNumberFormat("#,##0.00", false);
            }
        }

        return presentation;
    }

    private static ChartFrame FrameOf(Slide slide)
    {
        return slide.Shapes.Shapes.OfType<ChartFrame>().Single();
    }

    private static string Draw(ChartFrame frame)
    {
        ChartLayout layout = frame.GetActualLayout();
        string texts = string.Join('|', layout.Axes.SelectMany(static axis => axis.TickLabels).Select(static label => label.Text).Concat(layout.Series.SelectMany(static series => series.Points).Select(static point => point.Label?.Text.Text)));
        return texts + Convert.ToBase64String(new ChartSnapshotService().Render(frame, s_request).Bytes.Span);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void SixteenSlides_AreTheSameOneByOneAndTogether()
    {
        using Presentation first = CreateDeck(16);
        using Presentation second = CreateDeck(16);
        string[] expected = [.. first.Slides.Select(static slide => Draw(FrameOf(slide)))];
        string[] actual = new string[16];

        _ = Parallel.For(0, 32, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            // Each chart is drawn twice, so that two threads can ask for the same layout.
            string drawn = Draw(FrameOf(second.Slides[i % 16]));
            string? other = Interlocked.Exchange(ref actual[i % 16], drawn);
            Assert.IsTrue(other is null || other == drawn);
        });

        CollectionAssert.AreEqual(expected, actual);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Cultures_ChangeNothing()
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        string[][] drawings = new string[3][];
        try
        {
            foreach ((int index, CultureInfo culture) in s_cultures.Index())
            {
                CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = culture;
                using Presentation deck = CreateDeck(s_types.Length);
                drawings[index] = [.. deck.Slides.Select(static slide => Draw(FrameOf(slide)))];
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = before;
        }

        CollectionAssert.AreEqual(drawings[0], drawings[1]);
        CollectionAssert.AreEqual(drawings[0], drawings[2]);
    }
}
