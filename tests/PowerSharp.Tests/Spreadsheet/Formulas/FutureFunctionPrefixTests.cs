// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Formulas;
using PowerSharp.Spreadsheet.Package;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.Formulas;

/// <summary>
/// Tests of the future-function prefixes (T16.20.05, spec 16 FR-CHM-300, sections 6.11.1 and 6.11.8): <c>Cell.Formula</c> without
/// <c>_xlfn.</c>, <c>_xlfn._xlws.</c> and <c>_xlpm.</c>; the writer adding the prefix of each function of the stored-as column of section 6.11.8 and
/// of the future-function list of [MS-XLSX] whether or not the caller typed it; the parameters of <c>LET</c> with their scope; text that must not
/// change. The pairs of the table below are written out by hand from the stored-as column of section 6.11.8 (first block) and from the
/// future-function list of [MS-XLSX] revision 31.0 (second block); nothing is read from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-300")]
public sealed class FutureFunctionPrefixTests
{
    // Name as the API has it, and as the file stores it: every prefixed function of the stored-as column of section 6.11.8.
    private static readonly (string Api, string Stored)[] s_section6118 =
    [
        ("CONCAT", "_xlfn.CONCAT"),
        ("STDEV.S", "_xlfn.STDEV.S"),
        ("STDEV.P", "_xlfn.STDEV.P"),
        ("VAR.S", "_xlfn.VAR.S"),
        ("VAR.P", "_xlfn.VAR.P"),
        ("RANK.EQ", "_xlfn.RANK.EQ"),
        ("PERCENTILE.INC", "_xlfn.PERCENTILE.INC"),
        ("QUARTILE.INC", "_xlfn.QUARTILE.INC"),
        ("IFNA", "_xlfn.IFNA"),
        ("XLOOKUP", "_xlfn.XLOOKUP"),
        ("XMATCH", "_xlfn.XMATCH"),
        ("IFS", "_xlfn.IFS"),
        ("SWITCH", "_xlfn.SWITCH"),
        ("MAXIFS", "_xlfn.MAXIFS"),
        ("MINIFS", "_xlfn.MINIFS"),
        ("TEXTJOIN", "_xlfn.TEXTJOIN"),
        ("LET", "_xlfn.LET"),
        ("SEQUENCE", "_xlfn.SEQUENCE"),
        ("FILTER", "_xlfn._xlws.FILTER"),
        ("SORT", "_xlfn._xlws.SORT"),
        ("UNIQUE", "_xlfn.UNIQUE"),
    ];

    // Functions of section 6.11.8 that are stored as named, and the four of the [MS-XLSX] list that carry no prefix there.
    private static readonly string[] s_unprefixed =
    [
        "SUM", "AVERAGE", "MIN", "MAX", "COUNT", "COUNTA", "IF", "AND", "OR", "NOT", "ROUND", "ABS", "CONCATENATE", "TRUE", "FALSE", "STDEV", "VAR",
        "RANK", "PERCENTILE", "QUARTILE", "MEDIAN", "IFERROR", "ISBLANK", "TEXT", "VLOOKUP", "INDEX", "MATCH", "SUMIFS", "TODAY",
        "ECMA.CEILING", "ISO.CEILING", "NETWORKDAYS.INTL", "WORKDAY.INTL",
    ];

    // Functions that the engine does not evaluate but that the file stores with a prefix, from the [MS-XLSX] list.
    private static readonly (string Api, string Stored)[] s_msXlsx =
    [
        ("AGGREGATE", "_xlfn.AGGREGATE"),
        ("BITAND", "_xlfn.BITAND"),
        ("CEILING.MATH", "_xlfn.CEILING.MATH"),
        ("CHISQ.DIST.RT", "_xlfn.CHISQ.DIST.RT"),
        ("DAYS", "_xlfn.DAYS"),
        ("FORECAST.ETS.CONFINT", "_xlfn.FORECAST.ETS.CONFINT"),
        ("FORECAST.LINEAR", "_xlfn.FORECAST.LINEAR"),
        ("HSTACK", "_xlfn.HSTACK"),
        ("RANDARRAY", "_xlfn.RANDARRAY"),
        ("SORTBY", "_xlfn.SORTBY"),
        ("TEXTSPLIT", "_xlfn.TEXTSPLIT"),
        ("Z.TEST", "_xlfn.Z.TEST"),
        ("PY", "_xlfn._xlws.PY"),
    ];

