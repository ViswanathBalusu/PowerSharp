// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests;

/// <summary>
/// Tests of <see cref="DecodeOptions"/> and <see cref="ImageLimits"/> (T14.02.02, IR-IMG-005, FR-IMG-700): defaults, validation on
/// construction and on <c>with</c>, and the view of the chapter 05 limits.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-IMG-005")]
public sealed class DecodeOptionsTests
{
    [TestMethod]
    public void DecodeOptions_Defaults_MatchTheSpecification()
    {
        var options = new DecodeOptions();

        Assert.AreEqual(0, options.FrameIndex);
        Assert.IsNull(options.TargetSize);
        Assert.IsFalse(options.ApplyOrientation);
        Assert.AreEqual(ColorConversion.ToSrgb, options.Color);
        Assert.IsTrue(options.ApplyPngGamma);
        Assert.AreEqual(HdrToneMapping.Bt2390, options.ToneMapping);
        Assert.IsNull(options.PreferredFormat);
        Assert.AreSame(ImageLimits.Default, options.Limits);
        Assert.IsNull(options.Diagnostics);
    }

    [TestMethod]
    public void DecodeOptions_ValidValues_AreKept()
    {
        var options = new DecodeOptions
        {
            FrameIndex = -1,
            TargetSize = new Size2I(64, 32),
            ApplyOrientation = true,
            Color = ColorConversion.KeepProfile,
            ApplyPngGamma = false,
            ToneMapping = HdrToneMapping.Clip,
            PreferredFormat = PixelFormat.Rgba64,
        };

        Assert.AreEqual(-1, options.FrameIndex);
        Assert.AreEqual(new Size2I(64, 32), options.TargetSize);
        Assert.IsTrue(options.ApplyOrientation);
        Assert.AreEqual(ColorConversion.KeepProfile, options.Color);
        Assert.IsFalse(options.ApplyPngGamma);
        Assert.AreEqual(HdrToneMapping.Clip, options.ToneMapping);
        Assert.AreEqual(PixelFormat.Rgba64, options.PreferredFormat);
    }

