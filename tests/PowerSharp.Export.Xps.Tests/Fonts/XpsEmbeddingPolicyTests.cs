// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text;
using PowerSharp.Export.Xps.Fonts;
using PowerSharp.Graphics.Building;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Xps.Tests.Fonts;

/// <summary>Embedding permissions (T28.07.03, FR-XPS-070, FR-XPS-071).</summary>
[TestClass]
public sealed class XpsEmbeddingPolicyTests
{
    [TestMethod]
    [DataRow(0x0000, false)]
    [DataRow(0x0002, true)]
    [DataRow(0x0004, false)]
    [DataRow(0x0008, false)]
    [DataRow(0x0100, false)]
    [DataRow(0x0200, true)]
    public void Policy_RefusesRestrictedAndBitmapOnlyFaces(int fsType, bool restricted)
    {
        var policy = new XpsEmbeddingPolicy(RestrictedFontHandling.Error, new DiagnosticsReporter(new CollectingDiagnosticsSink()));

        Assert.AreEqual(restricted, policy.IsRestricted(XpsTestExport.Face(fsType)));
    }

    // T30.24.02: without a package a font for preview and print would be a plain file.
    [TestMethod]
    [DataRow(0x0000, false)]
    [DataRow(0x0002, true)]
    [DataRow(0x0004, true)]
    [DataRow(0x0008, false)]
    [DataRow(0x000C, false)]
    [DataRow(0x0200, true)]
    public void PolicyOutsideOfAPackage_RefusesPreviewAndPrintToo(int fsType, bool restricted)
    {
        var policy = new XpsEmbeddingPolicy(RestrictedFontHandling.Outline, new DiagnosticsReporter(new CollectingDiagnosticsSink()), isPackage: false);

        Assert.AreEqual(restricted, policy.IsRestricted(XpsTestExport.Face(fsType)));
    }

    [TestMethod]
    [DataRow(0x0004, true)]
    [DataRow(0x0008, false)]
    public void PreviewAndPrintFont_HasTheRestrictedFontRelationship(int fsType, bool expected)
    {
        XpsExported result = Export(fsType, RestrictedFontHandling.Outline);

        bool related = result.Parts
            .Where(p => p.Key.EndsWith("FixedDocument.fdoc.rels", StringComparison.Ordinal))
            .Any(p => Encoding.UTF8.GetString(p.Value).Contains("restricted-font", StringComparison.Ordinal));
        Assert.AreEqual(expected, related);
        Assert.AreEqual(1, result.Parts.Keys.Count(k => k.EndsWith(".odttf", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void RestrictedFont_IsOutlinedAndItsTextStaysExtractable()
    {
        XpsExported result = Export(0x0002, RestrictedFontHandling.Outline);

        // The only face of the page is restricted, so no fallback font can carry the text.
        Assert.AreEqual(1, result.All("Path").Length);
        Assert.AreEqual(0, result.Result.Statistics.FontsEmbedded);
        Assert.AreEqual(1, result.Result.Statistics.FontsOutlined);
    }

    [TestMethod]
    public void RestrictedFont_BesideAnEmbeddableOne_KeepsItsTextInTheFallbackFont()
    {
        XpsExported result = XpsTestExport.Run((builder, _) =>
        {
            XpsTestExport.Draw(builder, XpsTestExport.Run("D", [4u], [11f], y: 300f));
            XpsTestExport.Draw(builder, XpsTestExport.Run("AB", [1u, 2u], [12f, 12f], face: XpsTestExport.Face(0x0002)));
        });

        Assert.AreEqual(1, result.All("Glyphs").Count(g => (string?)g.Attribute("UnicodeString") == "AB" && (string?)g.Attribute("Fill") == "#00000000"));
        Assert.AreEqual(1, result.All("Path").Length);
    }

    [TestMethod]
    public void RestrictedFont_AsRaster_IsAnIsland()
    {
        XpsExported result = Export(0x0002, RestrictedFontHandling.Raster);

        Assert.AreEqual(1, result.Result.Statistics.RasterIslands);
        Assert.AreEqual(0, result.Result.Statistics.FontsEmbedded);
    }

    [TestMethod]
    public void RestrictedFont_AsError_FailsWithPs2803()
    {
        XpsExportException exception = Assert.ThrowsExactly<XpsExportException>(() => Export(0x0002, RestrictedFontHandling.Error));

        Assert.AreEqual("PS2803", exception.Code.ToString());
    }

    private static XpsExported Export(int fsType, RestrictedFontHandling handling)
    {
        return XpsTestExport.Run(
            (builder, _) => XpsTestExport.Draw(builder, XpsTestExport.Run("AB", [1u, 2u], [12f, 12f], face: XpsTestExport.Face(fsType))),
            new XpsExportOptions { Thumbnail = null, Fonts = new XpsFontOptions { Restricted = handling } });
    }
}
