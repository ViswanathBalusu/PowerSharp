// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Formulas;
using PowerSharp.Spreadsheet.Functions;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.Functions;

/// <summary>
/// Tests of the function table, the aggregate-argument rules, the criteria rules and the unsupported functions (T16.21.01, spec 16 FR-CHM-313 and
/// FR-CHM-903, sections 6.11.5, 6.11.6, 6.11.8 and 6.11.9): dispatch through the table with and without a prefix, argument counts, lazy arguments,
/// each cell of the two tables of section 6.11.5, each rule of section 6.11.6, and an unsupported function with and without a cached value, reported
/// once per function and workbook. Expected values are worked out by hand from the spec: the sum of B1:B7 is 1 + 4 because text, Booleans and empty
/// cells of a reference are ignored; the serial of 2024-01-01 is 45,292, the day count since 1899-12-30.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-313")]
[Requirement("FR-CHM-903")]
public sealed class FunctionTableTests
{
    // Sheet1: B1 1, B2 "text", B3 TRUE, B4 empty, B5 4, B6 "7", B7 "" (empty text), C1 #DIV/0!, D1:D3 10, 20, 30, E1:E3 1, 2, 3. Sheet2: B1 100.
    private static ChartWorkbook NewBook(ChartWorkbookOptions? options = null)
    {
        var book = new ChartWorkbook(options ?? ChartWorkbookOptions.Default);
        Worksheet sheet = book.AddWorksheet("Sheet1");
        Worksheet other = book.AddWorksheet("Sheet2");
        sheet.Store.SetValue(0, 1, CellValue.FromNumber(1));
        sheet.Store.SetValue(1, 1, CellValue.FromText("text"));
        sheet.Store.SetValue(2, 1, CellValue.FromBoolean(true));
        sheet.Store.SetValue(4, 1, CellValue.FromNumber(4));
        sheet.Store.SetValue(5, 1, CellValue.FromText("7"));
        sheet.Store.SetValue(6, 1, CellValue.FromText(string.Empty));
        sheet.Store.SetValue(0, 2, CellValue.FromError(CellError.Div0));
        for (int row = 0; row < 3; row++)
        {
            sheet.Store.SetValue(row, 3, CellValue.FromNumber((row + 1) * 10));
            sheet.Store.SetValue(row, 4, CellValue.FromNumber(row + 1));
        }

        other.Store.SetValue(0, 1, CellValue.FromNumber(100));
        return book;
    }

    private static FormulaValue Number(double value)
    {
        return FormulaValue.FromScalar(CellValue.FromNumber(value));
    }

    // The implementations that these tests need, written with the helpers under test.
    private static FunctionBindings TestBindings()
    {
        var bindings = new FunctionBindings();
        bindings.Set(FormulaFunctionId.Sum, static call =>
        {
            var numbers = new List<double>();
            CellValue error = AggregateArguments.CollectNumbers(call, 0, numbers);
            if (!error.IsEmpty)
            {
                return FormulaValue.FromScalar(error);
            }

            double sum = 0;
            foreach (double number in numbers)
            {
                sum += number;
            }

            return Number(sum);
        });
        bindings.Set(FormulaFunctionId.Count, static call => Number(CountWhere(call, static (item, evaluator) => AggregateArguments.CountsAsNumber(item, evaluator))));
        bindings.Set(FormulaFunctionId.CountA, static call => Number(CountWhere(call, static (item, _) => AggregateArguments.CountsAsValue(item))));
        bindings.Set(FormulaFunctionId.And, static call => Logical(call, true));
        bindings.Set(FormulaFunctionId.Or, static call => Logical(call, false));
        bindings.Set(FormulaFunctionId.If, static call =>
        {
            CellValue test = call.Boolean(0);
            if (test.Kind == CellValueKind.Error)
            {
                return FormulaValue.FromScalar(test);
            }

            if (test.Boolean)
            {
                return call.Argument(1);
            }

            return call.ArgumentCount > 2 ? call.Argument(2) : FormulaValue.FromScalar(CellValue.FromBoolean(false));
        });
        bindings.Set(FormulaFunctionId.IfError, static call =>
        {
            CellValue value = call.Scalar(0);
            return value.Kind == CellValueKind.Error ? call.Argument(1) : FormulaValue.FromScalar(value);
        });
        bindings.Set(FormulaFunctionId.Pi, static _ => Number(Math.PI));
        return bindings;
    }

    private static double CountWhere(FunctionCall call, Func<AggregateItem, FormulaEvaluator, bool> counts)
    {
        double count = 0;
        for (int i = 0; i < call.ArgumentCount; i++)
        {
            foreach (AggregateItem item in AggregateArguments.Items(call.Evaluator, call.Argument(i)))
            {
                if (counts(item, call.Evaluator))
                {
                    count++;
                }
            }
        }

        return count;
    }

    // AND (isAnd) and OR over the items of every argument; #VALUE! when no usable value remains.
    private static FormulaValue Logical(FunctionCall call, bool isAnd)
    {
        bool any = false;
        bool result = isAnd;
        for (int i = 0; i < call.ArgumentCount; i++)
        {
            foreach (AggregateItem item in AggregateArguments.Items(call.Evaluator, call.Argument(i)))
            {
                switch (AggregateArguments.ReadLogical(item, out bool value, out CellError error))
                {
                    case AggregateOutcome.Error:
                        return FormulaValue.FromError(error);
                    case AggregateOutcome.Use:
                        any = true;
                        result = isAnd ? result && value : result || value;
                        break;
                }
            }
        }

        return any ? FormulaValue.FromScalar(CellValue.FromBoolean(result)) : FormulaValue.FromError(CellError.Value);
    }

    private sealed record Evaluation(CellValue Computed, CellValue Resolved, FunctionContext Context);

    private static Evaluation Evaluate(string formula, CellValue cached = default, UnsupportedFunctionLog? log = null, FunctionBindings? bindings = null, ChartWorkbook? book = null)
    {
        book ??= NewBook();
        var context = new FunctionContext(log, cached);
        var evaluator = new FormulaEvaluator(new ReferenceResolver(book, book.Worksheets[0]), (19, 9), new FunctionDispatcher(context, bindings ?? TestBindings()));
        CellValue computed = evaluator.EvaluateResult(FormulaParser.Parse(formula, FormulaParseContext.CellFormula, book.Options));
        return new Evaluation(computed, context.ResolveResult(computed), context);
    }

    private static CellValue Eval(string formula, ChartWorkbook? book = null)
    {
        return Evaluate(formula, book: book).Computed;
    }

    private static void AssertNumber(double expected, string formula)
    {
        CellValue value = Eval(formula);
        Assert.AreEqual(CellValueKind.Number, value.Kind, formula + " gave " + value);
        Assert.AreEqual(expected, value.Number, formula);
    }

    private static void AssertError(CellError expected, string formula)
    {
        CellValue value = Eval(formula);
        Assert.AreEqual(CellValueKind.Error, value.Kind, formula + " gave " + value);
        Assert.AreEqual(expected, value.Error, formula);
    }

