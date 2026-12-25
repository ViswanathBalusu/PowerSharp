// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Contracts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Contracts;

/// <summary>The errors for wrong raster parameters of agents (T25.18.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-401")]
[Requirement("FR-AIX-034")]
public sealed class RasterParameterValidatorTests
{
    private static readonly SizeF s_page = new(960, 540);

    private static void AssertErrors(string[] actual, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, actual, string.Join(Environment.NewLine, actual));
    }

    private static string[] Check(RasterOptions options, bool strict = false)
    {
        return [.. RasterParameterValidator.Validate(options, s_page, strict).Select(static error => $"{error.Code} {error.JsonPointer} [{string.Join('|', error.Expected)}] {error.Found}")];
    }

    [TestMethod]
    public void GoodOptions_HaveNoErrors()
    {
        Assert.IsEmpty(Check(new RasterOptions(), strict: true));
        Assert.IsEmpty(Check(new RasterOptions { Width = 1, Height = 32_768, MaxLongEdge = 32_768 }));
        Assert.IsEmpty(Check(new RasterOptions { Width = 16_384, Height = 16_384, PreserveAspectRatio = false }));
        Assert.IsEmpty(Check(new RasterOptions { Background = RasterBackground.Color, BackgroundColor = new ColorF(0, 1, 0.5f, 0) }));
        Assert.IsEmpty(Check(new RasterOptions { Format = RasterFormat.Tiff, PixelFormat = RasterPixelFormat.Indexed1, TiffCompression = TiffOutputCompression.CcittGroup4 }, strict: true));

        // The export converts the pixels unless the caller is strict.
        Assert.IsEmpty(Check(new RasterOptions { Format = RasterFormat.Jpeg }));
        Assert.IsEmpty(Check(new RasterOptions { Format = RasterFormat.Tiff, TiffCompression = TiffOutputCompression.CcittGroup3 }));
    }

    [TestMethod]
    public void ValuesOutOfRange_AreAllNamed()
    {
        var options = new RasterOptions { Width = 0, Height = 32_769, MaxLongEdge = -5, Scale = float.NaN, Dpi = 0 };

        AssertErrors(
            Check(options),
            "PSA2501 /width [1 to 32768] 0",
            "PSA2501 /height [1 to 32768] 32769",
            "PSA2501 /maxLongEdge [1 to 32768] -5",
            "PSA2501 /scale [a finite number above 0] NaN",
            "PSA2501 /dpi [a finite number above 0] 0");
    }

    [TestMethod]
    public void TooManyPixels_NameTheMemberThatAskedForThem()
    {
        const string Limits = "[at most 32768 pixels on a side and 268435456 in all]";

        AssertErrors(Check(new RasterOptions { Width = 30_000 }), $"PSA2501 /width {Limits} 30000 x 16875");
        AssertErrors(Check(new RasterOptions { Height = 20_000 }), $"PSA2501 /height {Limits} 35556 x 20000");
        AssertErrors(Check(new RasterOptions { Scale = 100 }), $"PSA2501 /scale {Limits} 96000 x 54000");
        AssertErrors(Check(new RasterOptions { Dpi = 2400 }), $"PSA2501 /dpi {Limits} 32000 x 18000");

        // A longest side brings them down again.
        Assert.IsEmpty(Check(new RasterOptions { Scale = 100, MaxLongEdge = 1000 }));

        IReadOnlyList<OpError> tight = RasterParameterValidator.Validate(new RasterOptions { Width = 101 }, s_page, limits: new RasterLimits(MaxRenderDimension: 100));
        Assert.AreEqual("1 to 100", tight.Single().Expected.Single());
    }

    [TestMethod]
    public void APixelFormatThatTheFormatDoesNotHold_IsAnErrorWhenStrict()
    {
        OpError error = RasterParameterValidator.Validate(new RasterOptions { Format = RasterFormat.Jpeg }, s_page, strictPixelFormat: true).Single();

        Assert.AreEqual("PSA2502", error.Code);
        Assert.AreEqual("/pixelFormat", error.JsonPointer);
        Assert.AreEqual("rgba32", error.Found);
        Assert.AreEqual("gray8 rgb24", string.Join(" ", error.Expected.Order(StringComparer.Ordinal)));
    }

    [TestMethod]
    [Requirement("FR-RAS-328")]
    public void APixelFormatThatWebPDoesNotHold_IsAnErrorWhenStrict()
    {
        AssertErrors(Check(new RasterOptions { Format = RasterFormat.WebP, PixelFormat = RasterPixelFormat.Gray8 }, strict: true), "PSA2502 /pixelFormat [rgb24|rgba32] gray8");
        Assert.IsEmpty(Check(new RasterOptions { Format = RasterFormat.WebP, PixelFormat = RasterPixelFormat.Rgb24 }, strict: true));
        Assert.IsEmpty(Check(new RasterOptions { Format = RasterFormat.WebP, PixelFormat = RasterPixelFormat.Gray8 }));
    }

    [TestMethod]
    public void ACompressionOfTiff_NeedsTiff_AndCcittNeedsOneBit()
    {
        AssertErrors(Check(new RasterOptions { TiffCompression = TiffOutputCompression.Lzw }), "PSA2503 /tiffCompression [default] lzw");
        AssertErrors(Check(new RasterOptions { Format = RasterFormat.Tiff, TiffCompression = TiffOutputCompression.CcittRle }, strict: true), "PSA2503 /tiffCompression [default|none|packBits|lzw|deflate] ccittRle");
    }

    [TestMethod]
    public void ABackgroundColor_IsThereAndInRange()
    {
        AssertErrors(Check(new RasterOptions { Background = RasterBackground.Color }), "PSA2504 /backgroundColor [a color with r, g and b from 0 to 1] ");
        AssertErrors(Check(new RasterOptions { Background = RasterBackground.Color, BackgroundColor = new ColorF(1.5f, float.NaN, 0, -0.25f) }), "PSA2504 /backgroundColor/r [0 to 1] 1.5", "PSA2504 /backgroundColor/g [0 to 1] NaN", "PSA2504 /backgroundColor/a [0 to 1] -0.25");
    }

    [TestMethod]
    public void TheMessages_BeginWithThoseOfTheRegistry()
    {
        OpError error = RasterParameterValidator.Validate(new RasterOptions { Background = RasterBackground.Color }, s_page).Single();

        Assert.AreEqual("The background color is invalid. The background is a color, and none is given.", error.Message);
    }

    [TestMethod]
    public void AWrongPage_IsAMistakeOfTheProgram()
    {
        Assert.ThrowsExactly<ArgumentException>(static () => RasterParameterValidator.Validate(new RasterOptions(), new SizeF(0, 10)));
        Assert.ThrowsExactly<ArgumentNullException>(static () => RasterParameterValidator.Validate(null!, s_page));
    }
}