    private sealed class Harness : IDisposable
    {
        public Harness()
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public ChartWorkbook Read(byte[] bytes)
        {
            WorkbookReadResult result = WorkbookPackageReader.Read(new MemoryStream(bytes), ChartWorkbookOptions.Default, Scope);
            Assert.AreEqual(WorkbookReadStatus.Loaded, result.Status);
            return result.Workbook!;
        }

        // A save takes the whole progress of its operation, so each write has an operation of its own.
        public byte[] WriteNew(ChartWorkbook workbook)
        {
            using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            return WorkbookPackageWriter.WriteNew(workbook, scope);
        }

        public byte[] Write(ChartWorkbook workbook)
        {
            using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            return WorkbookPackageWriter.Write(workbook, scope);
        }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    private static string Sheet1Xml(byte[] package)
    {
        using var archive = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        using Stream stream = archive.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static string RawFormula(Worksheet sheet, int row, int column)
    {
        Assert.IsTrue(sheet.Store.TryGet(row, column, out CellRecord record));
        return record.Formula!;
    }

    // ------------------------------------------------------------------ the API shows no prefix

    [TestMethod]
    public void ToApiText_EveryPrefixedFunction_DropsThePrefix()
    {
        foreach ((string api, string stored) in s_section6118.Concat(s_msXlsx))
        {
            Assert.AreEqual(api + "(A1,B1)", FutureFunctionPrefixes.ToApiText(stored + "(A1,B1)"), stored);
        }
    }

    [TestMethod]
    public void ToApiText_PrefixesInAnyCase_AreDropped()
    {
        Assert.AreEqual("CONCAT(A1)", FutureFunctionPrefixes.ToApiText("_XLFN.CONCAT(A1)"));
        Assert.AreEqual("FILTER(A1:A3,B1:B3)", FutureFunctionPrefixes.ToApiText("_Xlfn._XLWS.FILTER(A1:A3,B1:B3)"));
        Assert.AreEqual("LET(x,1,x)", FutureFunctionPrefixes.ToApiText("_xlfn.LET(_XLPM.x,1,_xlPm.x)"));
    }

    [TestMethod]
    public void ToApiText_NothingToDrop_ReturnsTheSameInstance()
    {
        const string Text = "SUM(A1:A3)*2";
        Assert.AreSame(Text, FutureFunctionPrefixes.ToApiText(Text));
        const string Text2 = "A1+_xlfn";
        Assert.AreSame(Text2, FutureFunctionPrefixes.ToApiText(Text2));
    }

    [TestMethod]
    public void ToApiText_StringsAndSheetNames_AreNotTouched()
    {
        Assert.AreEqual("IF(A1,\"_xlfn.SUM(\",'_xlfn.x'!B2)", FutureFunctionPrefixes.ToApiText("IF(A1,\"_xlfn.SUM(\",'_xlfn.x'!B2)"));
        Assert.AreEqual("A1&\"_xlfn.\"&CONCAT(B1)", FutureFunctionPrefixes.ToApiText("A1&\"_xlfn.\"&_xlfn.CONCAT(B1)"));
    }

    [TestMethod]
    public void ToApiText_NestedCallsAndWhiteSpace_KeepEverythingElse()
    {
        Assert.AreEqual(
            "IFS( A1>1 , SUM(B1:B2) , TRUE , TEXTJOIN(\", \",TRUE,C1:C3) )",
            FutureFunctionPrefixes.ToApiText("_xlfn.IFS( A1>1 , SUM(B1:B2) , TRUE , _xlfn.TEXTJOIN(\", \",TRUE,C1:C3) )"));
    }

    [TestMethod]
    public void ToApiText_SpillAndImplicitIntersectionFunctions_KeepTheirPrefix()
    {
        Assert.AreEqual("SUM(_xlfn.ANCHORARRAY(A1))", FutureFunctionPrefixes.ToApiText("SUM(_xlfn.ANCHORARRAY(A1))"));
        Assert.AreEqual("_xlfn.SINGLE(A1:A3)+CONCAT(B1)", FutureFunctionPrefixes.ToApiText("_xlfn.SINGLE(A1:A3)+_xlfn.CONCAT(B1)"));
    }

    [TestMethod]
    public void ToApiText_NameWithPrefixButNoCall_KeepsItsFutureOrWorksheetPrefix()
    {
        // Only the parameters of LET are prefixed names; a defined name that is called _xlfn.Total belongs to the workbook.
        Assert.AreEqual("_xlfn.Total+x", FutureFunctionPrefixes.ToApiText("_xlfn.Total+_xlpm.x"));
    }

    [TestMethod]
    public void ToApiText_TextThatDoesNotTokenize_IsReturnedAsItIs()
    {
        const string Text = "_xlfn.CONCAT(\"unclosed";
        Assert.AreSame(Text, FutureFunctionPrefixes.ToApiText(Text));
    }

    // ------------------------------------------------------------------ the writer adds the prefix

    [TestMethod]
    public void ToStoredText_EveryFunctionOfTheStoredAsColumn_GetsItsPrefix()
    {
        foreach ((string api, string stored) in s_section6118.Concat(s_msXlsx))
        {
            Assert.AreEqual(stored + "(A1,B1)", FutureFunctionPrefixes.ToStoredText(api + "(A1,B1)"), api);
        }
    }

    [TestMethod]
    public void ToStoredText_FunctionsStoredAsNamed_AreNotChanged()
    {
        foreach (string name in s_unprefixed)
        {
            string text = name + "(A1,B1)";
            Assert.AreSame(text, FutureFunctionPrefixes.ToStoredText(text), name);
        }
    }

    [TestMethod]
    public void ToStoredText_TypedPrefixes_AreKeptOrCorrected()
    {
        // Already right, in any case: kept as typed.
        Assert.AreEqual("_xlfn.CONCAT(A1)", FutureFunctionPrefixes.ToStoredText("_xlfn.CONCAT(A1)"));
        Assert.AreEqual("_XLFN.concat(A1)", FutureFunctionPrefixes.ToStoredText("_XLFN.concat(A1)"));
        Assert.AreEqual("_xlfn._xlws.sort(A1:A5)", FutureFunctionPrefixes.ToStoredText("_xlfn._xlws.sort(A1:A5)"));

        // Wrong prefix: replaced by the one of the list.
        Assert.AreEqual("_xlfn._xlws.FILTER(A1:A3,B1:B3)", FutureFunctionPrefixes.ToStoredText("_xlfn.FILTER(A1:A3,B1:B3)"));
        Assert.AreEqual("_xlfn.SEQUENCE(3)", FutureFunctionPrefixes.ToStoredText("_xlfn._xlws.SEQUENCE(3)"));

        // Unknown functions keep what was typed, which the API does not show.
        Assert.AreEqual("_xlfn.FUTUREFN(A1)", FutureFunctionPrefixes.ToStoredText("_xlfn.FUTUREFN(A1)"));
        Assert.AreEqual("MYFN(A1)", FutureFunctionPrefixes.ToStoredText("MYFN(A1)"));
    }

    [TestMethod]
    public void ToStoredText_LowerCaseName_GetsThePrefixAndKeepsItsCase()
    {
        Assert.AreEqual("_xlfn.concat(A1)", FutureFunctionPrefixes.ToStoredText("concat(A1)"));
    }

    [TestMethod]
    public void ToStoredText_CallsInsideCallsAndAfterAWorkbookPrefix_AreAllPrefixed()
    {
        Assert.AreEqual(
            "SUM(_xlfn.IFS(A1>1,_xlfn.XLOOKUP(B1,C1:C2,D1:D2),TRUE,0))+_xlfn.CONCAT(\"CONCAT(\")",
            FutureFunctionPrefixes.ToStoredText("SUM(IFS(A1>1,XLOOKUP(B1,C1:C2,D1:D2),TRUE,0))+CONCAT(\"CONCAT(\")"));
        Assert.AreEqual("[1]!_xlfn.CONCAT(A1)", FutureFunctionPrefixes.ToStoredText("[1]!CONCAT(A1)"));
    }

    [TestMethod]
    public void ToStoredText_IsIdempotentAndInvertsToApiText()
    {
        string[] stored =
        [
            "_xlfn.CONCAT(A1,B1)&_xlfn._xlws.SORT(C1:C3)",
            "_xlfn.LET(_xlpm.x,A1*2,_xlpm.y,_xlpm.x+1,_xlpm.x*_xlpm.y)",
            "_xlfn.LET(_xlpm.a,1,_xlfn.LET(_xlpm.b,_xlpm.a,_xlpm.a+_xlpm.b))+SUM(A1)",
            "IF(A1,_xlfn.IFNA(B1,0),_xlfn.XMATCH(1,C1:C3))",
        ];
        foreach (string text in stored)
        {
            string api = FutureFunctionPrefixes.ToApiText(text);
            Assert.IsFalse(api.Contains("_xl", StringComparison.Ordinal), api);
            Assert.AreEqual(text, FutureFunctionPrefixes.ToStoredText(api), text);
            Assert.AreSame(text, FutureFunctionPrefixes.ToStoredText(text), text);
        }
    }

    // ------------------------------------------------------------------ LET parameters

    [TestMethod]
    public void ToStoredText_LetParameters_GetThePrefixInTheirScope()
    {
        Assert.AreEqual(
            "_xlfn.LET(_xlpm.x,1,_xlpm.y,_xlpm.x+1,_xlpm.x+_xlpm.y)",
            FutureFunctionPrefixes.ToStoredText("LET(x,1,y,x+1,x+y)"));
    }

    [TestMethod]
    public void ToStoredText_LetValue_DoesNotSeeItsOwnName()
    {
        // The x of the first value is the defined name x; the x of the calculation is the parameter.
        Assert.AreEqual("_xlfn.LET(_xlpm.x,x+1,_xlpm.x*2)", FutureFunctionPrefixes.ToStoredText("LET(x,x+1,x*2)"));
        Assert.AreEqual("_xlfn.LET(_xlpm.x,1,_xlpm.x,_xlpm.x+1,_xlpm.x)", FutureFunctionPrefixes.ToStoredText("LET(x,1,x,x+1,x)"));
    }

    [TestMethod]
    public void ToStoredText_LetNames_AreMatchedWithoutRegardToCase()
    {
        Assert.AreEqual("_xlfn.LET(_xlpm.Total,5,_xlpm.TOTAL+_xlpm.total)", FutureFunctionPrefixes.ToStoredText("LET(Total,5,TOTAL+total)"));
    }

    [TestMethod]
    public void ToStoredText_NestedLet_ScopesShadowAndEnd()
    {
        Assert.AreEqual(
            "_xlfn.LET(_xlpm.a,1,_xlfn.LET(_xlpm.b,_xlpm.a,_xlpm.a+_xlpm.b)+b)+a+b",
            FutureFunctionPrefixes.ToStoredText("LET(a,1,LET(b,a,a+b)+b)+a+b"));
        Assert.AreEqual(
            "_xlfn.LET(_xlpm.a,1,_xlfn.LET(_xlpm.a,_xlpm.a+1,_xlpm.a))",
            FutureFunctionPrefixes.ToStoredText("LET(a,1,LET(a,a+1,a))"));
    }

    [TestMethod]
    public void ToStoredText_LetInsideOtherCalls_ReachesTheParametersInDeepArguments()
    {
        Assert.AreEqual(
            "SUM(_xlfn.LET(_xlpm.v,A1:A3,_xlfn.XLOOKUP(2,_xlpm.v,(_xlpm.v))),-v)",
            FutureFunctionPrefixes.ToStoredText("SUM(LET(v,A1:A3,XLOOKUP(2,v,(v))),-v)"));
    }

    [TestMethod]
    public void ToStoredText_LetNamesInStringsAndSheetPrefixes_AreNotTouched()
    {
        Assert.AreEqual(
            "_xlfn.LET(_xlpm.x,\"x\",_xlpm.x&\"x\"&'x'!A1&Sheet1!x)",
            FutureFunctionPrefixes.ToStoredText("LET(x,\"x\",x&\"x\"&'x'!A1&Sheet1!x)"));
    }

    [TestMethod]
    public void ToStoredText_TypedParameterPrefixes_AreKept()
    {
        Assert.AreEqual("_xlfn.LET(_xlpm.x,1,_xlpm.x+1)", FutureFunctionPrefixes.ToStoredText("_xlfn.LET(_xlpm.x,1,_xlpm.x+1)"));
        Assert.AreEqual("_xlfn.LET(_xlpm.x,1,_xlpm.x+_xlpm.x)", FutureFunctionPrefixes.ToStoredText("LET(_xlpm.x,1,_xlpm.x+x)"));
    }

    [TestMethod]
    public void ToStoredText_LetWithoutParameters_OnlyGetsItsOwnPrefix()
    {
        // LET(1) is not a valid LET, but it is a valid formula text.
        Assert.AreEqual("_xlfn.LET(1)", FutureFunctionPrefixes.ToStoredText("LET(1)"));
    }

    [TestMethod]
    public void ToStoredText_LongChainBeforeALet_DoesNotOverflowTheStack()
    {
        string chain = string.Join("+", Enumerable.Repeat("A1", 2000));
        string text = chain + "+LET(x,1,x)";
        string expected = chain + "+_xlfn.LET(_xlpm.x,1,_xlpm.x)";
        Assert.AreEqual(expected, FutureFunctionPrefixes.ToStoredText(text));
    }

    [TestMethod]
    public void ToStoredText_TextThatDoesNotTokenizeOrParse_IsReturnedAsItIs()
    {
        const string Unclosed = "CONCAT(\"unclosed";
        Assert.AreSame(Unclosed, FutureFunctionPrefixes.ToStoredText(Unclosed));

        // Tokenizes, but a LET without its closing parenthesis does not parse: the function prefix is still added by token, the parameters are not.
        Assert.AreEqual("_xlfn.LET(x,1,x", FutureFunctionPrefixes.ToStoredText("LET(x,1,x"));
    }

    // ------------------------------------------------------------------ Cell.Formula and the writer

    [TestMethod]
    public void CellFormula_ShowsNoPrefixForTypedAndStoredText()
    {
        var book = new ChartWorkbook(ChartWorkbookOptions.Default);
        Worksheet sheet = book.AddWorksheet("Sheet1");
        sheet[0, 0].SetFormula("_xlfn.CONCAT(B1,C1)");
        sheet[1, 0].SetFormula("=_xlfn.LET(_xlpm.x,1,_xlpm.x+1)");
        sheet[2, 0].SetFormula("SUM(B1:B2)");

        Assert.AreEqual("CONCAT(B1,C1)", sheet[0, 0].Formula);
        Assert.AreEqual("LET(x,1,x+1)", sheet[1, 0].Formula);
        Assert.AreEqual("SUM(B1:B2)", sheet[2, 0].Formula);
        Assert.IsNull(sheet[3, 0].Formula);

        // The text that was typed stays as the stored text, so the offsets of its tree are those of the text.
        Assert.AreEqual("_xlfn.CONCAT(B1,C1)", RawFormula(sheet, 0, 0));
        Assert.IsTrue(sheet[0, 0].TryParseFormula(null, out FormulaExpression? tree));
        Assert.AreEqual("(call CONCAT B1 C1)", tree.ToString().Replace("_xlfn.", string.Empty, StringComparison.Ordinal));
        Assert.AreEqual(0, tree.Start);
        Assert.AreEqual("_xlfn.CONCAT(B1,C1)".Length, tree.Length);
    }

    [TestMethod]
    public void NewWorkbook_Write_AddsThePrefixesWhetherOrNotTheyWereTyped()
    {
        using var harness = new Harness();
        ChartWorkbook book = NewWorkbookTemplate.Create(ChartWorkbookOptions.Default, DateSystem.Excel1900);
        Worksheet sheet = book.Worksheets[0];
        sheet[0, 0].SetFormula("CONCAT(B1,C1)");
        sheet[1, 0].SetFormula("_xlfn.CONCAT(B1,C1)");
        sheet[2, 0].SetFormula("FILTER(B1:B3,C1:C3>1)");
        sheet[3, 0].SetFormula("LET(x,B1,y,x*2,x+y)");
        sheet[4, 0].SetFormula("SUM(B1:B3)");

        string xml = Sheet1Xml(harness.WriteNew(book));

        StringAssert.Contains(xml, "<c r=\"A1\"><f>_xlfn.CONCAT(B1,C1)</f></c>");
        StringAssert.Contains(xml, "<c r=\"A2\"><f>_xlfn.CONCAT(B1,C1)</f></c>");
        StringAssert.Contains(xml, "<f>_xlfn._xlws.FILTER(B1:B3,C1:C3&gt;1)</f>");
        StringAssert.Contains(xml, "<f>_xlfn.LET(_xlpm.x,B1,_xlpm.y,_xlpm.x*2,_xlpm.x+_xlpm.y)</f>");
        StringAssert.Contains(xml, "<f>SUM(B1:B3)</f>");
    }

    [TestMethod]
    public void NewWorkbook_RoundTrip_ReadsTheFormulasWithoutPrefixes()
    {
        using var harness = new Harness();
        ChartWorkbook book = NewWorkbookTemplate.Create(ChartWorkbookOptions.Default, DateSystem.Excel1900);
        Worksheet sheet = book.Worksheets[0];
        string[] typed = ["CONCAT(B1,C1)", "LET(x,B1,y,x*2,x+y)", "SORT(B1:B3,1,-1)", "IFNA(B1,0)"];
        for (int i = 0; i < typed.Length; i++)
        {
            sheet[i, 0].SetFormula(typed[i]);
        }

        ChartWorkbook back = harness.Read(harness.WriteNew(book));
        Worksheet backSheet = back.Worksheets[0];

        for (int i = 0; i < typed.Length; i++)
        {
            Assert.AreEqual(typed[i], backSheet[i, 0].Formula, typed[i]);
            Assert.AreEqual(FutureFunctionPrefixes.ToStoredText(typed[i]), RawFormula(backSheet, i, 0), typed[i]);
        }

        Assert.AreEqual("_xlfn.CONCAT(B1,C1)", RawFormula(backSheet, 0, 0));
        Assert.AreEqual("_xlfn.LET(_xlpm.x,B1,_xlpm.y,_xlpm.x*2,_xlpm.x+_xlpm.y)", RawFormula(backSheet, 1, 0));
        Assert.AreEqual("_xlfn._xlws.SORT(B1:B3,1,-1)", RawFormula(backSheet, 2, 0));
    }

    [TestMethod]
    public void EditedWorkbook_Write_AddsThePrefixOfAnEditedCellAndKeepsTheOthers()
    {
        using var harness = new Harness();
        ChartWorkbook book = NewWorkbookTemplate.Create(ChartWorkbookOptions.Default, DateSystem.Excel1900);
        book.Worksheets[0][0, 0].SetFormula("_xlfn.CONCAT(B1,C1)");
        book.Worksheets[0][1, 0].SetFormula("_xlfn.XLOOKUP(1,B1:B3,C1:C3)");

        ChartWorkbook loaded = harness.Read(harness.WriteNew(book));
        loaded.Worksheets[0][2, 0].SetFormula("TEXTJOIN(\",\",TRUE,B1:B3)");
        loaded.Worksheets[0][1, 0].SetFormula("XLOOKUP(2,B1:B3,C1:C3)");
        string xml = Sheet1Xml(harness.Write(loaded));

        StringAssert.Contains(xml, "<f>_xlfn.CONCAT(B1,C1)</f>");
        StringAssert.Contains(xml, "<f>_xlfn.XLOOKUP(2,B1:B3,C1:C3)</f>");
        StringAssert.Contains(xml, "<f>_xlfn.TEXTJOIN(\",\",TRUE,B1:B3)</f>");
        Assert.IsFalse(xml.Contains("_xlfn._xlfn.", StringComparison.Ordinal));
    }
}
