// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging.Codecs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs;

/// <summary>
/// Tests of the checks that decoders run before they allocate (T14.02.02, FR-IMG-700, IR-IMG-005): overflow-safe size arithmetic against
/// <c>MaxImagePixels</c> and <c>MaxImageDimension</c>, the refusal with PS1416, and the clamp to a power-of-two reduction.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-700")]
public sealed class DecodeLimitTests
{
    private static ImageCodecTable TableOf(HeaderDecoder decoder)
    {
        return new ImageCodecTable([decoder], []);
    }

    private static ImageLimits Strict { get; } = new() { Action = LimitAction.Fail };

    private static string[] Codes(CollectingDiagnosticsSink sink)
    {
        return [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
    }

    // ---- Refusal (strict limits) ----

    [TestMethod]
    public void Decode_HeaderWiderThanTheDimensionLimit_IsRefusedWithPs1416BeforeAnyAllocation()
    {
        var decoder = new HeaderDecoder();
        var sink = new CollectingDiagnosticsSink();
        var options = new DecodeOptions { Limits = Strict, Diagnostics = sink };

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => RasterImage.Decode(HeaderDecoder.Bytes(70_000, 10), options, TableOf(decoder), CancellationToken.None));

        Assert.AreEqual(LimitIds.MaxImageDimension, exception.LimitId);
        Assert.AreEqual(32_768L, exception.ConfiguredValue);
        Assert.AreEqual(70_000L, exception.ObservedValue);
        Assert.AreEqual(0, decoder.Created, "No pixel buffer may be allocated for a refused image.");
        string[] codes = Codes(sink);
        CollectionAssert.Contains(codes, "PS1416");
        CollectionAssert.Contains(codes, "PS0511");
        Assert.IsLessThan(Array.IndexOf(codes, "PS0511"), Array.IndexOf(codes, "PS1416"), "PS1416 names the refusal before the budget reports PS0511.");
    }

    [TestMethod]
    public void Decode_HeaderAboveThePixelLimit_IsRefusedNamingMaxImagePixels()
    {
        var decoder = new HeaderDecoder();
        var sink = new CollectingDiagnosticsSink();
        var options = new DecodeOptions { Limits = new ImageLimits { MaxPixels = 1_000, Action = LimitAction.Fail }, Diagnostics = sink };

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => RasterImage.Decode(HeaderDecoder.Bytes(100, 100), options, TableOf(decoder), CancellationToken.None));

