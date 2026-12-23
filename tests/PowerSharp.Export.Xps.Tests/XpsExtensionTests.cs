// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Testing;

namespace PowerSharp.Export.Xps.Tests;

/// <summary>T28.10.02: the extension of the path against the variant.</summary>
[TestClass]
public sealed class XpsExtensionTests
{
    [TestMethod]
    [Requirement("FR-XPS-102")]
    [DataRow("deck.xps", null, XpsVariant.MsXps, false)]
    [DataRow("deck.oxps", null, XpsVariant.OpenXps, false)]
    [DataRow("deck.bin", XpsVariant.OpenXps, XpsVariant.OpenXps, false)]
    [DataRow("deck.oxps", XpsVariant.MsXps, XpsVariant.MsXps, true)]
    [DataRow("deck.XPS", XpsVariant.OpenXps, XpsVariant.OpenXps, true)]
    public void SaveAsXps_Path_ReportsAMismatchWithAnExplicitVariant(string name, XpsVariant? variant, XpsVariant written, bool mismatch)
    {
        using Presentation presentation = XpsTestPackage.Deck(1);
        using var folder = new TempFolder();
        XpsExportOptions options = variant is { } chosen ? new XpsExportOptions { Variant = chosen, Thumbnail = null } : new XpsExportOptions { Thumbnail = null };

        XpsExportResult result = presentation.SaveAsXps(Path.Combine(folder.Path, name), options);

        Assert.AreEqual(written, result.Variant);
        Assert.AreEqual(mismatch, result.Summary.Diagnostics.Any(static diagnostic => diagnostic.Code.ToString() == "PS2806"));
    }
}
