// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.Export.Pdf.Tests.Fonts;
using System.Text;
using PowerSharp.Export.Xps.Fonts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Export;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Xps.Tests;

/// <summary>Text, thumbnail and embedding permissions of an export (T28.06.01, T28.07.03, T28.09.04).</summary>
[TestClass]
public sealed class XpsContentExportTests
{
    [TestMethod]
    public void SaveAsXps_WritesTextAsGlyphsOfAnEmbeddedFontAndAThumbnail()
    {
        using Presentation presentation = XpsTestPackage.Deck(1);
        _ = presentation.Slides[0].Shapes.Shapes.AddTextBox(
            new Rect2D(Length.FromPoints(10), Length.FromPoints(100), Length.FromPoints(300), Length.FromPoints(60)),
            "Hello");
        using var output = new MemoryStream();

        XpsExportResult result = presentation.SaveAsXps(output);

        Assert.AreEqual(1, XpsTestPackage.Check(output.ToArray()));
        Dictionary<string, byte[]> parts = XpsTestPackage.Read(output.ToArray());
        string page = Encoding.UTF8.GetString(parts["Documents/1/Pages/1.fpage"]);
        StringAssert.Contains(page, "UnicodeString=\"Hello\"");
        Assert.IsFalse(page.Contains("\"~", StringComparison.Ordinal));
        Assert.AreEqual(1, result.Statistics.FontsEmbedded);
        Assert.AreEqual(1, parts.Keys.Count(k => k.EndsWith(".odttf", StringComparison.Ordinal)));
        byte[] thumbnail = parts["Metadata/thumbnail.png"];
        int width = BinaryPrimitives.ReadInt32BigEndian(thumbnail.AsSpan(16));
        int height = BinaryPrimitives.ReadInt32BigEndian(thumbnail.AsSpan(20));
        Assert.AreEqual(256, Math.Max(width, height));
    }

    [TestMethod]
    [DataRow(0, false)]
    [DataRow(2, true)]
    [DataRow(4, false)]
    [DataRow(8, false)]
    [DataRow(0x0200, true)]
    public void Policy_RefusesRestrictedAndBitmapOnlyFaces(int fsType, bool restricted)
    {
        FontFace face = FontFace.Load(SyntheticTrueTypeFont.Build(fsType: fsType), new FontLoadOptions())[0];
        var policy = new XpsEmbeddingPolicy(RestrictedFontHandling.Error, new DiagnosticsReporter(new CollectingDiagnosticsSink()));

        Assert.AreEqual(restricted, policy.IsRestricted(face));
    }

    [TestMethod]
    public void Policy_FailsWithPs2803WhenAsked()
    {
        FontFace face = FontFace.Load(SyntheticTrueTypeFont.Build(fsType: 2), new FontLoadOptions())[0];
        var policy = new XpsEmbeddingPolicy(RestrictedFontHandling.Error, new DiagnosticsReporter(new CollectingDiagnosticsSink()));

        XpsExportException exception = Assert.ThrowsExactly<XpsExportException>(() => policy.Refuse(face));

        Assert.AreEqual("PS2803", exception.Code.ToString());
    }
}
