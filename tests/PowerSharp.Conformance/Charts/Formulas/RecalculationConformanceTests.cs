// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Conformance.Charts.Formulas;

/// <summary>
/// The recalculation scenarios of the conformance job (T16.03.04, TR-CHM-012) through the public API: dependency order, incremental updates, both settings of circular references,
/// volatile functions with a fixed clock, and determinism. The expected values are worked out by hand.
/// </summary>
[TestClass]
public sealed class RecalculationConformanceTests
{
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return now;
        }

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private static readonly RecalculationOptions s_full = new() { Full = true };

    private static ChartWorkbook Book(Presentation presentation)
    {
        ChartWorkbook workbook = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddChart(ChartType.ClusteredColumn, new Rect2D(Length.FromPoints(0), Length.FromPoints(0), Length.FromPoints(400), Length.FromPoints(300))).Chart.Data.GetWorkbook();
        workbook.Clear(0);
        return workbook;
    }

    private static void Formula(ChartWorkbook workbook, string cell, string formula)
    {
        workbook.GetCell("Sheet1!" + cell).SetFormula(formula);
    }

    private static double Number(ChartWorkbook workbook, string cell)
    {
        return workbook.GetCell("Sheet1!" + cell).Value.Number;
    }

    [TestMethod]
    public void Formulas_AreEvaluatedInDependencyOrder_AndAfterEdits()
    {
        using var presentation = Presentation.Create();
        ChartWorkbook workbook = Book(presentation);
        Formula(workbook, "A1", "=B1+1");
        Formula(workbook, "B1", "=C1*2");
        workbook.GetCell("Sheet1!C1").SetValue(5d);
        Formula(workbook, "D1", "=10");
        _ = workbook.Recalculate();
        Assert.AreEqual((11d, 10d, 10d), (Number(workbook, "A1"), Number(workbook, "B1"), Number(workbook, "D1")));

        workbook.GetCell("Sheet1!C1").SetValue(7d);
        _ = workbook.Recalculate();
        Assert.AreEqual((15d, 14d), (Number(workbook, "A1"), Number(workbook, "B1")));
    }

    [TestMethod]
    public void ACircle_Throws_OrKeepsTheCachedValuesAndEvaluatesTheRest()
    {
        using var presentation = Presentation.Create();
        ChartWorkbook workbook = Book(presentation);
        Formula(workbook, "A1", "=B1+1");
        Formula(workbook, "B1", "=A1+1");
        Formula(workbook, "C1", "=2+3");

        FormulaCircularReferenceException thrown = Assert.ThrowsExactly<FormulaCircularReferenceException>(() => workbook.Recalculate());
        Assert.HasCount(2, thrown.Cycle);

        _ = workbook.Recalculate(new RecalculationOptions { ThrowOnCircularReference = false });
        Assert.AreEqual(5d, Number(workbook, "C1"));
    }

    [TestMethod]
    public void VolatileFunctions_ReadTheGivenClockOnly_WhenAskedFor()
    {
        using var presentation = Presentation.Create();
        ChartWorkbook workbook = Book(presentation);
        Formula(workbook, "A1", "=TODAY()");

        // 2024-01-15 is serial 45306 in the 1900 date system.
        _ = workbook.Recalculate(s_full with { IncludeVolatile = true, Time = new FixedClock(new DateTimeOffset(2024, 1, 15, 12, 0, 0, TimeSpan.Zero)) });
        Assert.AreEqual(45306d, Number(workbook, "A1"));

        _ = workbook.Recalculate(s_full with { IncludeVolatile = false, Time = new FixedClock(new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero)) });
        Assert.AreEqual(45306d, Number(workbook, "A1"));
    }

    [TestMethod]
    public void TheSameWorkbookAndSeed_GiveTheSameValues()
    {
        string Run(bool reversed)
        {
            using var presentation = Presentation.Create();
            ChartWorkbook workbook = Book(presentation);
            string[] cells = ["A1", "A2", "A3", "A4"];
            foreach (string cell in reversed ? cells.Reverse() : cells)
            {
                Formula(workbook, cell, "=RAND()");
            }

            _ = workbook.Recalculate(s_full with { IncludeVolatile = true, RandomSeed = 7 });
            return string.Join(' ', cells.Select(cell => Number(workbook, cell).ToString("R", CultureInfo.InvariantCulture)));
        }

        Assert.AreEqual(Run(reversed: false), Run(reversed: true));
    }
}
