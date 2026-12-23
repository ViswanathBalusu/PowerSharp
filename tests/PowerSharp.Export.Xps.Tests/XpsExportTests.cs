// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Xps.Tests;

/// <summary>The XPS entry points (T28.02.02, IR-XPS-001, IR-XPS-004, FR-XPS-002, FR-XPS-003).</summary>
[TestClass]
public sealed class XpsExportTests
{
    private const string OpenXpsNamespace = "http://schemas.openxps.org/oxps/v1.0";
    private const string MsXpsNamespace = "http://schemas.microsoft.com/xps/2005/06";

    [TestMethod]
    public void SaveAsXps_WritesAPackageWithOnePagePerSlideAndLeavesTheDeck()
    {
        using Presentation presentation = XpsTestPackage.Deck(3);
        presentation.Properties.Core.Title = "Deck";
        long version = presentation.Version;
        using var output = new MemoryStream();

        XpsExportResult result = presentation.SaveAsXps(output);

        byte[] bytes = output.ToArray();
        Assert.AreEqual(3, XpsTestPackage.Check(bytes));
        Assert.AreEqual((3, (long)bytes.Length, "xps", XpsVariant.MsXps), (result.Summary.PageCount, result.Summary.BytesWritten, result.Summary.Format, result.Variant));
        Assert.IsTrue(XpsTestPackage.Read(bytes).ContainsKey("docProps/core.xml"));
        // The outline is on by default and is written.
        Assert.IsTrue(XpsTestPackage.Read(bytes).ContainsKey("Documents/1/Structure/DocStructure.struct"));
        Assert.AreEqual(0, result.Summary.Diagnostics.Count(d => d.Code.ToString() == "PS2811"));
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    [DataRow("deck.xps", null, MsXpsNamespace, false)]
    [DataRow("deck.OXPS", null, OpenXpsNamespace, false)]
    [DataRow("deck.oxps", XpsVariant.MsXps, MsXpsNamespace, true)]
    [DataRow("deck.xps", XpsVariant.OpenXps, OpenXpsNamespace, true)]
    public void SaveAsXps_Path_SelectsTheVariant(string name, XpsVariant? variant, string ns, bool warns)
    {
        using Presentation presentation = XpsTestPackage.Deck(1);
        using var folder = new TempFolder();
        string path = Path.Combine(folder.Path, name);
        var options = new XpsExportOptions { DocumentOutline = false, Thumbnail = null };
        if (variant is { } chosen)
        {
            options = options with { Variant = chosen };
        }

        XpsExportResult result = presentation.SaveAsXps(path, options);

        string page = Encoding.UTF8.GetString(XpsTestPackage.Read(File.ReadAllBytes(path))["Documents/1/Pages/1.fpage"]);
        Assert.IsTrue(page.Contains(ns, StringComparison.Ordinal));
        Assert.AreEqual(warns ? "PS2806" : string.Empty, string.Join(",", result.Summary.Diagnostics.Select(d => d.Code.ToString())));
    }

    [TestMethod]
    public void SaveAsXps_Path_FailureLeavesNoFile()
    {
        using Presentation presentation = XpsTestPackage.Deck(2);
        using var folder = new TempFolder();
        var options = new XpsExportOptions { Runtime = new XpsExportOptions().Runtime with { Progress = new Failing() } };

        _ = Assert.ThrowsExactly<NotSupportedException>(() => presentation.SaveAsXps(Path.Combine(folder.Path, "deck.xps"), options));

        Assert.AreEqual(0, Directory.GetFileSystemEntries(folder.Path).Length);
    }

    [TestMethod]
    public async Task SaveAsXpsAsync_WritesTheBytesOfTheSynchronousExport()
    {
        using Presentation presentation = XpsTestPackage.Deck(2);
        using var one = new MemoryStream();
        using var two = new MemoryStream();
        using var three = new MemoryStream();
        var exporter = new XpsPageExporter();

        _ = presentation.SaveAsXps(one);
        _ = await presentation.SaveAsXpsAsync(two);
        await exporter.ExportAsync(presentation, three, CancellationToken.None);

        Assert.AreEqual("xps", ((IPageExporter)exporter).Format);
        CollectionAssert.AreEqual(one.ToArray(), two.ToArray());
        CollectionAssert.AreEqual(one.ToArray(), three.ToArray());
    }

    private sealed class Failing : IProgress<ExportProgress>
    {
        public void Report(ExportProgress value)
        {
            throw new NotSupportedException("The export fails part way.");
        }
    }
}
