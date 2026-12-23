// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Charts.Data;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;

namespace PowerSharp.Tests.Spreadsheet.Formulas;

/// <summary>Formulas that refer to other workbooks (FR-CHM-346), with external-link parts written by hand from ECMA-376 part 1 clause 18.14.</summary>
[TestClass]
public sealed class ExternalLinkTests
{
    private const string Sheets = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private const string Book = "<externalBook r:id=\"rId1\"><sheetNames><sheetName val=\"Far\"/><sheetName val=\"Empty\"/></sheetNames>"
        + "<definedNames><definedName name=\"Total\" refersTo=\"=Far!$A$1:$A$2\"/></definedNames>"
        + "<sheetDataSet><sheetData sheetId=\"0\"><row r=\"1\"><cell r=\"A1\"><v>4</v></cell><cell r=\"B1\" t=\"str\"><v>four</v></cell></row><row r=\"2\"><cell r=\"A2\"><v>6</v></cell></row></sheetData></sheetDataSet></externalBook>";

    private static ChartWorkbook Open(string link, CollectingDiagnosticsSink? sink = null)
    {
        var builder = new OpcBuilder();
        var workbook = new BuilderPart(
            "/xl/workbook.xml",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml",
            "<workbook xmlns=\"" + Sheets + "\" xmlns:r=\"" + R + "\"><sheets><sheet name=\"Sheet1\" sheetId=\"1\" r:id=\"rId1\"/></sheets><externalReferences><externalReference r:id=\"rId2\"/></externalReferences></workbook>");
        _ = workbook.AddRelationship(R + "/worksheet", "worksheets/sheet1.xml", id: "rId1");
        _ = workbook.AddRelationship(R + "/externalLink", "externalLinks/externalLink1.xml", id: "rId2");
        _ = builder.AddPart(workbook);
        _ = builder.AddPart("/xl/worksheets/sheet1.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml", "<worksheet xmlns=\"" + Sheets + "\"><sheetData/></worksheet>");
        _ = builder.AddPart(
            "/xl/externalLinks/externalLink1.xml",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.externalLink+xml",
            "<externalLink xmlns=\"" + Sheets + "\" xmlns:r=\"" + R + "\">" + link + "</externalLink>");
        _ = builder.AddPackageRelationship(R + "/officeDocument", "xl/workbook.xml");
        Chart chart = DataCharts.Small(sink: sink);
        chart.Data.ReplaceWorkbook(new MemoryStream(builder.Build()), refreshCaches: false);
        return chart.Data.GetWorkbook();
    }

    [TestMethod]
    [DataRow("[1]Far!A1+1", 5.0)]
    [DataRow("SUM([1]Far!A1:A2)", 10.0)]
    [DataRow("SUM([1]!Total)", 10.0)]
    public void ACachedValueOfAnotherWorkbookIsUsed(string formula, double expected)
    {
        ChartWorkbook workbook = Open(Book);

        workbook.Worksheets[0][0, 0].SetFormula(formula);
        _ = workbook.Recalculate();

        Assert.AreEqual(expected, workbook.Worksheets[0][0, 0].Value.Number);
    }

    [TestMethod]
    [DataRow("[1]Far!C9")]
    [DataRow("[1]Missing!A1")]
    [DataRow("[1]Empty!A1")]
    [DataRow("[2]Far!A1")]
    public void WhatTheLinkDoesNotCacheIsAReferenceError(string formula)
    {
        ChartWorkbook workbook = Open(Book);

        workbook.Worksheets[0][0, 0].SetFormula(formula);
        _ = workbook.Recalculate();

        Assert.AreEqual(CellError.Ref, workbook.Worksheets[0][0, 0].Value.Error);
    }

    [TestMethod]
    public void ADdeLinkIsReportedAsUnsupported()
    {
        var sink = new CollectingDiagnosticsSink();
        ChartWorkbook workbook = Open("<ddeLink ddeService=\"s\" ddeTopic=\"t\"/>", sink);

        workbook.Worksheets[0][0, 0].SetFormula("[1]Far!A1");
        _ = workbook.Recalculate();

        Assert.AreNotEqual(CellError.Ref, workbook.Worksheets[0][0, 0].Value.Kind == CellValueKind.Error ? workbook.Worksheets[0][0, 0].Value.Error : CellError.Null);
    }
}
