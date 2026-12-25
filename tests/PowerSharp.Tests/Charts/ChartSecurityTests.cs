// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Spreadsheet;
using PowerSharp.Tests.Charts.Data;
using PowerSharp.Tests.Formats.Pptx.Charts;
using PowerSharp.Tests.Spreadsheet.Package;

namespace PowerSharp.Tests.Charts;

/// <summary>What chart and workbook processing does with hostile input (spec 16 section 8.3, FR-CHM-902 to FR-CHM-906).</summary>
[TestClass]
public sealed class ChartSecurityTests
{
    private static string Space(string doctype, string body)
    {
        return "<?xml version=\"1.0\"?>" + doctype + "<c:chartSpace xmlns:c=\"" + ChartDeck.C + "\"><c:chart><c:plotArea>" + body + "</c:plotArea></c:chart></c:chartSpace>";
    }

    [TestMethod]
    [DataRow("<!DOCTYPE c [<!ENTITY x SYSTEM \"file:///c:/windows/win.ini\">]>", "&x;")]
    [DataRow("<!DOCTYPE c [<!ENTITY a \"aaaaaaaaaa\"><!ENTITY b \"&a;&a;&a;&a;&a;&a;&a;&a;\">]>", "&b;")]
    public void ADocumentTypeIsRefusedAndTheDeckStillLoads(string doctype, string body)
    {
        Chart chart = new ChartDeck { Xml = Space(doctype, body) }.LoadChart();
        Assert.IsFalse(chart.IsReadable);
    }

    [TestMethod]
    public void DeepNestingIsNotRead()
    {
        string body = string.Concat(Enumerable.Repeat("<c:barChart>", 5000)) + string.Concat(Enumerable.Repeat("</c:barChart>", 5000));
        ChartDeck deck = new() { Xml = Space(string.Empty, body) };
        Assert.ThrowsExactly<Primitives.Diagnostics.ResourceLimitExceededException>(() => deck.LoadChart());
    }

    [TestMethod]
    [DataRow("WEBSERVICE(\"http://example.invalid/\")")]
    [DataRow("CALL(\"Kernel32\",\"Beep\",\"JJJ\",1,1)")]
    public void AFunctionThatWouldReachOutsideGivesAName(string formula)
    {
        Chart chart = DataCharts.Small();
        ChartWorkbook workbook = chart.Data.GetWorkbook();
        workbook.Worksheets[0][0, 4].SetFormula(formula);
        _ = workbook.Recalculate();
        Assert.AreEqual(CellError.Name, workbook.Worksheets[0][0, 4].Value.Error);
    }

    [TestMethod]
    public void AMacroProjectStaysByteForByte()
    {
        Chart chart = DataCharts.Small();
        chart.Data.ReplaceWorkbook(new MemoryStream(WorkbookTestPackages.Package(WorkbookTestPackages.XlsmMain, withVba: true)), refreshCaches: false);
        using var deck = new ZipArchive(new MemoryStream(ChartDeck.Save(chart.Presentation!)));
        ZipArchiveEntry embedded = deck.Entries.Single(static entry => entry.FullName.StartsWith("ppt/embeddings/", StringComparison.Ordinal));
        using var workbook = new MemoryStream();
        using (Stream stream = embedded.Open())
        {
            stream.CopyTo(workbook);
        }

        using var inner = new ZipArchive(workbook);
        using var project = new MemoryStream();
        using (Stream stream = inner.GetEntry("xl/vbaProject.bin")!.Open())
        {
            stream.CopyTo(project);
        }

        CollectionAssert.AreEqual(new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 }, project.ToArray());
    }
}
