// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Tools;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>Tests of the extension report (T21.17.03, TR-PPTX-008); tools/ExtensionScan/ExtensionScanner.cs is compiled into this project.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-PPTX-008")]
public sealed class ExtensionScannerTests
{
    // An extension whose row has a reader (the creation ID of a slide), one whose row has none (that of p:cNvPr), one that nobody knows, and the URI of the second one under another element,
    // in lower case.
    private const string SlideId = "{BB962C8B-B14F-4D97-AF65-F5344CB8AC3E}";
    private const string CreationId = "{FF2B5EF4-FFF2-40B4-BE49-F238E27FC236}";
    private const string Unknown = "{00000000-1111-2222-3333-444444444444}";

    [TestMethod]
    [DataRow(MinimalPptxVariant.Transitional)]
    [DataRow(MinimalPptxVariant.Strict)]
    public void Report_HasEveryExtensionWithItsParentAndItsRow(MinimalPptxVariant variant)
    {
        var scanner = new ExtensionScanner();
        using var package = new MemoryStream(Deck(variant));
        scanner.Scan("first", package);
        package.Position = 0;
        scanner.Scan("second", package);

        string[] rows = Rows(scanner.ToMarkdown(3));

        CollectionAssert.AreEqual(
            new[]
            {
                $"| `a:bodyPr` | `{CreationId}` | `a16:creationId` | other parent | 2 | 2 | first |",
                $"| `p:cNvPr` | `{Unknown}` | nothing | unknown | 2 | 2 | first |",
                $"| `p:cNvPr` | `{CreationId}` | `a16:creationId` | listed | 2 | 2 | first |",
                $"| `p:cSld` | `{SlideId}` | `p14:creationId` | mapped | 2 | 2 | first |",
            }.Order(StringComparer.Ordinal).ToArray(),
            rows.Order(StringComparer.Ordinal).ToArray());
        StringAssert.Contains(scanner.ToMarkdown(3), "2 files read, 3 files of the corpus not in the cache. 4 pairs of parent and URI: 1 mapped, 1 listed, 1 other parent, 1 unknown.", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Run_WithAnInput_WritesTheReport_AndNamesWhatItCannotRead()
    {
        string folder = Directory.CreateTempSubdirectory("powersharp-extensionscan-").FullName;
        try
        {
            string deck = Path.Combine(folder, "deck.pptx");
            string broken = Path.Combine(folder, "broken.pptx");
            string report = Path.Combine(folder, "out", "report.md");
            File.WriteAllBytes(deck, Deck(MinimalPptxVariant.Transitional));
            File.WriteAllText(broken, "no package");
            using var output = new StringWriter();
            using var error = new StringWriter();

            Assert.AreEqual(0, ExtensionScanner.Run(["--input", deck, "--output", report], output, error), error.ToString());
            Assert.HasCount(4, Rows(File.ReadAllText(report)));
            Assert.AreEqual(1, ExtensionScanner.Run(["--input", deck, "--input", broken], output, error));
            Assert.HasCount(4, Rows(output.ToString()));
            StringAssert.Contains(error.ToString(), "broken.pptx: InvalidDataException", StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [TestMethod]
    public void Run_WithWrongArguments_IsAUsageError()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();

        Assert.AreEqual(2, ExtensionScanner.Run(["--input"], output, error));
        Assert.AreEqual(2, ExtensionScanner.Run(["--bogus", "x"], output, error));
        Assert.AreEqual(2, ExtensionScanner.Run(["--root", Path.GetPathRoot(Path.GetTempPath())!], output, error));
        StringAssert.Contains(error.ToString(), "Usage: dotnet run tools/ExtensionScan/ExtensionScan.cs", StringComparison.Ordinal);
    }

    private static string[] Rows(string report)
    {
        return [.. report.Split('\n').Where(static line => line.StartsWith("| `", StringComparison.Ordinal))];
    }

    private static byte[] Deck(MinimalPptxVariant variant)
    {
        string shape = $"<p:sp xmlns:p='{MinimalPptx.GetPresentationMlNamespace(variant)}' xmlns:a='{MinimalPptx.GetDrawingMlNamespace(variant)}'><p:nvSpPr><p:cNvPr id='7' name='s'><a:extLst>"
            + $"<a:ext uri='{CreationId}'><a16:creationId xmlns:a16='http://schemas.microsoft.com/office/drawing/2014/main' id='{Unknown}'/></a:ext><a:ext uri='{Unknown}'/></a:extLst></p:cNvPr>"
            + $"<a:bodyPr><a:extLst><a:ext uri='{CreationId.ToLowerInvariant()}'><a16:creationId xmlns:a16='http://schemas.microsoft.com/office/drawing/2014/main'/></a:ext></a:extLst></a:bodyPr></p:nvSpPr></p:sp>";
        string list = $"<p:extLst xmlns:p='{MinimalPptx.GetPresentationMlNamespace(variant)}'><p:ext uri='{SlideId}'><p14:creationId xmlns:p14='http://schemas.microsoft.com/office/powerpoint/2010/main' val='1'/></p:ext></p:extLst>";
        string slide = MinimalPptx.GetPartXml(variant, MinimalPptx.SlidePartName);
        using var output = new MemoryStream();
        output.Write(MinimalPptx.Build(variant));
        using (var zip = new System.IO.Compression.ZipArchive(output, System.IO.Compression.ZipArchiveMode.Update, leaveOpen: true))
        {
            zip.GetEntry(MinimalPptx.SlidePartName[1..])!.Delete();
            using var writer = new StreamWriter(zip.CreateEntry(MinimalPptx.SlidePartName[1..]).Open());
            writer.Write(slide.Replace("</p:spTree>", shape + "</p:spTree>" + list, StringComparison.Ordinal));
        }

        return output.ToArray();
    }
}
