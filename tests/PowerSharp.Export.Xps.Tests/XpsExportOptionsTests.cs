// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO.Compression;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Xps.Tests;

/// <summary>The XPS options (T28.02.01, IR-XPS-002).</summary>
[TestClass]
public sealed class XpsExportOptionsTests
{
    [TestMethod]
    public void Defaults_AreThoseOfTheSpec()
    {
        var options = new XpsExportOptions();

        Assert.AreEqual((XpsVariant.MsXps, true, true, false, CompressionLevel.Optimal), (options.Variant, options.DocumentOutline, options.CoreProperties, options.ReuseSharedContent, options.ZipCompression));
        Assert.AreEqual(new XpsThumbnailOptions(256, ThumbnailFormat.Png), options.Thumbnail);
        Assert.AreEqual((XpsFontEmbedding.Subset, true, RestrictedFontHandling.Outline, XpsSyntheticBold.GlyphsWithOutlineStroke),
            (options.Fonts.Embedding, options.Fonts.Obfuscate, options.Fonts.Restricted, options.Fonts.SyntheticBold));
        Assert.AreEqual((95, true, 300f, false, 300f, 300f),
            (options.Images.JpegQuality, options.Images.PassThroughJpeg, options.Images.SufficientResolution!.Value, options.Images.MetafilesAsPng, options.Images.MetafileRasterDpi, options.Images.RasterIslandDpi));
        options.Validate();
    }

    [TestMethod]
    [DataRow("JpegQuality", 0)]
    [DataRow("JpegQuality", 101)]
    [DataRow("SufficientResolution", 35)]
    [DataRow("SufficientResolution", 2401)]
    [DataRow("MetafileRasterDpi", 71)]
    [DataRow("RasterIslandDpi", 1201)]
    [DataRow("MaxLongEdge", 31)]
    [DataRow("MaxLongEdge", 1025)]
    public void Validate_OutsideARange_NamesTheProperty(string property, int value)
    {
        var options = new XpsExportOptions();
        options = property switch
        {
            "JpegQuality" => options with { Images = new XpsImageOptions { JpegQuality = value } },
            "SufficientResolution" => options with { Images = new XpsImageOptions { SufficientResolution = value } },
            "MetafileRasterDpi" => options with { Images = new XpsImageOptions { MetafileRasterDpi = value } },
            "RasterIslandDpi" => options with { Images = new XpsImageOptions { RasterIslandDpi = value } },
            _ => options with { Thumbnail = new XpsThumbnailOptions(value) },
        };

        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(options.Validate);

        Assert.AreEqual(property, error.ParamName);
    }
}
