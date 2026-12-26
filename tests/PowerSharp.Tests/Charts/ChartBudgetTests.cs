// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Charts;

/// <summary>What charts and workbooks allocate (T16.29.06, T16.29.07). The times are measured by the benchmarks <c>chart.*</c> and <c>workbook.*</c>; allocation does not depend on the load of the computer.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ChartBudgetTests
{
    private const int Megabyte = 1024 * 1024;

    // Measured on 2026-12-25: 4.0 MB, and 6.3 MB before the replaced part was searched without a parser.
    private const int MaxSave = 5 * Megabyte;

    // Measured on 2026-12-25: 4.0 MB.
    private const int MaxWorkbook = 5 * Megabyte;

    // Measured on 2026-12-25: 3.1 MB, and 37 MB before each cell was looked up once.
    private const int MaxRefresh = 4 * Megabyte;

    // Measured on 2026-12-25: 11.4 MB, and 25 MB before.
    private const int MaxRecalculation = 13 * Megabyte;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Requirement("NFR-CHM-001")]
    public void Load_ThousandPointsInTenSeries_StaysWithinItsAllocation()
    {
        byte[] plain = Save(CreateDeck(0, 0));
        byte[] chart = Save(CreateDeck(10, 1000));

        Check(4 * Megabyte, () => Load(chart), () => Load(plain));
    }

    [TestMethod]
    [Requirement("NFR-CHM-007")]
    public void Save_ThousandPointsInTenSeries_StaysWithinItsAllocation()
    {
        // The part of a chart that was not changed is copied, so the difference is what writing it takes.
        byte[] file = Save(CreateDeck(10, 1000));
        using var changed = Presentation.Load(file);
        using var unchanged = Presentation.Load(file);
        Chart chart = ChartOf(changed);
        using var target = new MemoryStream(8 * Megabyte);
        int edit = 0;

        Check(
            MaxSave,
            () =>
            {
                chart.RoundedCorners = !chart.RoundedCorners;
                SaveTo(changed, target);
            },
            () =>
            {
                unchanged.Slides[0].Name = (++edit % 2) == 0 ? "a" : "b";
                SaveTo(unchanged, target);
            });
    }

    [TestMethod]
    [Requirement("NFR-CHM-003")]
    public void Workbook_TenThousandCells_StaysWithinItsAllocation()
    {
        byte[] file = Save(CreateDeck(9, 1000));

        Check(MaxWorkbook, () => Load(file, static chart => _ = chart.Data.GetWorkbook().Worksheets[0].UsedRange), () => Load(file));
    }

    [TestMethod]
    [Requirement("NFR-CHM-005")]
    public void Refresh_HundredThousandPoints_StaysWithinItsAllocation()
    {
        using Presentation presentation = CreateDeck(10, 10_000);
        ChartData data = ChartOf(presentation).Data;

        Check(MaxRefresh, () => _ = data.Refresh());
    }

    [TestMethod]
    [Requirement("NFR-CHM-004")]
    public void Recalculate_TenThousandFormulas_StaysWithinItsAllocation()
    {
        using Presentation presentation = CreateDeck(1, 2);
        ChartWorkbook workbook = ChartOf(presentation).Data.GetWorkbook();
        Worksheet sheet = workbook.AddWorksheet("Many");
        for (int row = 0; row < 10_000; row++)
        {
            sheet[row, 0].SetValue(row);
            sheet[row, 1].SetFormula(string.Create(CultureInfo.InvariantCulture, $"SUM(A{row + 1},1)*2"));
        }

        Check(MaxRecalculation, () => _ = workbook.Recalculate(new RecalculationOptions { Full = true }));
        Assert.AreEqual(20_000d, sheet[9_999, 1].Value.Number);
    }

    [TestMethod]
    [Requirement("NFR-CHM-006")]
    [DataRow("0.00")]
    [DataRow("yyyy-mm-dd")]
    public void NumberFormat_IntoASpan_AllocatesNothing(string code)
    {
        var format = NumberFormatCode.Parse(code);

        Check(1, () =>
        {
            Span<char> text = stackalloc char[64];
            for (int i = 0; i < 1000; i++)
            {
                Assert.IsTrue(NumberFormatter.TryFormat(45_000.25 + i, format, NumberFormatContext.Default, text, out _));
            }
        });
    }

    // Tests that run at the same time take buffers from the same pools, which then have none for a while; that only ever adds to a measurement.
    private void Check(long budget, Action run, Action? without = null)
    {
        // The first runs fill the pools and the static tables.
        _ = Measure(run) + Measure(without);
        long bytes = Enumerable.Range(0, 5).Min(_ => Measure(run) - Measure(without));
        TestContext.WriteLine(bytes.ToString("N0", CultureInfo.InvariantCulture) + " bytes");
        Assert.IsLessThan(budget, bytes);
    }

    private static long Measure(Action? run)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        run?.Invoke();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    private static void Load(byte[] file, Action<Chart>? read = null)
    {
        using var presentation = Presentation.Load(file);
        foreach (ChartFrame frame in presentation.Slides[0].Shapes.Descendants().OfType<ChartFrame>())
        {
            Assert.IsNotEmpty(frame.Chart.Series);
            read?.Invoke(frame.Chart);
        }
    }

    private static Presentation CreateDeck(int series, int points)
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        if (series > 0)
        {
            string[] categories = [.. Enumerable.Range(1, points).Select(static i => string.Create(CultureInfo.InvariantCulture, $"c{i}"))];
            NewChartSeries[] lines = [.. Enumerable.Range(1, series).Select(s => new NewChartSeries(string.Create(CultureInfo.InvariantCulture, $"s{s}"), [.. Enumerable.Range(1, points).Select(i => (double?)(i * s % 97))]))];
            _ = slide.Shapes.Shapes.AddChart(ChartType.ClusteredColumn, new Rect2D(default, default, Length.FromPoints(600), Length.FromPoints(400)), new NewChartData([.. categories], [.. lines]));
        }

        return presentation;
    }

    private static Chart ChartOf(Presentation presentation)
    {
        return presentation.Slides[0].Shapes.Descendants().OfType<ChartFrame>().First().Chart;
    }

    private static byte[] Save(Presentation presentation)
    {
        using (presentation)
        {
            using var output = new MemoryStream();
            presentation.Save(output, DocumentFormat.Pptx);
            return output.ToArray();
        }
    }

    private static void SaveTo(Presentation presentation, MemoryStream target)
    {
        target.SetLength(0);
        presentation.Save(target, DocumentFormat.Pptx);
    }
}