    private static void AssertBoolean(bool expected, string formula)
    {
        CellValue value = Eval(formula);
        Assert.AreEqual(CellValueKind.Boolean, value.Kind, formula + " gave " + value);
        Assert.AreEqual(expected, value.Boolean, formula);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // The table.

    private static readonly string[] s_specNames =
    [
        "SUM", "AVERAGE", "MIN", "MAX", "COUNT", "COUNTA", "IF", "AND", "OR", "NOT", "ROUND", "ABS", "CONCAT", "CONCATENATE", "TRUE", "FALSE",
        "ROUNDUP", "ROUNDDOWN", "INT", "TRUNC", "SIGN", "MOD", "POWER", "SQRT", "EXP", "LN", "LOG", "LOG10", "PI", "PRODUCT", "SUMPRODUCT", "RAND", "RANDBETWEEN",
        "SUMIF", "SUMIFS", "COUNTIF", "COUNTIFS", "AVERAGEIF", "AVERAGEIFS", "COUNTBLANK",
        "MEDIAN", "STDEV", "STDEV.S", "STDEV.P", "VAR", "VAR.S", "VAR.P", "LARGE", "SMALL", "RANK", "RANK.EQ", "PERCENTILE", "PERCENTILE.INC", "QUARTILE", "QUARTILE.INC",
        "IFERROR", "IFNA", "ISBLANK", "ISNUMBER", "ISTEXT", "ISLOGICAL", "ISERROR", "ISERR", "ISNA", "NA",
        "TEXT", "VALUE", "LEFT", "RIGHT", "MID", "LEN", "FIND", "SEARCH", "UPPER", "LOWER", "TRIM", "SUBSTITUTE", "REPT",
        "DATE", "TIME", "YEAR", "MONTH", "DAY", "HOUR", "MINUTE", "SECOND", "EDATE", "EOMONTH", "WEEKDAY", "TODAY", "NOW",
        "INDEX", "MATCH", "VLOOKUP", "HLOOKUP", "CHOOSE", "ROW", "COLUMN", "ROWS", "COLUMNS",
        "XLOOKUP", "XMATCH", "IFS", "SWITCH", "MAXIFS", "MINIFS", "TEXTJOIN", "LET", "SEQUENCE", "FILTER", "SORT", "UNIQUE",
    ];

    // The names that section 6.11.8 stores with _xlfn. (the first set) and with _xlfn._xlws. (the second).
    private static readonly string[] s_storedFuture =
    [
        "CONCAT", "STDEV.S", "STDEV.P", "VAR.S", "VAR.P", "RANK.EQ", "PERCENTILE.INC", "QUARTILE.INC", "IFNA", "XLOOKUP", "XMATCH", "IFS", "SWITCH",
        "MAXIFS", "MINIFS", "TEXTJOIN", "LET", "SEQUENCE", "UNIQUE",
    ];

    private static readonly string[] s_storedWorksheet = ["FILTER", "SORT"];

    [TestMethod]
    public void Table_HoldsTheFunctionsOfSection6118_OneDescriptorPerIdentifierInOrder()
    {
        Assert.AreEqual(112, s_specNames.Length);
        Assert.AreEqual(s_specNames.Length, FunctionTable.Count);
        Assert.AreEqual(Enum.GetValues<FormulaFunctionId>().Length, FunctionTable.Count);
        for (int i = 0; i < s_specNames.Length; i++)
        {
            FunctionDescriptor descriptor = FunctionTable.Describe((FormulaFunctionId)i);
            Assert.AreEqual((FormulaFunctionId)i, descriptor.Id);
            Assert.AreEqual(s_specNames[i], descriptor.Name);
        }
    }

    [TestMethod]
    public void Table_Describe_RejectsAnIdentifierOutsideTheTable()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => FunctionTable.Describe((FormulaFunctionId)FunctionTable.Count));
    }

    [TestMethod]
    public void Table_TryFind_IgnoresCase_AndKnowsNoOtherFunction()
    {
        foreach (string name in s_specNames)
        {
            Assert.IsTrue(FunctionTable.TryFind(name, out FunctionDescriptor upper), name);
            Assert.IsTrue(FunctionTable.TryFind(name.ToLowerInvariant(), out FunctionDescriptor lower), name);
            Assert.AreEqual(upper.Id, lower.Id);
            Assert.AreEqual(name, upper.Name);
        }

        foreach (string name in new[] { "WEBSERVICE", "INDIRECT", "OFFSET", "XOR", "SORTBY", "FOO", string.Empty, "SUM " })
        {
            Assert.IsFalse(FunctionTable.TryFind(name, out _), name);
        }
    }

    [TestMethod]
    public void Table_StoredPrefixes_AgreeWithSection6118()
    {
        foreach (string name in s_specNames)
        {
            bool found = FutureFunctionPrefixes.TryGetStoredPrefix(name, out FormulaPrefix prefix);
            if (s_storedFuture.Contains(name))
            {
                Assert.IsTrue(found && prefix == FormulaPrefix.Future, name);
            }
            else if (s_storedWorksheet.Contains(name))
            {
                Assert.IsTrue(found && prefix == FormulaPrefix.FutureWorksheet, name);
            }
            else
            {
                Assert.IsFalse(found, name + " is stored as named");
            }
        }
    }

    [TestMethod]
    public void Table_VolatileFlag_IsSetForTodayNowRandAndRandBetween()
    {
        string[] volatileNames = [.. Enum.GetValues<FormulaFunctionId>().Select(FunctionTable.Describe).Where(static d => d.IsVolatile).Select(static d => d.Name)];

        Assert.AreEqual("NOW,RAND,RANDBETWEEN,TODAY", string.Join(",", volatileNames.OrderBy(static name => name, StringComparer.Ordinal)));
    }

    [TestMethod]
    [DataRow("SUM", 0, false)]
    [DataRow("SUM", 1, true)]
    [DataRow("SUM", 255, true)]
    [DataRow("SUM", 256, false)]
    [DataRow("IF", 0, false)]
    [DataRow("IF", 1, true)]
    [DataRow("IF", 3, true)]
    [DataRow("IF", 4, false)]
    [DataRow("PI", 0, true)]
    [DataRow("PI", 1, false)]
    [DataRow("TRUE", 0, true)]
    [DataRow("ROUND", 1, false)]
    [DataRow("ROUND", 2, true)]
    [DataRow("ROUND", 3, false)]
    [DataRow("SUMIFS", 2, false)]
    [DataRow("SUMIFS", 3, true)]
    [DataRow("SUMIFS", 4, false)]
    [DataRow("SUMIFS", 5, true)]
    [DataRow("SUMIFS", 255, true)]
    [DataRow("COUNTIFS", 1, false)]
    [DataRow("COUNTIFS", 2, true)]
    [DataRow("COUNTIFS", 3, false)]
    [DataRow("COUNTIFS", 254, true)]
    [DataRow("IFS", 2, true)]
    [DataRow("IFS", 3, false)]
    [DataRow("LET", 3, true)]
    [DataRow("LET", 4, false)]
    [DataRow("LET", 5, true)]
    [DataRow("CHOOSE", 1, false)]
    [DataRow("CHOOSE", 2, true)]
    [DataRow("CHOOSE", 254, true)]
    [DataRow("CHOOSE", 255, false)]
    [DataRow("SWITCH", 2, false)]
    [DataRow("SWITCH", 3, true)]
    [DataRow("SWITCH", 4, true)]
    [DataRow("XLOOKUP", 6, true)]
    [DataRow("XLOOKUP", 7, false)]
    public void Table_ArgumentCounts_FollowTheArgumentColumnOfSection6118(string name, int count, bool accepted)
    {
        Assert.IsTrue(FunctionTable.TryFind(name, out FunctionDescriptor descriptor));

        Assert.AreEqual(accepted, descriptor.AcceptsArgumentCount(count), name + " with " + count);
    }

    [TestMethod]
    [DataRow("IF", "0,1,1")]
    [DataRow("IFERROR", "0,1")]
    [DataRow("IFNA", "0,1")]
    [DataRow("CHOOSE", "0,1,1,1,1")]
    [DataRow("IFS", "1,1,1,1")]
    [DataRow("SWITCH", "0,1,1,1,1")]
    [DataRow("LET", "1,1,1")]
    [DataRow("SUM", "0,0,0")]
    [DataRow("AND", "0,0")]
    [DataRow("OR", "0,0")]
    [DataRow("VLOOKUP", "0,0,0,0")]
    public void Table_LazyArguments_AreTheOnesThatSection6127Names(string name, string lazy)
    {
        Assert.IsTrue(FunctionTable.TryFind(name, out FunctionDescriptor descriptor));
        int[] expected = [.. lazy.Split(',').Select(static part => int.Parse(part, CultureInfo.InvariantCulture))];

        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i] == 1, descriptor.IsLazy(i), name + " argument " + i);
        }
    }

    [TestMethod]
    public void Table_LazyArguments_ReachTheLastArgumentOfAVariadicFunction()
    {
        Assert.IsTrue(FunctionTable.TryFind("CHOOSE", out FunctionDescriptor choose));

        Assert.IsFalse(choose.IsLazy(0));
        Assert.IsTrue(choose.IsLazy(200));
        Assert.IsTrue(choose.IsLazy(253));
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Dispatch.

    [TestMethod]
    public void Dispatch_CallsTheImplementation_ByNameWithoutRegardToCaseOrPrefix()
    {
        AssertNumber(5, "SUM(B1:B7)");
        AssertNumber(5, "sum(B1:B7)");
        AssertNumber(5, "_xlfn.SUM(B1:B7)");
        AssertNumber(5, "Sum((B1,B5))");
        AssertNumber(Math.PI, "PI()");
        AssertNumber(Math.PI, "pi()");
    }

    [TestMethod]
    public void Dispatch_UsesTheValuesOfNestedCalls()
    {
        AssertNumber(7, "SUM(IF(TRUE,3,4),4)");
        AssertNumber(8, "SUM(IF(FALSE,3,4),SUM(1,3))");
        AssertNumber(5, "IFERROR(SUM(B1:B7),0)");
    }

    [TestMethod]
    public void Dispatch_WrongArgumentCount_IsValueError_AndTheImplementationIsNotCalled()
    {
        var bindings = new FunctionBindings();
        int calls = 0;
        bindings.Set(FormulaFunctionId.Pi, _ =>
        {
            calls++;
            return Number(3);
        });
        bindings.Set(FormulaFunctionId.If, _ =>
        {
            calls++;
            return Number(3);
        });

        Assert.AreEqual(CellError.Value, Evaluate("PI(1)", bindings: bindings).Computed.Error);
        Assert.AreEqual(CellError.Value, Evaluate("IF(1,2,3,4)", bindings: bindings).Computed.Error);
        Assert.AreEqual(CellError.Value, Evaluate("IF()", bindings: bindings).Computed.Error);
        Assert.AreEqual(0, calls);
        Assert.AreEqual(3d, Evaluate("PI()", bindings: bindings).Computed.Number);
        Assert.AreEqual(1, calls);
    }

    [TestMethod]
    public void Dispatch_ArgumentCountOfPairedFunctions_IsCheckedForParity()
    {
        var bindings = new FunctionBindings();
        bindings.Set(FormulaFunctionId.SumIfs, _ => Number(1));
        bindings.Set(FormulaFunctionId.CountIfs, _ => Number(2));

        Assert.AreEqual(1d, Evaluate("SUMIFS(B1:B2,B1:B2,1)", bindings: bindings).Computed.Number);
        Assert.AreEqual(CellError.Value, Evaluate("SUMIFS(B1:B2,B1:B2)", bindings: bindings).Computed.Error);
        Assert.AreEqual(2d, Evaluate("COUNTIFS(B1:B2,1,B1:B2,1)", bindings: bindings).Computed.Number);
        Assert.AreEqual(CellError.Value, Evaluate("COUNTIFS(B1:B2,1,B1:B2)", bindings: bindings).Computed.Error);
    }

    [TestMethod]
    public void Dispatch_EvaluatesTheArgumentsThatAreNotLazy_ButNotTheLazyOnes()
    {
        // A call of an unsupported function leaves a trace in the log, so the log shows which arguments were evaluated.
        var log = new UnsupportedFunctionLog(null);
        Evaluate("IF(TRUE,1,WEBSERVICE(\"x\"))", log: log);
        Assert.IsEmpty(log.Met, "the branch that IF does not take is not evaluated");

        Evaluate("IF(TRUE,WEBSERVICE(\"x\"),1)", log: log);
        Assert.AreEqual("WEBSERVICE", string.Join(",", log.Met));

        var eager = new UnsupportedFunctionLog(null);
        Evaluate("SUM(1,INDIRECT(\"A1\"),OFFSET(A1,1,1))", log: eager);
        Assert.AreEqual("INDIRECT,OFFSET", string.Join(",", eager.Met));

        var tested = new UnsupportedFunctionLog(null);
        Evaluate("IF(WEBSERVICE(\"x\"),1,2)", log: tested);
        Assert.AreEqual("WEBSERVICE", string.Join(",", tested.Met));
    }

    [TestMethod]
    public void Dispatch_AnArgumentIsEvaluatedOnce_AndTheCallSeesReferencesUnreduced()
    {
        var bindings = new FunctionBindings();
        FormulaValue? seen = null;
        bindings.Set(FormulaFunctionId.Sum, call =>
        {
            seen = call.Argument(0);
            Assert.IsFalse(call.IsMissing(0));
            Assert.IsTrue(call.IsMissing(1));
            return Number(call.ArgumentCount);
        });

        Assert.AreEqual(2d, Evaluate("SUM(B1:B7,)", bindings: bindings).Computed.Number);
        Assert.AreEqual(FormulaValueKind.Reference, seen!.Value.Kind);
        Assert.AreEqual(7L, seen.Value.Reference!.GetCellCount(false));
    }

    [TestMethod]
    public void Dispatch_ScalarHelpers_CoerceByTheTableOfSection6113()
    {
        var bindings = new FunctionBindings();
        List<CellValue> got = [];
        bindings.Set(FormulaFunctionId.Sum, call =>
        {
            got.Add(call.Number(0));
            got.Add(call.Text(0));
            got.Add(call.Boolean(0));
            got.Add(call.Scalar(0));
            return Number(0);
        });

        Evaluate("SUM(\"12\")", bindings: bindings);
        Assert.AreEqual(12d, got[0].Number);
        Assert.AreEqual("12", got[1].Text);
        Assert.AreEqual(CellError.Value, got[2].Error);
        Assert.AreEqual("12", got[3].Text);

        got.Clear();
        Evaluate("SUM(B3)", bindings: bindings);
        Assert.AreEqual(1d, got[0].Number);
        Assert.AreEqual("TRUE", got[1].Text);
        Assert.IsTrue(got[2].Boolean);
        Assert.AreEqual(CellValueKind.Boolean, got[3].Kind);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Section 6.11.5, first table: SUM and the functions that read numbers.

    [TestMethod]
    public void Aggregate_Sum_IgnoresTextBooleansAndEmptyCellsOfAReference()
    {
        AssertNumber(5, "SUM(B1:B7)");
        AssertNumber(5, "SUM(B:B)");
        AssertNumber(0, "SUM(B3)");
        AssertNumber(0, "SUM(B2)");
        AssertNumber(0, "SUM(B4)");
        AssertNumber(0, "SUM(B6)");
        AssertNumber(60, "SUM(D1:D3)");
        AssertNumber(101, "SUM(Sheet1:Sheet2!B1)");
    }

    [TestMethod]
    public void Aggregate_Sum_ConvertsDirectArguments_AndTreatsAMissingArgumentAsZero()
    {
        AssertNumber(11, "SUM(TRUE,\"7\",3)");
        AssertNumber(45_292, "SUM(\"1/1/2024\")");
        AssertNumber(0.5, "SUM(\"50%\")");
        AssertNumber(1, "SUM(1,)");
        AssertNumber(0, "SUM(,)");
        AssertNumber(3, "SUM(1,,2)");
    }

    [TestMethod]
    public void Aggregate_Sum_OfDirectTextThatIsNoNumber_IsValueError()
    {
        AssertError(CellError.Value, "SUM(\"abc\")");
        AssertError(CellError.Value, "SUM(1,\"\")");
        AssertError(CellError.Value, "SUM(B1:B7,\"x\")");
    }

    [TestMethod]
    public void Aggregate_Sum_ReadsArrayElementsAsReferenceValues()
    {
        AssertNumber(5, "SUM({1,\"a\",TRUE,4})");
        AssertNumber(10, "SUM({1,2;3,4})");
        AssertNumber(6, "SUM({1,2},{3})");
    }

    [TestMethod]
    public void Aggregate_Sum_PropagatesTheFirstErrorInEvaluationOrder()
    {
        AssertError(CellError.NA, "SUM(#N/A,#DIV/0!)");
        AssertError(CellError.Div0, "SUM(1,C1)");
        AssertError(CellError.Div0, "SUM(B1:C1)");
        AssertError(CellError.Div0, "SUM(C1,#N/A)");
        AssertError(CellError.NA, "SUM(1,{1,#N/A,#NUM!})");
        AssertError(CellError.Ref, "SUM(#REF!)");
        AssertError(CellError.Ref, "SUM(Sheet9!A1)");
        AssertError(CellError.Name, "SUM([1]Sheet1!A1)");
    }

    [TestMethod]
    public void Aggregate_Sum_CollectsAtMostMaxCellsNumbers()
    {
        var options = new ChartWorkbookOptions { MaxCells = 2 };
        ChartWorkbook book = NewBook(options);

        Assert.AreEqual(5d, Eval("SUM(B1,B5)", book).Number);
        Assert.AreEqual(CellError.Value, Eval("SUM(B1,B5,B1)", book).Error);
        Assert.AreEqual(CellError.Value, Eval("SUM(B1:B7,D1:D3)", book).Error);
    }

    [TestMethod]
    public void Aggregate_CollectNumbers_StartsAtTheGivenArgument_AndRejectsNegativeStart()
    {
        ChartWorkbook book = NewBook();
        var evaluator = new FormulaEvaluator(new ReferenceResolver(book, book.Worksheets[0]));
        FormulaValue range = evaluator.Evaluate(FormulaParser.Parse("D1:D3"));
        var numbers = new List<double>();

        Assert.IsTrue(AggregateArguments.CollectNumbers(evaluator, range, numbers, 10).IsEmpty);
        Assert.AreEqual("10,20,30", string.Join(",", numbers.Select(static n => n.ToString(CultureInfo.InvariantCulture))));
        Assert.AreEqual(CellError.Value, AggregateArguments.CollectNumbers(evaluator, range, numbers, 4).Error);
        Assert.IsNotEmpty(numbers);
    }

    [TestMethod]
    public void Aggregate_Items_ListTheCellsOfEachAreaRowByRow_WithTheirOrigin()
    {
        ChartWorkbook book = NewBook();
        var evaluator = new FormulaEvaluator(new ReferenceResolver(book, book.Worksheets[0]));

        AggregateItem[] cells = [.. AggregateArguments.Items(evaluator, evaluator.Evaluate(FormulaParser.Parse("D1:E2")))];
        AggregateItem[] scalar = [.. AggregateArguments.Items(evaluator, evaluator.Evaluate(FormulaParser.Parse("5")))];
        AggregateItem[] missing = [.. AggregateArguments.Items(evaluator, evaluator.Evaluate(((FormulaFunctionCallExpression)FormulaParser.Parse("SUM(1,)")).Arguments[1]))];

        Assert.AreEqual("10,1,20,2", string.Join(",", cells.Select(static item => item.Value.Number.ToString(CultureInfo.InvariantCulture))));
        Assert.IsTrue(cells.All(static item => !item.IsDirect));
        Assert.HasCount(1, scalar);
        Assert.IsTrue(scalar[0].IsDirect);
        Assert.HasCount(1, missing);
        Assert.IsTrue(missing[0].IsMissing);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Section 6.11.5, second table: COUNT, COUNTA, AND and OR.

    [TestMethod]
    public void Aggregate_Count_CountsNumbersOfAReference_AndIgnoresErrorsWithoutPropagating()
    {
        AssertNumber(2, "COUNT(B1:B7)");
        AssertNumber(1, "COUNT(B1:C1)");
        AssertNumber(0, "COUNT(C1)");
        AssertNumber(3, "COUNT({1,2,\"a\",TRUE,#N/A,3})");
    }

    [TestMethod]
    public void Aggregate_Count_CountsDirectNumbersBooleansAndNumericText()
    {
        AssertNumber(3, "COUNT(1,\"7\",\"x\",TRUE,#N/A)");
        AssertNumber(1, "COUNT(\"1/1/2024\")");
        AssertNumber(1, "COUNT(1,)");
        AssertNumber(0, "COUNT(\"\")");
    }

    [TestMethod]
    public void Aggregate_CountA_CountsEveryNonEmptyValueOfAReference_ErrorsAndEmptyTextIncluded()
    {
        AssertNumber(6, "COUNTA(B1:B7)");
        AssertNumber(7, "COUNTA(B1:C1,B2:B7)");
        AssertNumber(1, "COUNTA(C1)");
        AssertNumber(0, "COUNTA(B4)");
        AssertNumber(3, "COUNTA({1,\"\",#N/A})");
    }

    [TestMethod]
    public void Aggregate_CountA_CountsEveryDirectArgumentThatIsNotMissing()
    {
        AssertNumber(2, "COUNTA(1,,\"x\")");
        AssertNumber(2, "COUNTA(#N/A,\"\")");
        AssertNumber(0, "COUNTA(,)");
    }

    [TestMethod]
    public void Aggregate_AndOr_UseBooleansAndNumbersOfAReference_AndIgnoreTextAndEmptyCells()
    {
        AssertBoolean(true, "AND(B1:B7)");
        AssertBoolean(true, "OR(B1:B7)");
        AssertBoolean(false, "AND(B1,B3,D1:E3,0)");
        AssertBoolean(true, "AND(B3,B5)");
        AssertBoolean(true, "OR({0,\"x\",2})");
        AssertBoolean(false, "AND({1,\"x\",0})");
    }

    [TestMethod]
    public void Aggregate_AndOr_UseDirectBooleansNumbersAndBooleanText()
    {
        AssertBoolean(true, "AND(TRUE,\"true\",1)");
        AssertBoolean(false, "AND(TRUE,\"FALSE\")");
        AssertBoolean(true, "OR(FALSE,\"True\")");
        AssertBoolean(false, "OR(0,FALSE)");
        AssertBoolean(false, "OR(FALSE,)");
        AssertBoolean(false, "AND(TRUE,)");
    }

    [TestMethod]
    public void Aggregate_AndOr_GiveValueError_ForOtherDirectTextAndWhenNoUsableValueRemains()
    {
        AssertError(CellError.Value, "AND(TRUE,\"x\")");
        AssertError(CellError.Value, "OR(\"x\")");
        AssertError(CellError.Value, "AND(B2)");
        AssertError(CellError.Value, "OR(B4)");
        AssertError(CellError.Value, "AND({\"a\",\"b\"})");
    }

    [TestMethod]
    public void Aggregate_AndOr_PropagateErrors()
    {
        AssertError(CellError.Div0, "AND(C1,#N/A)");
        AssertError(CellError.NA, "OR(TRUE,#N/A,C1)");
        AssertError(CellError.Div0, "OR(B1:C1)");
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Section 6.11.6: criteria. Values are written as "n:5", "t:text", "b:TRUE", "e:#N/A" and "empty".

    private static CellValue Value(string notation)
    {
        if (notation == "empty")
        {
            return CellValue.Empty;
        }

        string body = notation[2..];
        return notation[0] switch
        {
            'n' => CellValue.FromNumber(double.Parse(body, CultureInfo.InvariantCulture)),
            't' => CellValue.FromText(body),
            'b' => CellValue.FromBoolean(body == "TRUE"),
            _ => CellValue.FromError(body switch
            {
                "#N/A" => CellError.NA,
                "#DIV/0!" => CellError.Div0,
                "#VALUE!" => CellError.Value,
                _ => CellError.Num,
            }),
        };
    }

    private static bool Matches(string criterion, string cell, NumberFormatCulture? culture = null, DateSystem system = DateSystem.Excel1900)
    {
        return Criteria.Create(Value(criterion), culture ?? NumberFormatCulture.Invariant, system).IsMatch(Value(cell));
    }

    [TestMethod]
    [Requirement("FR-CHM-306")]
    [DataRow("n:5", "n:5", true)]
    [DataRow("n:5", "n:5.0000000000000009", true)]
    [DataRow("n:5", "n:6", false)]
    [DataRow("n:5", "t:5", false)]
    [DataRow("n:5", "b:TRUE", false)]
    [DataRow("n:5", "empty", false)]
    [DataRow("n:0", "empty", false)]
    [DataRow("n:0.30000000000000004", "n:0.3", true)]
    [DataRow("b:TRUE", "b:TRUE", true)]
    [DataRow("b:TRUE", "b:FALSE", false)]
    [DataRow("b:TRUE", "n:1", false)]
    [DataRow("b:FALSE", "b:FALSE", true)]
    [DataRow("e:#N/A", "e:#N/A", true)]
    [DataRow("e:#N/A", "e:#DIV/0!", false)]
    [DataRow("e:#N/A", "t:#N/A", false)]
    [DataRow("e:#N/A", "n:0", false)]
    public void Criteria_NumberBooleanAndErrorCriteria_MatchCellsEqualToThem(string criterion, string cell, bool expected)
    {
        Assert.AreEqual(expected, Matches(criterion, cell));
    }

    [TestMethod]
    [Requirement("FR-CHM-306")]
    [DataRow("t:=5", "n:5", true)]
    [DataRow("t:=5", "t:5", true)]
    [DataRow("t:=5", "t:5.0", true)]
    [DataRow("t:=5", "t:abc", false)]
    [DataRow("t:5", "n:5", true)]
    [DataRow("t:5", "n:6", false)]
    [DataRow("t:5", "t: 5 ", true)]
    [DataRow("t:<>5", "n:6", true)]
    [DataRow("t:<>5", "n:5", false)]
    [DataRow("t:<>5", "t:5", false)]
    [DataRow("t:<>5", "t:abc", true)]
    [DataRow("t:<>5", "empty", true)]
    [DataRow("t:<>5", "b:TRUE", true)]
    [DataRow("t:<>5", "e:#N/A", true)]
    [DataRow("t:>5", "n:6", true)]
    [DataRow("t:>5", "n:5", false)]
    [DataRow("t:>5", "n:4", false)]
    [DataRow("t:>5", "t:6", false)]
    [DataRow("t:>5", "empty", false)]
    [DataRow("t:>5", "b:TRUE", false)]
    [DataRow("t:>=5", "n:5", true)]
    [DataRow("t:>=5", "n:4.99", false)]
    [DataRow("t:<5", "n:4", true)]
    [DataRow("t:<5", "n:5", false)]
    [DataRow("t:<5", "empty", false)]
    [DataRow("t:<=5", "n:5", true)]
    [DataRow("t:<=5", "n:5.5", false)]
    [DataRow("t:>-1.5", "n:-1", true)]
    [DataRow("t:>-1.5", "n:-2", false)]
    [DataRow("t:=50%", "n:0.5", true)]
    [DataRow("t:>1e2", "n:101", true)]
    public void Criteria_NumericOperand_ComparesNumerically_AndEqualityAlsoMatchesNumericText(string criterion, string cell, bool expected)
    {
        Assert.AreEqual(expected, Matches(criterion, cell));
    }

    [TestMethod]
    [Requirement("FR-CHM-306")]
    [DataRow("t:>1/1/2024", "n:45293", true)]
    [DataRow("t:>1/1/2024", "n:45292", false)]
    [DataRow("t:>=1/1/2024", "n:45292", true)]
    [DataRow("t:<1/1/2024", "n:45291", true)]
    [DataRow("t:=2024-01-01", "n:45292", true)]
    [DataRow("t:=2024-01-01", "t:2024-01-01", true)]
    [DataRow("t:=2024-01-01", "n:45293", false)]
    [DataRow("t:<>1/1/2024", "n:45292", false)]
    [DataRow("t:>1/1/2024", "t:1/2/2024", false)]
    [DataRow("t:=12:00", "n:0.5", true)]
    [DataRow("t:=1 Jan 2024", "n:45292", true)]
    public void Criteria_DateAndTimeOperands_CompareAsSerials(string criterion, string cell, bool expected)
    {
        Assert.AreEqual(expected, Matches(criterion, cell));
    }

    [TestMethod]
    [Requirement("FR-CHM-306")]
    public void Criteria_DateOperand_UsesTheDateSystemOfTheWorkbook()
    {
        // Serial 0 of the 1904 system is 1904-01-01, so 2024-01-01 is 45292 - 1462 = 43830.
        Assert.IsTrue(Matches("t:=2024-01-01", "n:43830", system: DateSystem.Excel1904));
        Assert.IsFalse(Matches("t:=2024-01-01", "n:45292", system: DateSystem.Excel1904));
    }

    [TestMethod]
    [Requirement("FR-CHM-306")]
    public void Criteria_NumericOperand_ReadsTheNumberWithTheCultureOfTheWorkbook()
    {
        var german = new NumberFormatCulture { DecimalSeparator = ",", GroupSeparator = "." };

        Assert.IsTrue(Matches("t:=1,5", "n:1.5", german));
        Assert.IsFalse(Matches("t:=1,5", "n:15", german));
        // In the invariant culture "1,5" is no number (a group separator needs three digits after it), so it is text.
        Assert.IsFalse(Matches("t:=1,5", "n:1.5"));
        Assert.IsTrue(Matches("t:=1,5", "t:1,5"));
    }

    [TestMethod]
    [Requirement("FR-CHM-306")]
    [DataRow("t:apple", "t:apple", true)]
    [DataRow("t:apple", "t:APPLE", true)]
    [DataRow("t:apple", "t:Apple", true)]
    [DataRow("t:apple", "t:apples", false)]
    [DataRow("t:apple", "t:appl", false)]
    [DataRow("t:apple", "n:5", false)]
    [DataRow("t:apple", "empty", false)]
    [DataRow("t:=apple", "t:Apple", true)]
    [DataRow("t:a*", "t:apple", true)]
    [DataRow("t:a*", "t:A", true)]
    [DataRow("t:a*", "t:banana", false)]
    [DataRow("t:a*", "n:5", false)]
    [DataRow("t:*e", "t:apple", true)]
    [DataRow("t:*e", "t:apples", false)]
    [DataRow("t:*pp*", "t:apple", true)]
    [DataRow("t:*", "t:", true)]
    [DataRow("t:*", "t:anything", true)]
    [DataRow("t:*", "empty", false)]
    [DataRow("t:*", "n:5", false)]
    [DataRow("t:a?c", "t:abc", true)]
    [DataRow("t:a?c", "t:ABC", true)]
    [DataRow("t:a?c", "t:ac", false)]
    [DataRow("t:a?c", "t:abcd", false)]
    [DataRow("t:???", "t:abc", true)]
    [DataRow("t:???", "t:ab", false)]
    [DataRow("t:a*b*c", "t:aXXbYYc", true)]
    [DataRow("t:a*b*c", "t:aXXbYY", false)]
    [DataRow("t:a*a*a*b", "t:aaaaaaaaaaaaaaaaaaaa", false)]
    [DataRow("t:~*", "t:*", true)]
    [DataRow("t:~*", "t:a", false)]
    [DataRow("t:a~*b", "t:a*b", true)]
    [DataRow("t:a~*b", "t:aXb", false)]
    [DataRow("t:a~?b", "t:a?b", true)]
    [DataRow("t:a~?b", "t:axb", false)]
    [DataRow("t:~~", "t:~", true)]
    [DataRow("t:~~*", "t:~anything", true)]
    [DataRow("t:a~", "t:a~", true)]
    [DataRow("t:~a", "t:a", true)]
    [DataRow("t:=a*", "t:apple", true)]
    public void Criteria_TextOperand_MatchesWithoutRegardToCase_WithWildcardsAndTildeEscapes(string criterion, string cell, bool expected)
    {
        Assert.AreEqual(expected, Matches(criterion, cell));
    }

    [TestMethod]
    [Requirement("FR-CHM-306")]
    [DataRow("t:<>apple", "t:Apple", false)]
    [DataRow("t:<>apple", "t:pear", true)]
    [DataRow("t:<>apple", "n:5", true)]
    [DataRow("t:<>apple", "empty", true)]
    [DataRow("t:<>a*", "t:apple", false)]
    [DataRow("t:<>a*", "t:banana", true)]
    [DataRow("t:<>a*", "n:5", true)]
    [DataRow("t:>m", "t:n", true)]
    [DataRow("t:>m", "t:Z", true)]
    [DataRow("t:>m", "t:M", false)]
    [DataRow("t:>m", "t:a", false)]
    [DataRow("t:>m", "n:5", false)]
    [DataRow("t:>m", "empty", false)]
    [DataRow("t:>=m", "t:M", true)]
    [DataRow("t:>=m", "t:mm", true)]
    [DataRow("t:<b", "t:a", true)]
    [DataRow("t:<b", "t:B", false)]
    [DataRow("t:<b", "t:c", false)]
    [DataRow("t:<b", "n:1", false)]
    [DataRow("t:<=b", "t:B", true)]
    [DataRow("t:<=b", "t:ba", false)]
    [DataRow("t:>a*", "t:a*", false)]
    [DataRow("t:>a*", "t:b", true)]
    public void Criteria_NotEqualAndOrderingOperators_FollowSection6114ForText(string criterion, string cell, bool expected)
    {
        Assert.AreEqual(expected, Matches(criterion, cell));
    }

    [TestMethod]
    [Requirement("FR-CHM-306")]
    [DataRow("t:", "empty", true)]
    [DataRow("t:", "t:", true)]
    [DataRow("t:", "t:a", false)]
    [DataRow("t:", "n:0", false)]
    [DataRow("t:", "b:FALSE", false)]
    [DataRow("t:=", "empty", true)]
    [DataRow("t:=", "t:", false)]
    [DataRow("t:=", "n:0", false)]
    [DataRow("t:<>", "empty", false)]
    [DataRow("t:<>", "t:", true)]
    [DataRow("t:<>", "t:a", true)]
    [DataRow("t:<>", "n:0", true)]
    [DataRow("t:<>", "e:#N/A", true)]
    [DataRow("empty", "n:0", true)]
    [DataRow("empty", "empty", false)]
    [DataRow("empty", "t:", false)]
    [DataRow("empty", "n:1", false)]
    public void Criteria_BlankCriteria_MatchEmptyCellsAndEmptyText(string criterion, string cell, bool expected)
    {
        Assert.AreEqual(expected, Matches(criterion, cell));
    }

    [TestMethod]
    [Requirement("FR-CHM-306")]
    [DataRow("t:TRUE", "b:TRUE", true)]
    [DataRow("t:true", "b:TRUE", true)]
    [DataRow("t:TRUE", "b:FALSE", false)]
    [DataRow("t:TRUE", "t:TRUE", false)]
    [DataRow("t:=FALSE", "b:FALSE", true)]
    [DataRow("t:<>TRUE", "b:FALSE", true)]
    [DataRow("t:<>TRUE", "b:TRUE", false)]
    [DataRow("t:#N/A", "e:#N/A", true)]
    [DataRow("t:#n/a", "e:#N/A", true)]
    [DataRow("t:#N/A", "e:#DIV/0!", false)]
    [DataRow("t:=#DIV/0!", "e:#DIV/0!", true)]
    [DataRow("t:<>#N/A", "n:5", true)]
    [DataRow("t:<>#N/A", "e:#N/A", false)]
    [DataRow("t:a*", "e:#N/A", false)]
    [DataRow("t:>0", "e:#N/A", false)]
    public void Criteria_BooleanAndErrorOperands_MatchBooleanAndErrorCells(string criterion, string cell, bool expected)
    {
        Assert.AreEqual(expected, Matches(criterion, cell));
    }

    [TestMethod]
    [Requirement("FR-CHM-306")]
    [DataRow("<=5", "LessOrEqual", "5")]
    [DataRow(">=5", "GreaterOrEqual", "5")]
    [DataRow("<>5", "NotEqual", "5")]
    [DataRow("=5", "Equal", "5")]
    [DataRow("<5", "Less", "5")]
    [DataRow(">5", "Greater", "5")]
    [DataRow("5", "Equal", "5")]
    [DataRow("==5", "Equal", "=5")]
    [DataRow("=<5", "Equal", "<5")]
    [DataRow("<=", "LessOrEqual", "")]
    [DataRow("", "Equal", "")]
    [DataRow(" >5", "Equal", " >5")]
    public void Criteria_SplitOperator_SplitsTheTextOfACriterion(string text, string expectedOperator, string expectedOperand)
    {
        string operand = Criteria.SplitOperator(text, out CriteriaOperator op);

        Assert.AreEqual(Enum.Parse<CriteriaOperator>(expectedOperator), op);
        Assert.AreEqual(expectedOperand, operand);
    }

    [TestMethod]
    [Requirement("FR-CHM-306")]
    [DataRow("t:", true)]
    [DataRow("t:<>5", true)]
    [DataRow("t:=", true)]
    [DataRow("t:<>", false)]
    [DataRow("t:5", false)]
    [DataRow("t:abc", false)]
    [DataRow("t:<>abc", true)]
    [DataRow("t:>abc", false)]
    [DataRow("t:*", false)]
    [DataRow("n:5", false)]
    [DataRow("empty", false)]
    [DataRow("b:TRUE", false)]
    [DataRow("e:#N/A", false)]
    public void Criteria_MatchesEmptyCell_TellsWhetherCellsBeyondTheUsedRangeCount(string criterion, bool expected)
    {
        var compiled = Criteria.Create(Value(criterion), NumberFormatCulture.Invariant, DateSystem.Excel1900);

        Assert.AreEqual(expected, compiled.MatchesEmptyCell);
    }

    [TestMethod]
    [Requirement("FR-CHM-306")]
    public void Criteria_Create_RejectsANullCulture()
    {
        Assert.Throws<ArgumentNullException>(() => Criteria.Create(CellValue.FromText("a"), null!, DateSystem.Excel1900));
    }

    [TestMethod]
    [Requirement("FR-CHM-306")]
    public void Criteria_WildcardMatch_IsFastWhenManyStarsCannotMatch()
    {
        string text = new('a', 2_000);

        Assert.IsFalse(Criteria.WildcardMatch("*a*a*a*a*a*a*b", text));
        Assert.IsTrue(Criteria.WildcardMatch("*a*a*a*a*a*a", text));
        Assert.IsTrue(Criteria.WildcardMatch("**", string.Empty));
        Assert.IsFalse(Criteria.WildcardMatch("?", string.Empty));
        Assert.IsTrue(Criteria.WildcardMatch(string.Empty, string.Empty));
        Assert.IsFalse(Criteria.WildcardMatch(string.Empty, "a"));
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Section 6.11.6 rule 6: criteria ranges aligned from their top-left cells.

    private static CriteriaRange Range(ChartWorkbook book, string reference)
    {
        var evaluator = new FormulaEvaluator(new ReferenceResolver(book, book.Worksheets[0]));
        FormulaValue value = evaluator.Evaluate(FormulaParser.Parse(reference));
        Assert.IsTrue(CriteriaRange.TryCreate(evaluator, value, out CriteriaRange? range, out _), reference);
        return range!;
    }

    private static CellError RangeError(ChartWorkbook book, string expression)
    {
        var evaluator = new FormulaEvaluator(new ReferenceResolver(book, book.Worksheets[0]));
        FormulaValue value = evaluator.Evaluate(FormulaParser.Parse(expression));
        Assert.IsFalse(CriteriaRange.TryCreate(evaluator, value, out CriteriaRange? range, out CellError error), expression);
        Assert.IsNull(range);
        return error;
    }

    [TestMethod]
    [Requirement("FR-CHM-306")]
    public void CriteriaRange_OfAnArea_HasItsShapeAndReadsItsCellsByPosition()
    {
        ChartWorkbook book = NewBook();

        CriteriaRange range = Range(book, "D1:E3");

        Assert.AreEqual(3, range.Rows);
        Assert.AreEqual(2, range.Columns);
        Assert.AreEqual(6L, range.CellCount);
        Assert.AreEqual(0, range.FirstRow);
        Assert.AreEqual(3, range.FirstColumn);
        Assert.AreEqual(10d, range.Get(0, 0).Number);
        Assert.AreEqual(3d, range.Get(2, 1).Number);
        Assert.AreEqual(20d, range.Get(1, 0).Number);
        Assert.Throws<ArgumentOutOfRangeException>(() => range.Get(3, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => range.Get(0, 2));
    }

    [TestMethod]
    [Requirement("FR-CHM-306")]
    public void CriteriaRange_OfAWholeColumn_KeepsTheWholeShape_AndKnowsTheUsedPart()
    {
        ChartWorkbook book = NewBook();

        CriteriaRange column = Range(book, "B:B");
        CriteriaRange other = Range(book, "D:D");
        CriteriaRange small = Range(book, "B1:B7");

        Assert.AreEqual(1_048_576, column.Rows);
        Assert.AreEqual(1, column.Columns);
        Assert.AreEqual(7, column.UsedRows);
        Assert.AreEqual(1, column.UsedColumns);
        Assert.IsTrue(column.HasSameShape(other));
        Assert.IsFalse(column.HasSameShape(small));
        Assert.AreEqual(CellValueKind.Empty, column.Get(1_000_000, 0).Kind);
        Assert.AreEqual(4d, column.Get(4, 0).Number);
        Assert.AreEqual(7, other.UsedRows, "the used part is that of the worksheet, not of the column");
    }

    [TestMethod]
    [Requirement("FR-CHM-306")]
    public void CriteriaRange_AnAreaBelowAndRightOfTheStoredCells_HasNoUsedPart()
    {
        ChartWorkbook book = NewBook();

        CriteriaRange below = Range(book, "B20:C30");
        CriteriaRange right = Range(book, "G1:H2");

        Assert.AreEqual(0, below.UsedRows);
        Assert.AreEqual(0, right.UsedColumns);
        Assert.AreEqual(CellValueKind.Empty, below.Get(0, 0).Kind);
        Assert.AreEqual(11, below.Rows);
    }

    [TestMethod]
    [Requirement("FR-CHM-306")]
    public void CriteriaRange_Resize_KeepsTheTopLeftCell_AsTheSumRangeOfSumIfIsSized()
    {
        ChartWorkbook book = NewBook();
        CriteriaRange sum = Range(book, "D2");
        CriteriaRange criteria = Range(book, "E1:E2");

        CriteriaRange sized = sum.Resize(criteria.Rows, criteria.Columns);

        Assert.IsTrue(sized.HasSameShape(criteria));
        Assert.AreEqual(1, sized.FirstRow);
        Assert.AreEqual(3, sized.FirstColumn);
        Assert.AreEqual(20d, sized.Get(0, 0).Number);
        Assert.AreEqual(30d, sized.Get(1, 0).Number);
        Assert.AreEqual(1, sum.Rows);
    }

    [TestMethod]
    [Requirement("FR-CHM-306")]
    public void CriteriaRange_Resize_IsCutAtTheEdgeOfTheGrid_AndRejectsAnEmptySize()
    {
        ChartWorkbook book = NewBook();
        CriteriaRange last = Range(book, "XFD1048575");

        CriteriaRange sized = last.Resize(5, 5);

        Assert.AreEqual(2, sized.Rows);
        Assert.AreEqual(1, sized.Columns);
        Assert.Throws<ArgumentOutOfRangeException>(() => last.Resize(0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => last.Resize(1, 0));
    }

    [TestMethod]
    [Requirement("FR-CHM-306")]
    public void CriteriaRange_TryCreate_OnlyAcceptsOneAreaOfOneWorksheet()
    {
        ChartWorkbook book = NewBook();

        Assert.AreEqual(CellError.Value, RangeError(book, "(B1:B2,D1:D2)"));
        Assert.AreEqual(CellError.Value, RangeError(book, "Sheet1:Sheet2!B1"));
        Assert.AreEqual(CellError.Value, RangeError(book, "{1,2}"));
        Assert.AreEqual(CellError.Value, RangeError(book, "5"));
        Assert.AreEqual(CellError.Ref, RangeError(book, "#REF!"));
        Assert.AreEqual(CellError.Ref, RangeError(book, "Sheet9!A1"));
        Assert.AreEqual(CellError.Name, RangeError(book, "[1]Sheet1!A1"));
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Section 6.11.9 and FR-CHM-313: unsupported functions.

    [TestMethod]
    [DataRow("INDIRECT", "P3Candidate")]
    [DataRow("OFFSET", "P3Candidate")]
    [DataRow("WEBSERVICE", "Never")]
    [DataRow("FILTERXML", "Never")]
    [DataRow("IMAGE", "Never")]
    [DataRow("STOCKHISTORY", "Never")]
    [DataRow("TRANSLATE", "Never")]
    [DataRow("DETECTLANGUAGE", "Never")]
    [DataRow("CALL", "Never")]
    [DataRow("REGISTER.ID", "Never")]
    [DataRow("RTD", "Never")]
    [DataRow("CUBEKPIMEMBER", "Never")]
    [DataRow("CUBEMEMBER", "Never")]
    [DataRow("CUBEMEMBERPROPERTY", "Never")]
    [DataRow("CUBERANKEDMEMBER", "Never")]
    [DataRow("CUBESET", "Never")]
    [DataRow("CUBESETCOUNT", "Never")]
    [DataRow("CUBEVALUE", "Never")]
    [DataRow("PY", "Never")]
    [DataRow("INFO", "NotPlanned")]
    [DataRow("CELL", "NotPlanned")]
    [DataRow("LAMBDA", "NotPlanned")]
    [DataRow("MAP", "NotPlanned")]
    [DataRow("REDUCE", "NotPlanned")]
    [DataRow("SCAN", "NotPlanned")]
    [DataRow("BYROW", "NotPlanned")]
    [DataRow("BYCOL", "NotPlanned")]
    [DataRow("MAKEARRAY", "NotPlanned")]
    [DataRow("ISOMITTED", "NotPlanned")]
    [DataRow("GETPIVOTDATA", "OwnerDecision")]
    [DataRow("RANDARRAY", "OwnerDecision")]
    [DataRow("SORTBY", "OwnerDecision")]
    [DataRow("TEXTSPLIT", "OwnerDecision")]
    [DataRow("GROUPBY", "OwnerDecision")]
    [DataRow("PIVOTBY", "OwnerDecision")]
    [DataRow("NPV", "OwnerDecision")]
    [DataRow("NoSuchFunction", "OwnerDecision")]
    public void Unsupported_Classify_GivesTheEntryOfSection6119(string name, string planName)
    {
        UnsupportedPlan plan = Enum.Parse<UnsupportedPlan>(planName);
        UnsupportedReason reason = UnsupportedFunctions.Classify(name);
        UnsupportedReason lower = UnsupportedFunctions.Classify(name.ToLowerInvariant());

        Assert.AreEqual(plan, reason.Plan);
        Assert.AreEqual(plan, lower.Plan);
        Assert.IsFalse(string.IsNullOrEmpty(reason.Reason));
        Assert.IsFalse(FunctionTable.TryFind(name, out _), "an unsupported function is not in the table");
    }

    [TestMethod]
    public void Unsupported_Classify_OfACallWithAWorkbookPrefix_IsAnAddInFunction()
    {
        var call = (FormulaFunctionCallExpression)FormulaParser.Parse("[1]!MyMacro(1)");

        Assert.AreEqual(UnsupportedPlan.Never, UnsupportedFunctions.Classify(call).Plan);
        Assert.AreEqual(UnsupportedPlan.OwnerDecision, UnsupportedFunctions.Classify(((FormulaFunctionCallExpression)FormulaParser.Parse("MyMacro(1)"))).Plan);
    }

    [TestMethod]
    [DataRow("WEBSERVICE(\"http://example.invalid\")")]
    [DataRow("FILTERXML(\"<a/>\",\"/a\")")]
    [DataRow("INDIRECT(\"B1\")")]
    [DataRow("OFFSET(B1,1,1)")]
    [DataRow("CALL(\"kernel32\",\"GetTickCount\",\"J\")")]
    [DataRow("REGISTER.ID(\"user32\",\"MessageBoxA\")")]
    [DataRow("RTD(\"server\",,\"topic\")")]
    [DataRow("CUBEVALUE(\"conn\",\"member\")")]
    [DataRow("IMAGE(\"https://example.invalid/a.png\")")]
    [DataRow("LAMBDA(x,x+1)")]
    [DataRow("MAP(B1:B2,LAMBDA(x,x))")]
    [DataRow("NPV(0.1,B1:B2)")]
    [DataRow("_xlfn.FILTERXML(\"<a/>\",\"/a\")")]
    [DataRow("[1]!MyMacro(1)")]
    public void Unsupported_WithoutACachedValue_IsNameError_AndIsRecorded(string formula)
    {
        var log = new UnsupportedFunctionLog(null);

        Evaluation evaluation = Evaluate(formula, log: log);

        Assert.AreEqual(CellValueKind.Error, evaluation.Computed.Kind, formula);
        Assert.AreEqual(CellError.Name, evaluation.Computed.Error, formula);
        Assert.AreEqual(CellError.Name, evaluation.Resolved.Error, formula);
        Assert.IsTrue(evaluation.Context.UnsupportedMet);
        Assert.HasCount(1, log.Met);
    }

    [TestMethod]
    public void Unsupported_WithACachedValue_KeepsTheCachedValue_WhateverTheFormulaComputes()
    {
        var cached = CellValue.FromNumber(42);

        Evaluation direct = Evaluate("WEBSERVICE(\"x\")", cached);
        Evaluation nested = Evaluate("1+OFFSET(B1,1,1)", cached);
        Evaluation caught = Evaluate("IFERROR(INDIRECT(\"B1\"),7)", cached);
        Evaluation inside = Evaluate("SUM(1,2,CUBEVALUE(\"c\"))", cached);

        Assert.AreEqual(CellError.Name, direct.Computed.Error);
        Assert.AreEqual(42d, direct.Resolved.Number);
        Assert.AreEqual(CellError.Name, nested.Computed.Error);
        Assert.AreEqual(42d, nested.Resolved.Number);
        Assert.AreEqual(7d, caught.Computed.Number);
        Assert.AreEqual(42d, caught.Resolved.Number);
        Assert.AreEqual(42d, inside.Resolved.Number);
    }

    [TestMethod]
    public void Unsupported_ACachedValueOfAnyKind_IsKept_AnEmptyTextIncluded()
    {
        Assert.AreEqual(string.Empty, Evaluate("INDIRECT(\"B1\")", CellValue.FromText(string.Empty)).Resolved.Text);
        Assert.AreEqual("a", Evaluate("INDIRECT(\"B1\")", CellValue.FromText("a")).Resolved.Text);
        Assert.IsFalse(Evaluate("INDIRECT(\"B1\")", CellValue.FromBoolean(false)).Resolved.Boolean);
        Assert.AreEqual(CellValueKind.Boolean, Evaluate("INDIRECT(\"B1\")", CellValue.FromBoolean(false)).Resolved.Kind);
        Assert.AreEqual(CellError.NA, Evaluate("INDIRECT(\"B1\")", CellValue.FromError(CellError.NA)).Resolved.Error);
    }

    [TestMethod]
    public void Unsupported_AFormulaWithoutAnUnsupportedFunction_IsNotTouchedByTheCachedValue()
    {
        Evaluation evaluation = Evaluate("SUM(B1:B7)", CellValue.FromNumber(42));

        Assert.IsFalse(evaluation.Context.UnsupportedMet);
        Assert.AreEqual(5d, evaluation.Resolved.Number);
    }

    [TestMethod]
    public void Unsupported_ASupportedFunctionWithoutAnImplementation_IsHandledAsUnsupported()
    {
        var log = new UnsupportedFunctionLog(null);

        Evaluation evaluation = Evaluate("SUM(B1:B7)", CellValue.FromNumber(9), log, new FunctionBindings());

        Assert.AreEqual(CellError.Name, evaluation.Computed.Error);
        Assert.AreEqual(9d, evaluation.Resolved.Number);
        Assert.AreEqual("SUM", string.Join(",", log.Met));
    }

    [TestMethod]
    public void Unsupported_AFunctionOfAnotherWorkbookAndALetParameterCall_AreNotLooked_UpInTheTable()
    {
        var log = new UnsupportedFunctionLog(null);

        Evaluate("[1]!SUM(1)", log: log);
        Evaluate("_xlpm.SUM(1)", log: log);

        Assert.AreEqual("SUM,[1]!SUM", string.Join(",", log.Met));
    }

    [TestMethod]
    public void Unsupported_ReportsPS1610_OncePerFunctionNameAndWorkbook()
    {
        var sink = new CollectingDiagnosticsSink();
        var log = new UnsupportedFunctionLog(new DiagnosticsReporter(sink));

        Evaluate("WEBSERVICE(\"a\")", log: log);
        Evaluate("webservice(\"b\")", log: log);
        Evaluate("_xlfn.WEBSERVICE(\"c\")", log: log);
        Evaluate("1+WEBSERVICE(\"d\")", CellValue.FromNumber(1), log);
        Evaluate("INDIRECT(\"B1\")+INDIRECT(\"B2\")", log: log);
        Evaluate("OFFSET(B1,0,0)", log: log);

        Assert.AreEqual(3, sink.Diagnostics.Count);
        Assert.IsTrue(sink.Diagnostics.All(static diagnostic => diagnostic.Code.Value == "PS1610"));
        Assert.AreEqual(
            "WEBSERVICE,INDIRECT,OFFSET",
            string.Join(",", sink.Diagnostics.Select(static diagnostic => diagnostic.Arguments.Single(static pair => pair.Key == "function").Value)));
    }

    [TestMethod]
    public void Unsupported_AnotherWorkbookReportsAgain_AndANewRunKeepsWhatWasReported()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        var first = new UnsupportedFunctionLog(reporter);
        var second = new UnsupportedFunctionLog(new DiagnosticsReporter(sink));

        Evaluate("INDIRECT(\"B1\")", log: first);
        first.BeginRun();
        Evaluate("INDIRECT(\"B1\")", log: first);
        Evaluate("INDIRECT(\"B1\")", log: second);

        Assert.AreEqual(2, sink.Diagnostics.Count, "one for each workbook");
        Assert.AreEqual("INDIRECT", string.Join(",", first.Met));
    }

    [TestMethod]
    public void Unsupported_BeginRun_ForgetsTheNamesMetForTheResult_AndTheNamesComeSorted()
    {
        var log = new UnsupportedFunctionLog(null);

        Evaluate("OFFSET(B1,1,1)+INDIRECT(\"B1\")", log: log);
        Evaluate("WEBSERVICE(\"a\")", log: log);
        Assert.AreEqual("INDIRECT,OFFSET,WEBSERVICE", string.Join(",", log.Met));

        log.BeginRun();
        Assert.IsEmpty(log.Met);
        Evaluate("OFFSET(B1,1,1)", log: log);
        Assert.AreEqual("OFFSET", string.Join(",", log.Met));
    }

    [TestMethod]
    public void Unsupported_Record_ReportsTheFirstSightingOnly_AndTellsSo()
    {
        var sink = new CollectingDiagnosticsSink();
        var log = new UnsupportedFunctionLog(new DiagnosticsReporter(sink));
        UnsupportedReason reason = UnsupportedFunctions.Classify("RTD");

        Assert.IsTrue(log.Record("rtd", reason));
        Assert.IsFalse(log.Record("RTD", reason));
        Assert.IsTrue(log.Record("CALL", UnsupportedFunctions.Classify("CALL")));

        Assert.AreEqual(2, sink.Diagnostics.Count);
        Assert.Throws<ArgumentNullException>(() => log.Record(null!, reason));
    }

    [TestMethod]
    public void Unsupported_TheDiagnosticCarriesTheFunctionNameAndTheReason()
    {
        var sink = new CollectingDiagnosticsSink();
        var log = new UnsupportedFunctionLog(new DiagnosticsReporter(sink));

        Evaluate("webservice(\"a\")", log: log);

        Diagnostic diagnostic = sink.Diagnostics.Single();
        Assert.AreEqual("PS1610", diagnostic.Code.Value);
        Assert.Contains(new KeyValuePair<string, string>("function", "WEBSERVICE"), diagnostic.Arguments);
        Assert.Contains(new KeyValuePair<string, string>("reason", "Network access."), diagnostic.Arguments);
    }

    [TestMethod]
    [Requirement("FR-CHM-903")]
    public void Unsupported_FunctionsThatWouldReachOutsideTheProcess_NeverReachAnImplementation()
    {
        // Every implementation that the table dispatches to is registered by this test; none is, for the functions of section 6.11.9.
        var bindings = new FunctionBindings();
        int reached = 0;
        foreach (FormulaFunctionId id in Enum.GetValues<FormulaFunctionId>())
        {
            bindings.Set(id, _ =>
            {
                reached++;
                return Number(0);
            });
        }

        foreach (string name in new[] { "WEBSERVICE", "FILTERXML", "IMAGE", "CALL", "REGISTER.ID", "RTD", "CUBEVALUE", "CUBEMEMBER", "PY", "INDIRECT", "OFFSET", "INFO", "CELL" })
        {
            Evaluation evaluation = Evaluate(name + "(1)", bindings: bindings);

            Assert.AreEqual(CellError.Name, evaluation.Computed.Error, name);
        }

        Assert.AreEqual(0, reached);
    }

    [TestMethod]
    public void FunctionContext_Defaults_HaveNoCachedValue_AndAnEmptyLog()
    {
        var context = new FunctionContext();

        Assert.IsTrue(context.CachedValue.IsEmpty);
        Assert.IsFalse(context.UnsupportedMet);
        Assert.IsEmpty(context.Unsupported.Met);
        Assert.AreEqual(CellError.Name, context.ResolveResult(CellValue.FromError(CellError.Name)).Error);

        context.MarkUnsupportedMet();

        Assert.IsTrue(context.UnsupportedMet);
        Assert.AreEqual(3d, context.ResolveResult(CellValue.FromNumber(3)).Number, "no cached value: the computed value stands");
    }

    [TestMethod]
    public void Dispatcher_RejectsNullArguments()
    {
        Assert.Throws<ArgumentNullException>(() => new FunctionDispatcher(null!));
        var dispatcher = new FunctionDispatcher(new FunctionContext());
        Assert.Throws<ArgumentNullException>(() => dispatcher.Call(null!, null!));
    }
}