    [TestMethod]
    public void DecodeOptions_InvalidValues_AreRejectedWhenSet()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DecodeOptions { FrameIndex = -2 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DecodeOptions { TargetSize = new Size2I(0, 10) });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DecodeOptions { TargetSize = new Size2I(10, -1) });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DecodeOptions { Color = (ColorConversion)7 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DecodeOptions { ToneMapping = (HdrToneMapping)(-1) });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DecodeOptions { PreferredFormat = (PixelFormat)200 });
        Assert.ThrowsExactly<ArgumentNullException>(() => new DecodeOptions { Limits = null! });
    }

    [TestMethod]
    public void DecodeOptions_With_ValidatesToo()
    {
        var options = new DecodeOptions();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => options with { FrameIndex = -5 });
        Assert.AreEqual(3, (options with { FrameIndex = 3 }).FrameIndex);
    }

    [TestMethod]
    public void DecodeOptions_EqualValues_AreEqual()
    {
        var left = new DecodeOptions { FrameIndex = 2, Color = ColorConversion.None };
        var right = new DecodeOptions { FrameIndex = 2, Color = ColorConversion.None };

        Assert.AreEqual(left, right);
        Assert.AreNotEqual(left, right with { FrameIndex = 1 });
    }

    // ---- ImageLimits ----

    [TestMethod]
    public void ImageLimits_Defaults_MatchSection35()
    {
        ImageLimits limits = ImageLimits.Default;

        Assert.AreEqual(268_435_456L, limits.MaxPixels);
        Assert.AreEqual(32_768, limits.MaxDimension);
        Assert.AreEqual(1_000, limits.MaxFrames);
        Assert.AreEqual(10_000, limits.MaxTiffPages);
        Assert.AreEqual(4_096, limits.MaxIfdEntries);
        Assert.AreEqual(4 * 1024 * 1024, limits.MaxIccBytes);
        Assert.AreEqual(10_000_000L, limits.MaxMetafileRecords);
        Assert.AreEqual(65_535, limits.MaxMetafileObjects);
        Assert.AreEqual(1_024, limits.MaxStateDepth);
        Assert.AreEqual(1_000_000, limits.MaxSvgElements);
        Assert.AreEqual(256, limits.MaxSvgDepth);
        Assert.AreEqual(100_000, limits.MaxSvgUseExpansions);
        Assert.AreEqual(1_000_000, limits.MaxEntityCharacters);
        Assert.AreEqual(8, limits.MaxNestedImages);
        Assert.AreEqual(1024L * 1024, limits.MaxDecodedTextBytes);
        Assert.AreEqual(LimitAction.Clamp, limits.Action);
    }

    [TestMethod]
    public void ImageLimits_DefaultsEqualTheServerPreset()
    {
        var fromServer = ImageLimits.From(ResourceLimits.Server);

        Assert.AreEqual(ImageLimits.Default, fromServer);
    }

    [TestMethod]
    public void ImageLimits_NonPositiveValues_AreRejectedByTheConstructorAndByWith()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ImageLimits(MaxPixels: 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ImageLimits(MaxDimension: -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ImageLimits(MaxFrames: 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ImageLimits(MaxTiffPages: 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ImageLimits(MaxIfdEntries: 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ImageLimits(MaxIccBytes: 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ImageLimits(MaxMetafileRecords: 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ImageLimits(MaxMetafileObjects: 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ImageLimits(MaxStateDepth: 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ImageLimits(MaxSvgElements: 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ImageLimits(MaxSvgDepth: 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ImageLimits(MaxSvgUseExpansions: 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ImageLimits(MaxEntityCharacters: 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ImageLimits(MaxNestedImages: 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ImageLimits(MaxDecodedTextBytes: 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ImageLimits.Default with { MaxPixels = -4 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ImageLimits.Default with { MaxSvgDepth = 0 });
    }

    [TestMethod]
    public void ImageLimits_UndefinedAction_IsRejected()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ImageLimits { Action = (LimitAction)9 });
    }

    [TestMethod]
    public void ImageLimits_With_ChangesOneValueAndKeepsTheRest()
    {
        ImageLimits limits = ImageLimits.Default with { MaxDimension = 100, Action = LimitAction.Fail };

        Assert.AreEqual(100, limits.MaxDimension);
        Assert.AreEqual(LimitAction.Fail, limits.Action);
        Assert.AreEqual(ImageLimits.Default.MaxPixels, limits.MaxPixels);
        Assert.AreNotEqual(ImageLimits.Default, limits);
    }

    [TestMethod]
    public void ImageLimits_From_TakesTheValuesOfTheOperationLimits()
    {
        var untrusted = ImageLimits.From(ResourceLimits.Untrusted);
        var desktop = ImageLimits.From(ResourceLimits.TrustedDesktop);

        Assert.AreEqual(ResourceLimits.Untrusted.MaxImagePixels, untrusted.MaxPixels);
        Assert.AreEqual((int)ResourceLimits.Untrusted.MaxImageDimension, untrusted.MaxDimension);
        Assert.AreEqual(ResourceLimits.Untrusted.MaxMetafileRecords, untrusted.MaxMetafileRecords);
        Assert.AreEqual((int)ResourceLimits.Untrusted.MaxSvgElements, untrusted.MaxSvgElements);
        Assert.AreEqual(ResourceLimits.Untrusted.MaxMetafileNesting, untrusted.MaxNestedImages);
        Assert.AreEqual(1024L * 1024 * 1024, desktop.MaxPixels);
        Assert.AreEqual(65_535, desktop.MaxDimension);
    }

    [TestMethod]
    public void ImageLimits_From_IsStrictWhenEitherImageLimitFails()
    {
        ResourceLimits pixelsFail = ResourceLimits.Server with { ActionOverrides = new Dictionary<LimitId, LimitAction> { [LimitIds.MaxImagePixels] = LimitAction.Fail } };
        ResourceLimits dimensionFail = ResourceLimits.Server with { ActionOverrides = new Dictionary<LimitId, LimitAction> { [LimitIds.MaxImageDimension] = LimitAction.Fail } };

        Assert.AreEqual(LimitAction.Fail, ImageLimits.From(pixelsFail).Action);
        Assert.AreEqual(LimitAction.Fail, ImageLimits.From(dimensionFail).Action);
        Assert.AreEqual(LimitAction.Clamp, ImageLimits.From(ResourceLimits.Server).Action);
        Assert.ThrowsExactly<ArgumentNullException>(() => ImageLimits.From(null!));
    }

    [TestMethod]
    public void ImageLimits_ToResourceLimits_CarriesTheImageLimitsAndTheAction()
    {
        var limits = new ImageLimits { MaxPixels = 5_000, MaxDimension = 300, Action = LimitAction.Fail };

        var resource = limits.ToResourceLimits();

        Assert.AreEqual(5_000L, resource.MaxImagePixels);
        Assert.AreEqual(300L, resource.MaxImageDimension);
        Assert.AreEqual(LimitAction.Fail, resource.GetAction(LimitIds.MaxImagePixels));
        Assert.AreEqual(LimitAction.Fail, resource.GetAction(LimitIds.MaxImageDimension));
        Assert.IsNull(resource.MaxDuration);
        resource.Validate();
    }
}
