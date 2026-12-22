// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Svg.Tests;

/// <summary>Ranges, presets and resource requirements of the SVG options (T29.02.01, IR-SVG-002, IR-SVG-003).</summary>
[TestClass]
public sealed class SvgExportOptionsTests
{
    [TestMethod]
    [DataRow("JpegQuality", 0)]
    [DataRow("JpegQuality", 101)]
    [DataRow("SufficientResolution", 35)]
    [DataRow("SufficientResolution", 2401)]
    [DataRow("MetafileRasterDpi", 71)]
    [DataRow("RasterIslandDpi", 1201)]
    [DataRow("CoordinateDecimals", -1)]
    [DataRow("CoordinateDecimals", 7)]
    [DataRow("EmSizePoints", 0)]
    [DataRow("EmSizePoints", 145)]
    [DataRow("PixelsPerInch", 23)]
    [DataRow("PixelsPerInch", 1201)]
    public void Validate_OutsideARange_NamesTheProperty(string property, int value)
    {
        var options = new SvgExportOptions();
        options = property switch
        {
            "JpegQuality" => options with { JpegQuality = value },
            "SufficientResolution" => options with { SufficientResolution = value },
            "MetafileRasterDpi" => options with { MetafileRasterDpi = value },
            "RasterIslandDpi" => options with { RasterIslandDpi = value },
            "CoordinateDecimals" => options with { CoordinateDecimals = value },
            "EmSizePoints" => options with { Size = new SvgSizing(EmSizePoints: value) },
            _ => options with { Size = new SvgSizing(PixelsPerInch: value) },
        };

        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(options.Validate);

        Assert.AreEqual(property, error.ParamName);
    }

    [TestMethod]
    public void Validate_EdgesOfTheRanges_Pass()
    {
        new SvgExportOptions { JpegQuality = 1, SufficientResolution = 36, MetafileRasterDpi = 72, RasterIslandDpi = 1200, CoordinateDecimals = 6, IdPrefix = "a-_9" }.Validate();
        new SvgExportOptions { JpegQuality = 100, SufficientResolution = null, CoordinateDecimals = 0, Size = new SvgSizing(SvgUnit.Em, 144, 24) }.Validate();
    }

    [TestMethod]
    [DataRow("1a")]
    [DataRow("a b")]
    [DataRow("abcdefghijklmnopqrstuvwxyzabcdefg")]
    public void Validate_BadPrefix_IsRefused(string prefix)
    {
        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(new SvgExportOptions { IdPrefix = prefix }.Validate);

        Assert.AreEqual("IdPrefix", error.ParamName);
    }

    [TestMethod]
    public void Validate_ExternalOrLinkWithoutResources_IsRefused()
    {
        Assert.AreEqual("Resources", Assert.ThrowsExactly<ArgumentException>(new SvgExportOptions { Images = SvgResourceMode.External }.Validate).ParamName);
        Assert.AreEqual("Resources", Assert.ThrowsExactly<ArgumentException>(new SvgExportOptions { Fonts = SvgFontMode.Link }.Validate).ParamName);
        new SvgExportOptions { Images = SvgResourceMode.External, Fonts = SvgFontMode.Link, Resources = new MemoryExportOutput() }.Validate();
    }

    // The table of spec 29 section 6.1.
    [TestMethod]
    public void Presets_HaveTheSettingsOfTheSpec()
    {
        Check(SvgExportOptions.Default, SvgTextMode.Text, SvgFontMode.EmbedWoff2, SvgEffectsMode.Filters);
        Check(SvgExportOptions.Simple, SvgTextMode.Text, SvgFontMode.SystemOnly, SvgEffectsMode.RasterIslands);
        Check(SvgExportOptions.Wysiwyg, SvgTextMode.Outlines, SvgFontMode.EmbedWoff2, SvgEffectsMode.RasterIslands);
        Assert.IsTrue(SvgExportOptions.Simple.CompatibilityMode);
        Assert.IsFalse(SvgExportOptions.Default.CompatibilityMode || SvgExportOptions.Wysiwyg.CompatibilityMode);

        static void Check(SvgExportOptions options, SvgTextMode text, SvgFontMode fonts, SvgEffectsMode effects)
        {
            Assert.AreEqual((SvgProfile.Svg11, text, fonts, effects, SvgResourceMode.DataUri, true),
                (options.Profile, options.Text, options.Fonts, options.Effects, options.Images, options.Accessibility));
            options.Validate();
        }
    }

    [TestMethod]
    [DataRow("slide.svg")]
    [DataRow("slide-{1}.svg")]
    [DataRow("slide-{0.svg")]
    [DataRow("")]
    public void DeckOptions_BadPattern_IsRefused(string pattern)
    {
        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(new SvgDeckOptions { FileNamePattern = pattern }.Validate);

        Assert.AreEqual("FileNamePattern", error.ParamName);
    }
}
