// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Xps.Tests;

/// <summary>The text, font and thumbnail of an exported deck (T28.06.01).</summary>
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
}