        Assert.AreEqual(LimitIds.MaxImagePixels, exception.LimitId);
        Assert.AreEqual(10_000L, exception.ObservedValue);
        Assert.AreEqual(0, decoder.Created);
        CollectionAssert.Contains(Codes(sink), "PS1416");
    }

    [TestMethod]
    public void Decode_PixelBytesAboveTheMemoryBudget_AreRefusedBeforeAllocation()
    {
        // 30,000 x 30,000 is inside both raised image limits, but 3.6 GB of RGBA do not fit in the 2 GiB memory budget.
        var decoder = new HeaderDecoder();
        var sink = new CollectingDiagnosticsSink();
        var options = new DecodeOptions { Limits = new ImageLimits { MaxPixels = 10_000_000_000 }, Diagnostics = sink };

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => RasterImage.Decode(HeaderDecoder.Bytes(30_000, 30_000), options, TableOf(decoder), CancellationToken.None));

        Assert.AreEqual(LimitIds.MemoryBudgetBytes, exception.LimitId);
        Assert.AreEqual(0, decoder.Created);
        Assert.AreEqual(0, decoder.Checked);
    }

    [TestMethod]
    public void CheckSize_SizesBeyondSixtyFourBits_DoNotOverflow()
    {
        using var request = DecodeRequest.Create(new DecodeOptions { Limits = Strict }, CancellationToken.None);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => request.CheckSize(ImageFormat.Png, long.MaxValue, long.MaxValue, PixelFormat.Rgba64));

        Assert.AreEqual(long.MaxValue, exception.ObservedValue, "The product saturates instead of wrapping to a small or negative value.");
    }

    // ---- Clamp ----

    [TestMethod]
    public void Decode_HeaderWiderThanTheDimensionLimit_ClampsToThePowerOfTwoReduction()
    {
        var decoder = new HeaderDecoder();
        var sink = new CollectingDiagnosticsSink();
        var options = new DecodeOptions { Diagnostics = sink };

        using var image = RasterImage.Decode(HeaderDecoder.Bytes(70_000, 10), options, TableOf(decoder), CancellationToken.None);

        Assert.AreEqual(2, decoder.Size?.ReductionShift);
        Assert.AreEqual(17_500, image.Width);
        Assert.AreEqual(3, image.Height);
        Assert.IsTrue(decoder.Size?.IsReduced);
        string[] codes = Codes(sink);
        CollectionAssert.Contains(codes, "PS0510");
        CollectionAssert.DoesNotContain(codes, "PS1416");
    }

    [TestMethod]
    public void CheckSize_AbovePixelLimit_ReducesUntilItFits()
    {
        var limits = new ImageLimits { MaxPixels = 1_000 };
        using var request = DecodeRequest.Create(new DecodeOptions { Limits = limits }, CancellationToken.None);

        DecodeSize size = request.CheckSize(ImageFormat.Png, 100, 100, PixelFormat.Gray8);

        // 50 x 50 = 2,500 is still above 1,000; 25 x 25 = 625 fits.
        Assert.AreEqual(new DecodeSize(25, 25, 2, 625), size);
    }

    [TestMethod]
    public void CheckSize_ReductionRoundsUpAndNeverReachesZero()
    {
        var limits = new ImageLimits { MaxPixels = 1, MaxDimension = 1 };
        using var request = DecodeRequest.Create(new DecodeOptions { Limits = limits }, CancellationToken.None);

        DecodeSize size = request.CheckSize(ImageFormat.Png, 5, 1, PixelFormat.Rgb24);

        Assert.AreEqual(1, size.Width);
        Assert.AreEqual(1, size.Height);
        Assert.AreEqual(3, size.ReductionShift);
        Assert.AreEqual(3L, size.Bytes);
    }

    [TestMethod]
    public void CheckSize_HugeHeaderUnderClamp_ReducesWithoutOverflow()
    {
        using var request = DecodeRequest.Create(new DecodeOptions(), CancellationToken.None);

        DecodeSize size = request.CheckSize(ImageFormat.Png, long.MaxValue, long.MaxValue, PixelFormat.Gray8);

        Assert.AreEqual(49, size.ReductionShift);
        Assert.AreEqual(16_384, size.Width);
        Assert.AreEqual(16_384, size.Height);
        Assert.AreEqual(16_384L * 16_384, size.Bytes);
    }

    // ---- Within the limits ----

    [TestMethod]
    public void CheckSize_WithinTheLimits_KeepsTheSizeAndReportsNothing()
    {
        var sink = new CollectingDiagnosticsSink();
        using var request = DecodeRequest.Create(new DecodeOptions { Diagnostics = sink }, CancellationToken.None);

        DecodeSize size = request.CheckSize(ImageFormat.Png, 100, 50, PixelFormat.Rgba32);

        Assert.AreEqual(new DecodeSize(100, 50, 0, 20_000), size);
        Assert.IsFalse(size.IsReduced);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    public void CheckSize_AtExactlyTheLimits_IsNotReduced()
    {
        var limits = new ImageLimits { MaxPixels = 100 * 50, MaxDimension = 100 };
        using var request = DecodeRequest.Create(new DecodeOptions { Limits = limits }, CancellationToken.None);

        DecodeSize size = request.CheckSize(ImageFormat.Png, 100, 50, PixelFormat.Gray8);

        Assert.AreEqual(0, size.ReductionShift);
    }

    [TestMethod]
    public void CheckSize_SubByteFormats_CountAWholeByteForEachPixel()
    {
        using var request = DecodeRequest.Create(null, CancellationToken.None);

        DecodeSize size = request.CheckSize(ImageFormat.Gif, 10, 10, PixelFormat.Indexed1);

        Assert.AreEqual(100L, size.Bytes);
    }

    [TestMethod]
    public void CheckSize_InvalidArguments_Throw()
    {
        using var request = DecodeRequest.Create(null, CancellationToken.None);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => request.CheckSize(ImageFormat.Png, 0, 1, PixelFormat.Gray8));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => request.CheckSize(ImageFormat.Png, 1, -1, PixelFormat.Gray8));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => request.CheckSize(ImageFormat.Png, 1, 1, (PixelFormat)99));
    }

    [TestMethod]
    public void CreateImage_ChargesTheBudgetAndOutlivesTheRequest()
    {
        RasterImage image;
        using (var request = DecodeRequest.Create(null, CancellationToken.None))
        {
            DecodeSize size = request.CheckSize(ImageFormat.Png, 8, 4, PixelFormat.Rgba32);
            image = request.CreateImage(size, PixelFormat.Rgba32);
        }

        using (image)
        {
            Assert.AreEqual(8, image.Width);
            Assert.AreEqual(4, image.Height);
            Assert.AreEqual(8 * 4, image.GetRowSpan(3).Length, "The rows of the image stay readable after the request ended.");
        }

        Assert.IsTrue(image.IsDisposed);
    }
}
