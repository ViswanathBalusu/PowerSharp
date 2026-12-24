// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Graphics.Images;
using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Contracts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Contracts;

/// <summary>The JSON of the options of raster output (T25.18.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-400")]
[Requirement("NFR-AIX-003")]
public sealed class RasterJsonTests
{
    private static readonly RasterOptions s_full = new()
    {
        Width = 640,
        Height = 360,
        Scale = 1.5f,
        Dpi = 144.5f,
        MaxLongEdge = 1024,
        PreserveAspectRatio = false,
        Format = RasterFormat.Tiff,
        PixelFormat = RasterPixelFormat.Indexed1,
        Background = RasterBackground.Color,
        BackgroundColor = new ColorF(0.25f, 0.5f, 0.75f, 0.1f),
        Antialias = false,
        InterpolationOverride = ImageInterpolation.Nearest,
        BlackWhite = BlackWhiteConversion.FloydSteinberg,
        IndexedDither = DitherKind.Bayer8x8,
        Simulation = VisionSimulation.Deuteranopia,
        JpegQuality = 40,
        PngCompression = CompressionLevel.Fastest,
        TiffCompression = TiffOutputCompression.Lzw,
        Backend = RasterBackendKind.Managed,
    };

    [TestMethod]
    public void RasterOptions_KeepEveryValue()
    {
        string json = s_full.ToJson();

        // A new member of the options needs one of the contract, or a reason to be left out here.
        string[] leftOut = [nameof(RasterOptions.BackendOptions)];
        string[] members = [.. typeof(RasterOptions).GetProperties().Select(static property => property.Name).Except(leftOut).Select(JsonNamingPolicy.CamelCase.ConvertName).Order(StringComparer.Ordinal)];
        CollectionAssert.AreEqual(members, JsonNode.Parse(json)!.AsObject().Select(static member => member.Key).Order(StringComparer.Ordinal).ToArray());
        Assert.AreEqual(s_full, RasterOptions.FromJson(json));
        Assert.AreEqual(json, RasterOptions.FromJson(json).ToJson());
    }

    [TestMethod]
    public void Defaults_AreLeftOut()
    {
        Assert.AreEqual("{}", new RasterOptions().ToJson());
        Assert.AreEqual("{}", new TiffOptions().ToJson());
        Assert.AreEqual(new RasterOptions(), RasterOptions.FromJson("{}"));
        Assert.AreEqual(new TiffOptions().Raster, TiffOptions.FromJson("{}").Raster);
    }

    /// <summary>A format that was set wins over the extension of a file name, also when it is the default one.</summary>
    [TestMethod]
    public void AFormatThatWasSet_IsWritten()
    {
        string json = new RasterOptions { Format = RasterFormat.Png }.ToJson();

        Assert.AreEqual("{\"format\":\"png\"}", json);
        Assert.IsTrue(RasterOptions.FromJson(json).IsFormatSet);
        Assert.IsFalse(RasterOptions.FromJson("{}").IsFormatSet);
    }

    /// <summary>A quality that was set makes WebP lossy, also when it is the default of JPEG.</summary>
    [TestMethod]
    [Requirement("FR-RAS-328")]
    public void AQualityThatWasSet_IsWritten()
    {
        string json = new RasterOptions { JpegQuality = 90 }.ToJson();

        Assert.AreEqual("{\"jpegQuality\":90}", json);
        Assert.IsTrue(RasterOptions.FromJson(json).IsJpegQualitySet);
        Assert.IsFalse(RasterOptions.FromJson("{}").IsJpegQualitySet);
    }

    [TestMethod]
    public void Enumerations_AreNamesInCamelCase()
    {
        string json = s_full.ToJson();

        Assert.Contains("\"simulation\":\"deuteranopia\"", json);
        Assert.Contains("\"pixelFormat\":\"indexed1\"", json);
        Assert.Contains("\"blackWhite\":\"floydSteinberg\"", json);
        Assert.ThrowsExactly<JsonException>(static () => RasterOptions.FromJson("{\"simulation\":2}"));
        Assert.ThrowsExactly<JsonException>(static () => RasterOptions.FromJson("{\"simulation\":\"sepia\"}"));
    }

    [TestMethod]
    [DataRow("{\"widht\":10}")]
    [DataRow("{\"backendOptions\":{}}")]
    [DataRow("{\"width\":10,\"width\":20}")]
    [DataRow("{\"backgroundColor\":{\"r\":1,\"g\":1}}")]
    [DataRow("null")]
    [DataRow("[]")]
    [DataRow("{")]
    public void WhatIsNotOfTheContract_IsRefused(string json)
    {
        Assert.ThrowsExactly<JsonException>(() => RasterOptions.FromJson(json));
    }

