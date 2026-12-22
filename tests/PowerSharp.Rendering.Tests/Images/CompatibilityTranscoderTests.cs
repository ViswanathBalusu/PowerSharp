// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Images;

/// <summary>Pictures of formats that PowerPoint may not display, added through the service of <c>PowerSharp.Rendering</c> (T14.16.03, FR-IMG-383).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-383")]
public sealed class CompatibilityTranscoderTests
{
    // A lossy 33 x 41 file without alpha and a lossy 29 x 19 file with alpha, made by the encoder of a browser.
    private const string LossyWebP =
        "UklGRgoBAABXRUJQVlA4IP4AAACQBwCdASohACkAP5nI22a5MSw+I4oDwDMJbACsMoRzD7z5m4UB8vEdjHcFXJgLfx1QMGepFwmGMbOMUv+MCJmtwTxd9gAA/ujb1IRThuqYJHDKB8MAN8t+DKdmR5" +
        "4sOvq3KESnBtpgLiHGtWcEAbk8At1AyB80ZaUA4FdwSkZbG5T1XqQSKI0AcbdxNqSPdfUNgFYHuneB5nO1faNpuVqewJd7yz8fzLN6UkGdxk/TvqAwRWrFn9nkttTMaeWaFPtLGr+/4dkYA6KPz9Fk" +
        "cHllvl/j96d/XM3AWQFUtQqwBcrQzvjgALsCJxI37XgC7Dry4nmiGZhTEILpiEkEAA==";

    private const string AlphaWebP =
        "UklGRmACAABXRUJQVlA4WAoAAAAQAAAAHAAAEgAAQUxQSIcAAAANgGLb2rLs4g7J3d19AO7SNX/jYQRfJNEYBIvkNE387u6uNSImAECtLcD3PSbI+0/4ZEG79hmffEyQ958AoMhisdwt0aDnj9OGk5" +
        "gWt0sF6zUagPm1LZAGDha+rYh2dcanvw0dbRDY9Ks4p9Kv2adsACTxGrpDFsuQA3YnEFt3TvDqSx/+LwAAVlA4ILIBAABQCACdASodABMAPm0wlEekIqIhKAgAgA2JbADBDoRgDiA9szAGuA3gDeMP" +
        "KIuwCtqc6maWgiWB1716Wzl5qb+19dMLXMmEDtr9w4AA/v92kRZGh/+lh/ho8HQ8OIOj2/8h9Df/nvRTaW2ORCv520p/yM2qpxWTz1JpAkytbr2BNE+V6k60FD012wAW+jwv8ztmijB1RzOH/8r+qg" +
        "fQH/MBG0Fj/GDbattNtyDOqJlyzly7bQOcajjA2acK1/3pTUiK/hqHSh3TTeyIpjxbuIZS0n+9lO/TuF7D7zdkC+jpZq0jUTfnS4qeMkunzjkx0IlejB8Yx939CZeD+O2ggMOg804rGToWbYCstyNn" +
        "xCpLvqqsEtTk06rufAIkJRPK1PMD1um10goIOuge4C81Ur++F/xTwSFNpTfmdfdB9Gd+wQtcnsTvrUXbMB9OWLucv/tMKvasHJKVFJKUZUef7V/zaZzdtnxqrusx6V/8m/LwPmInz9v8sc/6OC3Kjz" +
        "/rJSLouD/FY36HkJl4vZ+wCf6QE3vy4jDRwfPx4zjqP4D/ENvdNJCEO8J533+K/wqfYAAAAA==";

    [TestMethod]
    public void Add_LosslessWebP_IsStoredAsPng()
    {
        using var source = RasterImage.Create(5, 4, PixelFormat.Rgb24);
        source.GetRowSpan(2).Fill(77);
        using var webp = new MemoryStream();
        source.Encode(webp, new WebPEncoderOptions());

        PresentationImage image = Add(webp.ToArray(), out CollectingDiagnosticsSink sink);

        Assert.AreEqual(ImageFormat.Png, image.Format);
        Assert.AreEqual("PS1422", sink.Diagnostics.Single().Code.ToString());
        using var stored = RasterImage.Decode(image.ReadAllBytes().Span);
        Assert.AreEqual(5, stored.Width);
        Assert.AreEqual(77, stored.GetRowSpan(2)[0]);
        Assert.AreEqual(0, stored.GetRowSpan(1)[0]);
    }

    [TestMethod]
    public void Add_LossyWebP_IsStoredAsJpeg()
    {
        PresentationImage image = Add(Convert.FromBase64String(LossyWebP), out CollectingDiagnosticsSink sink);

        Assert.AreEqual(ImageFormat.Jpeg, image.Format);
        Assert.AreEqual("PS1422", sink.Diagnostics.Single().Code.ToString());
        using var stored = RasterImage.Decode(image.ReadAllBytes().Span);
        Assert.AreEqual(33, stored.Width);
        Assert.AreEqual(41, stored.Height);
    }

    [TestMethod]
    public void Add_WebPWithAlpha_IsStoredAsPngFromAStream()
    {
        using var presentation = new Presentation();
        using var data = new MemoryStream(Convert.FromBase64String(AlphaWebP));

        PresentationImage image = presentation.Images.Add(data, new AddImageOptions { Transcoder = Service() });

        Assert.AreEqual(ImageFormat.Png, image.Format);
        Assert.AreEqual(1, presentation.Images.Count);
    }

    [TestMethod]
    public void Add_UndecodableHeic_IsStoredUnchanged()
    {
        // The first box of a HEIF file with the heic brand, and nothing that a decoder could read.
        byte[] heic = [0, 0, 0, 24, .. "ftypheic"u8, 0, 0, 0, 0, .. "mif1heic"u8];

        PresentationImage image = Add(heic, out CollectingDiagnosticsSink sink);

        Assert.AreEqual(ImageFormat.Heic, image.Format);
        Assert.AreEqual("PS1417", sink.Diagnostics.Single().Code.ToString());
        CollectionAssert.AreEqual(heic, image.ReadAllBytes().ToArray());
    }

    [TestMethod]
    public void Add_WithoutTranscodingOrService_KeepsTheBytes()
    {
        using var presentation = new Presentation();
        byte[] data = Convert.FromBase64String(LossyWebP);
        var sink = new CollectingDiagnosticsSink();

        PresentationImage kept = presentation.Images.Add(data, new AddImageOptions(TranscodeForCompatibility: false) { Transcoder = Service() });

        Assert.AreEqual(ImageFormat.WebP, kept.Format);
        Assert.AreEqual(ImageFormat.WebP, presentation.Images.Add(data, new AddImageOptions { Diagnostics = sink }).Format);
        Assert.AreEqual("PS1417", sink.Diagnostics.Single().Code.ToString());
    }

    private static IImageTranscoder Service()
    {
        return RenderingLayoutServices.Default.ImageTranscoder!;
    }

    private static PresentationImage Add(byte[] data, out CollectingDiagnosticsSink sink)
    {
        var presentation = new Presentation();
        sink = new CollectingDiagnosticsSink();
        return presentation.Images.Add(data, new AddImageOptions { Transcoder = Service(), Diagnostics = sink });
    }
}
