// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Calculation;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.Calculation;

/// <summary>
/// Tests of the evaluation trace (T16.22.07, spec 16 FR-CHM-327, section 6.12.9): <see cref="Cell.Explain"/> on a nested formula, where an error
/// comes from, an unsupported function keeping its cached value, spills, the step, depth and range-value bounds with <c>Truncated</c>, values and
/// dirty marks left unchanged, and the same trace for the same workbook. Expected steps are worked out by hand from the formulas.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-327")]
public sealed class EvaluationTraceTests
{
    private static ChartWorkbook NewBook()
    {
        var book = new ChartWorkbook(ChartWorkbookOptions.Default with { Calculation = CalculationMode.Manual });
        _ = book.AddWorksheet("Sheet1");
        return book;
    }

    private static CellValue Stored(ChartWorkbook book, string cell)
    {
        Cell at = book.GetCell(cell);
        return at.Worksheet.Store.TryGet(at.Row, at.Column, out CellRecord record) ? record.Value : default;
    }

    private static CellValue Number(double value)
    {
        return CellValue.FromNumber(value);
    }

    // The whole tree as text: kind, expression, value, reference and function of every step, children in brackets.
    private static string Describe(EvaluationStep step)
    {
        var builder = new StringBuilder();
        Append(builder, step);
        return builder.ToString();
    }

    private static void Append(StringBuilder builder, EvaluationStep step)
    {
        builder.Append(step.Kind).Append(' ').Append(step.Expression).Append('=').Append(step.Value.ToString());
        if (step.Reference is not null)
        {
            builder.Append(" ref ").Append(step.Reference);
        }

        if (step.Function is not null)
        {
            builder.Append(" fn ").Append(step.Function);
        }

        if (step.Children.Count > 0)
        {
            builder.Append(" [");
            for (int i = 0; i < step.Children.Count; i++)
            {
                if (i > 0)
                {
                    builder.Append("; ");
                }

                Append(builder, step.Children[i]);
            }

            builder.Append(']');
        }
    }

    private static int Count(EvaluationStep step)
    {
        int count = 1;
        foreach (EvaluationStep child in step.Children)
        {
            count += Count(child);
        }

        return count;
    }

    private static int Depth(EvaluationStep step)
    {
        int deepest = 0;
        foreach (EvaluationStep child in step.Children)
        {
            deepest = Math.Max(deepest, Depth(child));
        }

        return deepest + 1;
    }

    private static IEnumerable<EvaluationStep> All(EvaluationStep step)
    {
        yield return step;
        foreach (EvaluationStep child in step.Children)
        {
            foreach (EvaluationStep inner in All(child))
            {
                yield return inner;
            }
        }
    }

    // ------------------------------------------------------------------ steps

    [TestMethod]
    public void Explain_NestedFormula_GivesTheStepsInEvaluationOrder()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("A1").SetValue(2d);
        book.GetCell("A2").SetValue(3d);
        book.GetCell("B1").SetFormula("SUM(A1:A2)*2+1");

        EvaluationTrace trace = book.GetCell("B1").Explain();

