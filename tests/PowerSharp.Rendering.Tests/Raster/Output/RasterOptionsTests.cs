// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO.Compression;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Output;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-280")]
public sealed class RasterOptionsTests
{
    [TestMethod]
    public void Defaults_AreThoseOfTheSpec()
    {
        var o = new RasterOptions();

        Assert.IsNull(o.Width);
        Assert.IsNull(o.Height);
        Assert.IsNull(o.Scale);
        Assert.AreEqual(96f, o.Dpi);
        Assert.IsNull(o.MaxLongEdge);
        Assert.IsTrue(o.PreserveAspectRatio);
        Assert.AreEqual(RasterFormat.Png, o.Format);
        Assert.AreEqual(RasterPixelFormat.Rgba32, o.PixelFormat);
        Assert.AreEqual(RasterBackground.Page, o.Background);
        Assert.IsNull(o.BackgroundColor);
        Assert.IsTrue(o.Antialias);
        Assert.IsNull(o.InterpolationOverride);
        Assert.AreEqual(BlackWhiteConversion.Auto, o.BlackWhite);
        Assert.AreEqual(DitherKind.FloydSteinberg, o.IndexedDither);
        Assert.AreEqual(VisionSimulation.None, o.Simulation);
        Assert.AreEqual(90, o.JpegQuality);
        Assert.AreEqual(CompressionLevel.Optimal, o.PngCompression);
        Assert.AreEqual(TiffOutputCompression.Default, o.TiffCompression);
        Assert.AreEqual(RasterBackendKind.Auto, o.Backend);
        o.Validate();
    }

    [TestMethod]
    [DataRow("Width", 0.0)]
    [DataRow("Height", -1.0)]
    [DataRow("MaxLongEdge", 0.0)]
    [DataRow("Scale", 0.0)]
    [DataRow("Scale", double.NaN)]
    [DataRow("Dpi", -96.0)]
    [DataRow("Dpi", double.PositiveInfinity)]
    [DataRow("JpegQuality", 0.0)]
    [DataRow("JpegQuality", 101.0)]
    [DataRow("Format", 99.0)]
    [DataRow("PixelFormat", 99.0)]
    [DataRow("Background", 99.0)]
    [DataRow("InterpolationOverride", 99.0)]
    [DataRow("BlackWhite", 99.0)]
    [DataRow("IndexedDither", 99.0)]
    [DataRow("Simulation", 99.0)]
    [DataRow("PngCompression", 99.0)]
    [DataRow("TiffCompression", 99.0)]
    [DataRow("Backend", 99.0)]
    public void AnInvalidValueInACopy_IsRefusedWithTheNameOfTheProperty(string property, double value)
    {
        var o = new RasterOptions();
        RasterOptions copy = property switch
        {
            "Width" => o with { Width = (int)value },
            "Height" => o with { Height = (int)value },
            "MaxLongEdge" => o with { MaxLongEdge = (int)value },
            "Scale" => o with { Scale = (float)value },
            "Dpi" => o with { Dpi = (float)value },
            "JpegQuality" => o with { JpegQuality = (int)value },
            "Format" => o with { Format = (RasterFormat)(int)value },
            "PixelFormat" => o with { PixelFormat = (RasterPixelFormat)(int)value },
            "Background" => o with { Background = (RasterBackground)(int)value },
            "InterpolationOverride" => o with { InterpolationOverride = (PowerSharp.Graphics.Images.ImageInterpolation)(int)value },
            "BlackWhite" => o with { BlackWhite = (BlackWhiteConversion)(int)value },
            "IndexedDither" => o with { IndexedDither = (DitherKind)(int)value },
            "Simulation" => o with { Simulation = (VisionSimulation)(int)value },
            "PngCompression" => o with { PngCompression = (CompressionLevel)(int)value },
            "TiffCompression" => o with { TiffCompression = (TiffOutputCompression)(int)value },
            _ => o with { Backend = (RasterBackendKind)(int)value },
        };

        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(copy.Validate);

        Assert.AreEqual(property, error.ParamName);
    }

    [TestMethod]
    public void AColourBackground_NeedsAColour()
    {
        var options = new RasterOptions { Background = RasterBackground.Color };

        Assert.AreEqual("BackgroundColor", Assert.ThrowsExactly<ArgumentException>(options.Validate).ParamName);
        (options with { BackgroundColor = new ColorF(1f, 0f, 0f, 1f) }).Validate();
    }
}
