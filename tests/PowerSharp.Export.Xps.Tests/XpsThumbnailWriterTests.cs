// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace PowerSharp.Export.Xps.Tests;

/// <summary>The package thumbnail (T28.09.04, FR-XPS-094).</summary>
[TestClass]
public sealed class XpsThumbnailWriterTests
{
    [TestMethod]
    [DataRow(256)]
    [DataRow(100)]
    public void Thumbnail_IsAPngOfTheConfiguredLongEdgeWithItsRelationship(int edge)
    {
        Parts(new XpsThumbnailOptions(edge), out Dictionary<string, byte[]> parts);

        byte[] png = parts["Metadata/thumbnail.png"];
        Assert.AreEqual(edge, Math.Max(BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)), BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20))));
        string relationships = Encoding.UTF8.GetString(parts["_rels/.rels"]);
        StringAssert.Contains(relationships, "relationships/metadata/thumbnail");
        StringAssert.Contains(relationships, "/Metadata/thumbnail.png");
    }

    [TestMethod]
    public void Thumbnail_AsJpeg_IsAJpegPart()
    {
        Parts(new XpsThumbnailOptions(128, ThumbnailFormat.Jpeg), out Dictionary<string, byte[]> parts);

        byte[] jpeg = parts.Single(p => p.Key.StartsWith("Metadata/thumbnail.", StringComparison.Ordinal)).Value;
        Assert.AreEqual((0xFF, 0xD8), ((int)jpeg[0], (int)jpeg[1]));
    }

    [TestMethod]
    public void Thumbnail_Off_WritesNoPart()
    {
        Parts(options: null, out Dictionary<string, byte[]> parts);

        Assert.IsFalse(parts.Keys.Any(k => k.Contains("thumbnail", StringComparison.Ordinal)));
    }

    private static void Parts(XpsThumbnailOptions? options, out Dictionary<string, byte[]> parts)
    {
        using Presentation presentation = XpsTestPackage.Deck(2);
        using var output = new MemoryStream();
        _ = presentation.SaveAsXps(output, new XpsExportOptions { Thumbnail = options });
        _ = XpsTestPackage.Check(output.ToArray());
        parts = XpsTestPackage.Read(output.ToArray());
    }
}