        Assert.AreEqual("Sheet1!B1", trace.Cell);
        Assert.AreEqual(Number(11), trace.Value, "(2 + 3) * 2 + 1.");
        Assert.IsFalse(trace.Truncated);
        EvaluationStep root = trace.Root;
        Assert.AreEqual(EvaluationStepKind.Operator, root.Kind);
        Assert.AreEqual("SUM(A1:A2)*2+1", root.Expression);
        Assert.HasCount(2, root.Children);
        EvaluationStep product = root.Children[0];
        Assert.AreEqual("SUM(A1:A2)*2", product.Expression);
        Assert.AreEqual(Number(10), product.Value);
        EvaluationStep sum = product.Children[0];
        Assert.AreEqual(EvaluationStepKind.Function, sum.Kind);
        Assert.AreEqual("SUM", sum.Function);
        Assert.AreEqual(Number(5), sum.Value);
        EvaluationStep range = sum.Children.Single();
        Assert.AreEqual(EvaluationStepKind.Range, range.Kind);
        Assert.AreEqual("A1:A2", range.Expression);
        Assert.AreEqual("Sheet1!A1:A2", range.Reference);
        Assert.AreEqual(CellValue.Empty, range.Value, "A range lists its cells instead of one value.");
        Assert.AreEqual(
            "Reference Sheet1!A1=" + Number(2) + " ref Sheet1!A1; Reference Sheet1!A2=" + Number(3) + " ref Sheet1!A2",
            string.Join("; ", range.Children.Select(Describe)));
        Assert.AreEqual(EvaluationStepKind.Constant, product.Children[1].Kind);
        Assert.AreEqual("2", product.Children[1].Expression);
        Assert.AreEqual("1", root.Children[1].Expression);
        Assert.AreEqual(Number(1), root.Children[1].Value);
    }

    [TestMethod]
    public void Explain_CellReferenceAndName_GiveTheirValuesAndReferences()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("C3").SetValue(4d);
        _ = book.AddDefinedName("Rate", "Sheet1!$C$3");
        book.GetCell("A1").SetFormula("C3*Rate");

        EvaluationTrace trace = book.GetCell("A1").Explain();

        Assert.AreEqual(Number(16), trace.Value);
        EvaluationStep reference = trace.Root.Children[0];
        Assert.AreEqual(EvaluationStepKind.Reference, reference.Kind);
        Assert.AreEqual("Sheet1!C3", reference.Reference);
        Assert.AreEqual(Number(4), reference.Value);
        EvaluationStep name = trace.Root.Children[1];
        Assert.AreEqual(EvaluationStepKind.Name, name.Kind);
        Assert.AreEqual("Rate", name.Expression);
        Assert.AreEqual("Sheet1!C3", name.Reference);
        Assert.AreEqual(Number(4), name.Value);
    }

    [TestMethod]
    public void Explain_CellWithoutAFormula_IsOneConstantStep()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("A1").SetValue("x");

        EvaluationTrace trace = book.GetCell("A1").Explain();

        Assert.AreEqual(CellValue.FromText("x"), trace.Value);
        Assert.AreEqual("Constant \"x\"=" + CellValue.FromText("x"), Describe(trace.Root));
    }

    // ------------------------------------------------------------------ errors and kept values

    [TestMethod]
    public void Explain_MarksWhereTheErrorWasProduced()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("A1").SetValue(0d);
        book.GetCell("B1").SetFormula("1/A1");
        book.GetCell("C1").SetFormula("B1+5");
        book.GetCell("D1").SetFormula("IF(A1=0,NA(),1)+1");
        _ = book.Recalculate();
        var div0 = CellValue.FromError(CellError.Div0);

        EvaluationTrace origin = book.GetCell("B1").Explain();
        EvaluationTrace reader = book.GetCell("C1").Explain();
        EvaluationTrace nested = book.GetCell("D1").Explain();

        Assert.AreEqual(div0, origin.Value);
        Assert.AreEqual(EvaluationStepKind.ErrorOrigin, origin.Root.Kind, "1/0 is where #DIV/0! comes from.");
        Assert.AreEqual(div0, reader.Value);
        Assert.AreEqual(EvaluationStepKind.Operator, reader.Root.Kind, "B1+5 passes the error on.");
        Assert.AreEqual(EvaluationStepKind.Reference, reader.Root.Children[0].Kind);
        Assert.AreEqual(div0, reader.Root.Children[0].Value);
        Assert.AreEqual(CellValue.FromError(CellError.NA), nested.Value);
        EvaluationStep[] origins = [.. All(nested.Root).Where(static s => s.Kind == EvaluationStepKind.ErrorOrigin)];
        Assert.HasCount(1, origins);
        Assert.AreEqual("NA()", origins[0].Expression);
        Assert.AreEqual("NA", origins[0].Function);
        Assert.AreEqual(EvaluationStepKind.Operator, nested.Root.Kind);
        Assert.AreEqual(EvaluationStepKind.Function, nested.Root.Children[0].Kind, "IF passes the error of NA() on.");
    }

    [TestMethod]
    public void Explain_ErrorInARange_IsNotAnOriginInTheFunctionThatReadsIt()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("A1").SetValue(1d);
        book.GetCell("A2").SetFormula("1/0");
        _ = book.Recalculate();
        book.GetCell("B1").SetFormula("SUM(A1:A2)");

        EvaluationTrace trace = book.GetCell("B1").Explain();

        Assert.AreEqual(CellValue.FromError(CellError.Div0), trace.Value);
        Assert.AreEqual(EvaluationStepKind.Function, trace.Root.Kind);
        Assert.IsFalse(All(trace.Root).Any(static s => s.Kind == EvaluationStepKind.ErrorOrigin));
    }

    [TestMethod]
    public void Explain_UnsupportedFunction_KeepsTheCachedValue()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("A1").SetValue(7d);
        book.GetCell("A1").SetFormula("WEBSERVICE(\"http://example.invalid\")");
        book.GetCell("B1").SetValue(5d);
        book.GetCell("B1").SetFormula("WEBSERVICE(\"x\")+1");

        EvaluationTrace single = book.GetCell("A1").Explain();
        EvaluationTrace nested = book.GetCell("B1").Explain();

        Assert.AreEqual(Number(7), single.Value);
        Assert.AreEqual(EvaluationStepKind.CachedValueKept, single.Root.Kind);
        Assert.AreEqual("WEBSERVICE", single.Root.Function);
        Assert.AreEqual(Number(5), nested.Value, "The cell keeps its cached value.");
        EvaluationStep kept = All(nested.Root).Single(static s => s.Kind == EvaluationStepKind.CachedValueKept);
        Assert.AreEqual("WEBSERVICE(\"x\")", kept.Expression);
        Assert.AreEqual(Number(7), Stored(book, "A1"));
        Assert.AreEqual(Number(5), Stored(book, "B1"));
    }

    [TestMethod]
    public void Explain_VolatileFormulaWithACachedValue_KeepsItWithoutReadingTheClock()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("A1").SetValue(45000d);
        book.GetCell("A1").SetFormula("TODAY()+1");

        EvaluationTrace trace = book.GetCell("A1").Explain();

        Assert.AreEqual(Number(45000), trace.Value);
        Assert.AreEqual("CachedValueKept TODAY()+1=" + Number(45000), Describe(trace.Root));
    }

    // ------------------------------------------------------------------ spills

    [TestMethod]
    public void Explain_SpillReferenceAndSpilledCell_NameTheSpillRange()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("A1").SetFormula("SEQUENCE(3)");
        book.GetCell("C1").SetFormula("SUM(A1#)");
        _ = book.Recalculate();

        EvaluationTrace spilled = book.GetCell("A2").Explain();
        EvaluationTrace reader = book.GetCell("C1").Explain();
        EvaluationTrace anchor = book.GetCell("A1").Explain();

        Assert.AreEqual(Number(2), spilled.Value);
        Assert.AreEqual("Spill Sheet1!A1#=" + Number(2) + " ref Sheet1!A1:A3", Describe(spilled.Root));
        Assert.AreEqual(Number(6), reader.Value);
        EvaluationStep spill = reader.Root.Children.Single();
        Assert.AreEqual(EvaluationStepKind.Spill, spill.Kind);
        Assert.AreEqual("A1#", spill.Expression);
        Assert.AreEqual("Sheet1!A1:A3", spill.Reference);
        Assert.AreEqual(Number(1), anchor.Value, "An anchor shows the first element of its result.");
        Assert.AreEqual("SEQUENCE", anchor.Root.Function);
    }

    // ------------------------------------------------------------------ bounds

    [TestMethod]
    public void Explain_PastMaxSteps_IsTruncated()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("A1").SetFormula("1+2+3+4+5+6");

        EvaluationTrace trace = book.GetCell("A1").Explain(new EvaluationTraceOptions(MaxSteps: 3));
        EvaluationTrace whole = book.GetCell("A1").Explain();

        Assert.AreEqual(Number(21), trace.Value, "The value is the whole evaluation's.");
        Assert.IsTrue(trace.Truncated);
        Assert.AreEqual(3, Count(trace.Root));
        Assert.IsFalse(whole.Truncated);
        Assert.AreEqual(11, Count(whole.Root), "Five operators and six numbers.");
    }

    [TestMethod]
    public void Explain_DeeperThanMaxDepth_IsTruncated()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("A1").SetFormula("1+2+3+4+5+6");

        EvaluationTrace trace = book.GetCell("A1").Explain(new EvaluationTraceOptions(MaxDepth: 2));

        Assert.IsTrue(trace.Truncated);
        Assert.AreEqual(2, Depth(trace.Root));
        Assert.AreEqual(3, Count(trace.Root), "The root, 1+2+3+4+5 and 6.");
        Assert.AreEqual("1+2+3+4+5", trace.Root.Children[0].Expression);
        Assert.AreEqual(Number(15), trace.Root.Children[0].Value);
    }

    [TestMethod]
    public void Explain_RangePastMaxRangeValues_IsTruncated()
    {
        ChartWorkbook book = NewBook();
        for (int row = 1; row <= 5; row++)
        {
            book.GetCell("A" + row).SetValue(row);
        }

        book.GetCell("B1").SetFormula("SUM(A1:A5)");

        EvaluationTrace trace = book.GetCell("B1").Explain(new EvaluationTraceOptions(MaxRangeValues: 2));
        EvaluationTrace whole = book.GetCell("B1").Explain();

        Assert.AreEqual(Number(15), trace.Value);
        Assert.IsTrue(trace.Truncated);
        Assert.HasCount(2, trace.Root.Children[0].Children);
        Assert.IsFalse(whole.Truncated);
        Assert.HasCount(5, whole.Root.Children[0].Children);
    }

    [TestMethod]
    public void Explain_RejectsBoundsBelowTheirMinimum()
    {
        ChartWorkbook book = NewBook();
        Cell cell = book.GetCell("A1");

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => cell.Explain(new EvaluationTraceOptions(MaxSteps: 0)));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => cell.Explain(new EvaluationTraceOptions(MaxDepth: 0)));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => cell.Explain(new EvaluationTraceOptions(MaxRangeValues: -1)));
    }

    // ------------------------------------------------------------------ snapshot and determinism

    [TestMethod]
    public void Explain_WritesNothing()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("A1").SetValue(1d);
        book.GetCell("B1").SetFormula("A1*10");
        book.GetCell("C1").SetValue(2d);
        book.GetCell("D1").SetFormula("SEQUENCE(C1)");
        _ = book.Recalculate();
        book.GetCell("A1").SetValue(3d);
        book.GetCell("C1").SetValue(4d);
        int dirty = book.Calculation.Dirty.DirtyCount;

        EvaluationTrace stale = book.GetCell("B1").Explain();
        EvaluationTrace growing = book.GetCell("D1").Explain();

        Assert.AreEqual(Number(30), stale.Value, "The trace evaluates on the committed values.");
        Assert.AreEqual(Number(10), Stored(book, "B1"), "The cell keeps its value.");
        Assert.AreEqual(Number(1), growing.Value);
        Assert.AreEqual(default, Stored(book, "D3"), "Nothing spills.");
        Assert.AreEqual(new GridRange(0, 3, 1, 3), Details(book, "D1").Range);
        Assert.AreEqual(dirty, book.Calculation.Dirty.DirtyCount, "No dirty mark changes.");
    }

    [TestMethod]
    public void Explain_IsDeterministic()
    {
        ChartWorkbook book = NewBook();
        book.GetCell("A1").SetValue(2d);
        book.GetCell("A2").SetFormula("1/0");
        book.GetCell("B1").SetFormula("IFERROR(A2,SUM(A1:A2))&\"x\"");

        string first = Describe(book.GetCell("B1").Explain().Root);
        string second = Describe(book.GetCell("B1").Explain().Root);

        Assert.AreEqual(first, second);
    }

    private static CellFormulaDetails Details(ChartWorkbook book, string cell)
    {
        Cell at = book.GetCell(cell);
        Assert.IsTrue(at.Worksheet.Store.TryGet(at.Row, at.Column, out CellRecord record));
        return record.FormulaDetails!;
    }
}