    [TestMethod]
    [DataRow("{\"render\":{\"diagnostics\":null}}")]
    [DataRow("{\"render\":{\"pageLayout\":{\"type\":\"poster\"}}}")]
    [DataRow("{\"render\":{\"pageLayout\":{}}}")]
    [DataRow("{\"render\":{\"pageLayout\":{\"type\":\"slide\",\"kind\":\"four\"}}}")]
    [DataRow("{\"render\":{\"pageLayout\":{\"type\":\"handout\",\"pageSize\":{\"width\":\"50%\",\"height\":10}}}}")]
    public void WhatIsNotOfTheTiffContract_IsRefused(string json)
    {
        Assert.ThrowsExactly<JsonException>(() => TiffOptions.FromJson(json));
    }

    [TestMethod]
    public void TiffOptions_KeepEveryValue()
    {
        var options = new TiffOptions
        {
            Raster = s_full with { TiffCompression = TiffOutputCompression.Default },
            Compression = TiffOutputCompression.CcittGroup4,
            PixelFormat = RasterPixelFormat.Indexed1,
            BlackWhite = BlackWhiteConversion.FloydSteinberg,
            WritePageNames = !new TiffOptions().WritePageNames,
            Render = new RenderOptions { IncludeHiddenSlides = !new RenderOptions().IncludeHiddenSlides, ColorMode = OutputColorMode.Grayscale, Ink = new InkRenderOptions(true, true) },
        };

        string json = options.ToJson();
        var read = TiffOptions.FromJson(json);

        CollectionAssert.AreEquivalent(
            typeof(TiffOptions).GetProperties().Select(static property => JsonNamingPolicy.CamelCase.ConvertName(property.Name)).ToArray(),
            JsonNode.Parse(json)!.AsObject().Select(static member => member.Key).ToArray());
        Assert.AreEqual(options.Raster, read.Raster);
        Assert.AreEqual((options.Compression, options.PixelFormat, options.BlackWhite, options.WritePageNames), (read.Compression, read.PixelFormat, read.BlackWhite, read.WritePageNames));
        Assert.AreEqual((options.Render.IncludeHiddenSlides, options.Render.ColorMode, options.Render.Ink), (read.Render.IncludeHiddenSlides, read.Render.ColorMode, read.Render.Ink));
        Assert.AreEqual(json, read.ToJson());
    }

    [TestMethod]
    public void EveryPageLayout_ComesBack()
    {
        var area = new CommentsAreaOptions(Length.FromPoints(200), PowerSharp.Primitives.Colors.ColorSpec.FromSrgb(1, 2, 3), true, false, true);
        PageLayoutOptions[] layouts =
        [
            new SlidePageLayout { Comments = CommentsPlacement.Right, CommentsArea = area },
            new NotesPageLayout { Source = NotesPageSource.SlideWithNotes, Notes = NotesPlacement.None, ContinueLongNotes = true, Comments = CommentsPlacement.Bottom, CommentsArea = area },
            new HandoutPageLayout { Kind = HandoutKind.NineVertical, FrameSlides = false, PrintSlideNumbers = true, IncludeCommentPages = true, PageSize = new Size2D(Length.FromPoints(612), Length.FromPoints(792)) },
            new NotesPageLayout(),
            new HandoutPageLayout(),
        ];

        foreach (PageLayoutOptions layout in layouts)
        {
            string json = new TiffOptions { Render = new RenderOptions { PageLayout = layout } }.ToJson();
            Assert.AreEqual(layout, TiffOptions.FromJson(json).Render.PageLayout, json);
        }
    }

    /// <summary>All types have generated metadata: the context that reads and writes has no other resolver.</summary>
    [TestMethod]
    public void TheMetadata_IsGenerated()
    {
        foreach (Type type in new[] { typeof(RasterOptionsContract), typeof(TiffOptionsContract), typeof(RenderOptionsContract), typeof(PageLayoutContract), typeof(HandoutLayoutContract) })
        {
            Assert.IsNotNull(RasterJsonContext.Default.GetTypeInfo(type), type.Name);
        }

        Assert.AreSame(RasterJsonContext.Default, RasterJsonContext.Default.Options.TypeInfoResolver);
    }
}
