// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Conversion.Export;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Export;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PDF-487")]
public sealed class ExportFormatCatalogTests
{
    [TestMethod]
    [DataRow("pdf", "application/pdf", "pdf-export-request")]
    [DataRow("xps", "application/vnd.ms-xpsdocument application/oxps", "xps-export-request")]
    [DataRow("svg", "image/svg+xml", "svg-export-request")]
    [DataRow("emf", "image/emf", "emf-export-request")]
    [DataRow("png", "image/png", "raster-options")]
    [DataRow("jpeg", "image/jpeg", "raster-options")]
    [DataRow("tiff", "image/tiff", "tiff-options")]
    [DataRow("gif", "image/gif", "gif-export-request")]
    [DataRow("html", "text/html", "html-export-request")]
    [DataRow("html5", "text/html", "html5-export-request")]
    [DataRow("markdown", "text/markdown text/markdown;variant=CommonMark text/markdown;variant=GFM text/markdown;variant=Original text/markdown;variant=MultiMarkdown text/markdown;variant=Extra text/markdown;variant=pandoc", "markdown-export-request")]
    [DataRow("xaml", "application/xaml+xml", "xaml-export-request")]
    [DataRow("frames", "application/zip application/json image/png", "frames-export-request")]
    public void Format_HasItsMediaTypesAndItsSchema(string format, string mediaTypes, string schema)
    {
        JsonElement entry = Entry(format);
        CollectionAssert.AreEqual(mediaTypes.Split(' '), entry.GetProperty("mediaTypes").EnumerateArray().Select(static item => item.GetString()).ToArray());
        Assert.AreEqual(mediaTypes.Split(' ')[0], entry.GetProperty("mediaType").GetString());
        Assert.AreEqual("https://schemas.powersharp.dev/agent/" + schema + "/1.0/" + schema + ".schema.json", entry.GetProperty("optionsSchema").GetString());
    }

    [TestMethod]
    public void Pdf_HasItsLayoutsAndItsProfiles()
    {
        JsonElement pdf = Entry("pdf");
        CollectionAssert.AreEqual((string[])["slides", "notes", "handout"], pdf.GetProperty("layouts").EnumerateArray().Select(static item => item.GetString()).ToArray());
        string?[] tokens = [.. pdf.GetProperty("compliance").EnumerateArray().Select(static item => item.GetString())];
        foreach (string token in new[] { "pdf-1.7", "pdf-2.0", "pdfa-2b", "pdfa-4", "pdfua-1" })
        {
            CollectionAssert.Contains(tokens, token);
        }

        Assert.AreEqual("pdf-1.7", pdf.GetProperty("defaults").GetProperty("compliance").GetString());
        Assert.AreEqual(0, Entry("svg").GetProperty("compliance").GetArrayLength());
        Assert.AreEqual("xps", Entry("xps").GetProperty("defaults").GetProperty("variant").GetString());
    }

    private static JsonElement Entry(string format)
    {
        return ExportFormatCatalog.Describe().GetProperty("formats").EnumerateArray().Single(item => item.GetProperty("format").ValueEquals(format));
    }
}
