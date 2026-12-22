// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Pictures;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Pictures;

/// <summary>
/// Tests of the two places where the document core asks for the image processing service (T14.01.08): <see cref="ImageCollection.AddSvg"/> for the raster fallback of an SVG image, and the picture
/// compression of a save. The service is a fake that records its calls and gives images made by hand. No API saves a whole presentation yet, so the save is the steps that it will run:
/// <see cref="PptxWriter.CreateScope"/>, <see cref="PptxSaveSettings.Create"/> and <see cref="ImagePartWriter.Create"/>, which is where the compression is called.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-077")]
[Requirement("FR-IMG-078")]
[Requirement("FR-IMG-091")]
[Requirement("FR-IMG-092")]
[Requirement("FR-IMG-093")]
[Requirement("FR-IMG-094")]
[Requirement("FR-IMG-131")]
[Requirement("FR-IMG-132")]
[Requirement("FR-IMG-136")]
[Requirement("IR-IMG-005")]
[Requirement("IR-IMG-007")]
public sealed class ImageServiceHookTests
{
    private const string Svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"96\" height=\"48\"><title>caf\u00E9</title></svg>";

    // ---- AddSvg -----------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void AddSvg_WithoutFallbackAndService_GivesATransparentPixelAndReportsPs1413()
    {
        using var presentation = new Presentation();
        var sink = new RecordingDiagnosticsSink();

        SvgImagePair pair = presentation.Images.AddSvg(SvgImage.FromText(Svg), new AddSvgOptions(Diagnostics: new DiagnosticsOptions { Sink = sink }));

        sink.AssertCodes("PS1413");
        Assert.AreEqual(ImageFormat.Svg, pair.Svg.Format);
        Assert.AreEqual(Svg, Encoding.UTF8.GetString(pair.Svg.ReadAllBytes().Span));
        (int width, int height, byte[] pixels) = DecodeRgba(pair.Fallback.ReadAllBytes().ToArray());
        Assert.AreEqual(1, width);
        Assert.AreEqual(1, height);
        CollectionAssert.AreEqual(new byte[4], pixels, "One transparent pixel.");
        Assert.HasCount(2, presentation.Images);
    }

    [TestMethod]
    public void AddSvg_WithoutOptions_NeverFailsForTheMissingService()
    {
        using var presentation = new Presentation();

        Assert.AreEqual(1, presentation.Images.AddSvg(SvgImage.FromText(Svg)).Fallback.Info.PixelWidth);
    }

    [TestMethod]
    public void AddSvg_WithTheService_AsksItOncePerImageForTheIntrinsicSizeTimesTheScale()
    {
        using var presentation = new Presentation();
        var sink = new RecordingDiagnosticsSink();
        var service = new RecordingImageService();
        var options = new AddSvgOptions(Service: service, Diagnostics: new DiagnosticsOptions { Sink = sink });

        SvgImagePair first = presentation.Images.AddSvg(SvgImage.FromText(Svg), options);
        SvgImagePair second = presentation.Images.AddSvg(SvgImage.FromText(Svg), options);

        // 96 by 48 px at 96 DPI, times 2.
        AssertCalls(service, "RenderSvgFallback 192x96");
        Assert.AreSame(first.Svg, service.Images.Single());
        Assert.AreSame(first.Fallback, second.Fallback);
        Assert.AreEqual(192, first.Fallback.Info.PixelWidth);
        sink.AssertNone();
    }

    [TestMethod]
    [DataRow("width=\"0.1\" height=\"0.1\"", 2.0, 1, 1)]
    [DataRow("width=\"4000\" height=\"1000\"", 2.0, 4096, 1024)]
    [DataRow("width=\"100000\" height=\"1\"", 1.0, 4096, 1)]
    [DataRow("width=\"1in\" height=\"0.5in\"", 0.25, 24, 12)]
    [DataRow("viewBox=\"0 0 40 30\"", 1.0, 40, 30)]
    [DataRow("", 1.0, 300, 150)]
    public void AddSvg_FallbackSize_FollowsTheIntrinsicSizeWithinLimits(string attributes, double scale, int width, int height)
    {
        using var presentation = new Presentation();
        var service = new RecordingImageService();

        _ = presentation.Images.AddSvg(SvgImage.FromText("<svg xmlns=\"http://www.w3.org/2000/svg\" " + attributes + "/>"), new AddSvgOptions(FallbackScale: scale, Service: service));

        AssertCalls(service, FormattableString.Invariant($"RenderSvgFallback {width}x{height}"));
    }

    [TestMethod]
    public void AddSvg_WithTheCallersFallback_OrThePlaceholderPolicy_DoesNotAskTheService()
    {
        using var presentation = new Presentation();
        var sink = new RecordingDiagnosticsSink();
        var service = new RecordingImageService();
        var options = new AddSvgOptions(Service: service, Diagnostics: new DiagnosticsOptions { Sink = sink });
        byte[] png = Png(30, 20);

        SvgImagePair placeholder = presentation.Images.AddSvg(SvgImage.FromText(Svg), options with { Policy = SvgFallbackPolicy.Placeholder });
        sink.AssertCodes("PS1413");
        SvgImagePair given = presentation.Images.AddSvg(SvgImage.FromText(Svg), options with { Fallback = png });

        Assert.IsEmpty(service.Calls);
        Assert.AreEqual(1, placeholder.Fallback.Info.PixelWidth);
        CollectionAssert.AreEqual(png, given.Fallback.ReadAllBytes().ToArray());
        Assert.AreSame(placeholder.Svg, given.Svg);
        Assert.AreEqual(given.Fallback.Reference, presentation.Images.CreateBlip(given.Svg).Image);
        Assert.ThrowsExactly<ArgumentException>(() => presentation.Images.AddSvg(SvgImage.FromText(Svg), new AddSvgOptions(Fallback: Encoding.UTF8.GetBytes(Svg))));
    }

    [TestMethod]
    public void AddSvg_WhenTheServiceCannotRender_GivesThePlaceholder()
    {
        using var presentation = new Presentation();
        var sink = new RecordingDiagnosticsSink();
        var options = new AddSvgOptions(Diagnostics: new DiagnosticsOptions { Sink = sink });

        _ = presentation.Images.AddSvg(SvgImage.FromText(Svg), options with { Service = new RecordingImageService { Failure = new CorruptDocumentException(DiagnosticCode.Parse("PS1402"), "damaged") } });
        _ = presentation.Images.AddSvg(SvgImage.FromText(Svg), options with { Service = new RecordingImageService { Result = [1, 2, 3] } });

        sink.AssertCodes("PS1413", "PS1413");

        // A later call that can render replaces the placeholder.
        SvgImagePair pair = presentation.Images.AddSvg(SvgImage.FromText(Svg), options with { Service = new RecordingImageService() });
        Assert.AreEqual(192, pair.Fallback.Info.PixelWidth);
        Assert.AreEqual(pair.Fallback.Reference, presentation.Images.CreateBlip(pair.Svg).Image);
    }

    [TestMethod]
    public void CreateBlip_OfARasterImage_TurnsLocalDpiOff()
    {
        using var presentation = new Presentation();
        using var other = new Presentation();
        PresentationImage image = presentation.Images.Add(Png(3, 2));

        Blip blip = presentation.Images.CreateBlip(image);

        Assert.AreEqual(new Blip(image.Reference, useLocalDpi: false), blip);
        Assert.ThrowsExactly<ArgumentException>(() => other.Images.CreateBlip(image));
        PresentationImage alone = presentation.Images.Add(Encoding.UTF8.GetBytes(Svg));
        Assert.IsNull(presentation.Images.CreateBlip(alone).Image, "An SVG image that was not added as a pair has no fallback.");
        Assert.AreEqual(alone.Reference, presentation.Images.CreateBlip(alone).SvgImage);
    }

    // ---- SvgImage (FR-IMG-094) ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void SvgImage_ReadsUtf8Utf16TheDeclaredEncodingAndSvgz()
    {
        const string Latin = "<?xml version=\"1.0\" encoding=\"iso-8859-1\"?>" + Svg;
        const string Converted = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" + Svg;
        byte[] utf8 = Encoding.UTF8.GetBytes(Svg);

        var plain = SvgImage.FromBytes(utf8);
        CollectionAssert.AreEqual(utf8, plain.Data.ToArray());
        Assert.AreEqual(Svg, plain.Text);
        Assert.AreEqual(new Size2D(new Length(914_400), new Length(457_200)), plain.IntrinsicSize);

        byte[] marked = [0xEF, 0xBB, 0xBF, .. utf8];
        CollectionAssert.AreEqual(marked, SvgImage.FromBytes(marked).Data.ToArray(), "UTF-8 bytes are kept.");
        Assert.AreEqual(Svg, SvgImage.FromBytes(marked).Text);

        foreach (Encoding encoding in new[] { Encoding.Unicode, Encoding.BigEndianUnicode })
        {
            var wide = SvgImage.FromBytes(new byte[][] { encoding.GetPreamble(), encoding.GetBytes(Svg) }.SelectMany(static part => part).ToArray());
            Assert.AreEqual(Svg, wide.Text);
            CollectionAssert.AreEqual(utf8, wide.Data.ToArray());
        }

        var latin = SvgImage.FromBytes(Encoding.Latin1.GetBytes(Latin));
        Assert.AreEqual(Converted, latin.Text);
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(Converted), latin.Data.ToArray());
        Assert.AreEqual(Converted, SvgImage.FromText(Latin).Text);

        using var compressed = new MemoryStream(Gzip(utf8));
        var svgz = SvgImage.FromStream(compressed, new SvgSourceOptions(new Uri("https://example.com/")));
        CollectionAssert.AreEqual(utf8, svgz.Data.ToArray());
        Assert.AreEqual(new Uri("https://example.com/"), svgz.BaseUri);
        Assert.IsNull(svgz.Resolver);
        Assert.IsTrue(compressed.CanRead, "The stream stays open.");
    }

    [TestMethod]
    public void SvgImage_RejectsOtherDataAndDataBeyondTheLimits()
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(Svg);
        byte[] damaged = Gzip(utf8);
        damaged[12] ^= 0xFF;
        Assert.ThrowsExactly<UnsupportedFormatException>(() => SvgImage.FromBytes(ReadOnlyMemory<byte>.Empty));
        Assert.ThrowsExactly<UnsupportedFormatException>(() => SvgImage.FromBytes(Png(1, 1)));
        Assert.ThrowsExactly<UnsupportedFormatException>(() => SvgImage.FromBytes(damaged));
        Assert.ThrowsExactly<UnsupportedFormatException>(() => SvgImage.FromText("<html/>"));
        Assert.ThrowsExactly<ArgumentException>(() => SvgImage.FromText(Svg + "\uD800"));

        var small = new SvgSourceOptions(Limits: ResourceLimits.Server with { MaxXmlPartBytes = 64 });
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => SvgImage.FromBytes(utf8, small));
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => SvgImage.FromBytes(Gzip(utf8), small));
        var input = new SvgSourceOptions(Limits: ResourceLimits.Server with { MaxInputBytes = 64 });
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => SvgImage.FromBytes(utf8, input));
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => SvgImage.FromStream(new MemoryStream(utf8), input));
    }

    // ---- compression on save ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Save_WithCompressionAndNoService_WritesTheImagesAndReportsPs1420Once()
    {
        using var presentation = new Presentation();
        byte[] png = Png(1000, 500);
        byte[] other = Png(800, 400);
        _ = AddPicture(presentation, png, 1, 0.5);
        _ = AddPicture(presentation, other, 1, 0.5);

        using var save = Save.Run(presentation, new PictureCompressionOptions(), service: null);

        save.Sink.AssertCodes("PS1420");
        CollectionAssert.AreEqual(png, save.Content(0));
        CollectionAssert.AreEqual(other, save.Content(1));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Save_WithoutCompression_NeverAsksTheService(bool autoCompress)
    {
        using var presentation = new Presentation();
        presentation.ImageSettings = new ImageSettings { AutoCompressPictures = autoCompress, DefaultTargetPpi = 96 };
        _ = AddPicture(presentation, Png(1000, 500), 1, 0.5);
        var service = new RecordingImageService();

        using var save = Save.Run(presentation, null, service);

        Assert.IsEmpty(service.Calls);
        save.Sink.AssertNone();
    }

    [TestMethod]
    public void Save_WithTheService_AsksItOncePerImage_AndLeavesTheModelAlone()
    {
        using var presentation = new Presentation();
        byte[] png = Png(1000, 500);
        PictureFrame large = AddPicture(presentation, png, 2, 1);
        PictureFrame small = AddPicture(presentation, png, 1, 0.5);
        _ = AddPicture(presentation, Png(90, 45), 1, 0.5);
        var service = new RecordingImageService();

        using var save = Save.Run(presentation, new PictureCompressionOptions(PictureResolution.Ppi150, JpegQuality: 80, ConvertUncompressedToPng: false), service);

        // The larger picture decides: 150 ppi by 2 by 1 inch. The second image has fewer pixels than 150 ppi needs.
        AssertCalls(service, "Downsample 300x150 q80 False");
        save.Sink.AssertNone();
        Assert.AreEqual(300, Width(save.Content(0)));
        Assert.AreEqual(90, Width(save.Content(1)));
        Assert.AreEqual("image/png", save.Images.Entries[0].Part.ContentType);
        Assert.IsNull(save.Images.Entries[0].Part.Source, "The part is not copied from the source package.");
        Assert.AreEqual("screen", save.CompressionState(large));
        Assert.AreEqual("screen", save.CompressionState(small));

        CollectionAssert.AreEqual(png, large.Image!.Value.Resolve(presentation).ReadAllBytes().ToArray());
        Assert.IsNull(large.Fill.Blip.Compression);
        Assert.HasCount(2, presentation.Images);
    }

    [TestMethod]
    [DataRow(PictureResolution.Ppi330, null, null, 330, "hqprint")]
    [DataRow(PictureResolution.Ppi220, null, null, 220, "print")]
    [DataRow(PictureResolution.Ppi150, null, null, 150, "screen")]
    [DataRow(PictureResolution.Ppi96, null, null, 96, "email")]
    [DataRow(PictureResolution.Ppi72, null, null, 72, "email")]
    [DataRow(PictureResolution.Document, null, null, 220, "print")]
    [DataRow(PictureResolution.Document, null, 150, 150, "screen")]
    [DataRow(PictureResolution.Custom, 200, null, 200, "print")]
    [DataRow(PictureResolution.Custom, 36, null, 36, "email")]
    public void Save_Resolution_DecidesThePixelsAndTheCompressionState(PictureResolution resolution, int? custom, int? document, int pixels, string state)
    {
        using var presentation = new Presentation();
        presentation.ImageSettings = new ImageSettings { DefaultTargetPpi = document };
        PictureFrame frame = AddPicture(presentation, Png(1000, 1000), 1, 1);
        var service = new RecordingImageService();

        using var save = Save.Run(presentation, new PictureCompressionOptions(resolution, custom), service);

        AssertCalls(service, FormattableString.Invariant($"Downsample {pixels}x{pixels} q90 True"));
        Assert.AreEqual(state, save.CompressionState(frame));
    }

    [TestMethod]
    public void Save_RequiredSize_CountsTheCropAndTheThreshold()
    {
        using var presentation = new Presentation();
        PictureFrame frame = AddPicture(presentation, Png(1000, 500), 1, 1);
        frame.Fill = frame.Fill with { SourceRect = new RelativeRect(Ratio.FromPercent(25), Ratio.Zero, Ratio.FromPercent(25), Ratio.Zero) };
        var service = new RecordingImageService();

        // Width: ceil(220 / 0.5) = 440 of 1000, height: 220 of 500; both need 44 percent. The cropped areas stay, so the crop counts.
        using (Save.Run(presentation, new PictureCompressionOptions(DeleteCroppedAreas: false), service))
        {
        }

        AssertCalls(service, "Downsample 440x220 q90 True");

        // 0.44 times 2.5 is above 1: the image has less than 2.5 times the pixels that it needs.
        service.Calls.Clear();
        using (Save.Run(presentation, new PictureCompressionOptions(DeleteCroppedAreas: false, ThresholdFactor: 2.5), service))
        {
        }

        Assert.IsEmpty(service.Calls);
    }

    [TestMethod]
    public void Save_LeavesImagesWhoseSizeIsUnknownAndVectorImagesAlone()
    {
        using var presentation = new Presentation();
        Slide slide = AddSlide(presentation);
        PresentationImage image = presentation.Images.Add(Png(1000, 500));
        AddFrame(slide, image, 1, 0.5);
        slide.Shapes.Shapes.Add(new PictureFrame { Fill = new PictureFill(new Blip(image.Reference)) });
        PresentationImage tiled = presentation.Images.Add(Png(900, 500));
        AddFrame(slide, tiled, 1, 0.5).Fill = new PictureFill(new Blip(tiled.Reference), mode: TileMode.Default);
        AddFrame(slide, presentation.Images.Add(Encoding.UTF8.GetBytes(Svg.Replace("96", "9600", StringComparison.Ordinal))), 0.1, 0.1);
        var service = new RecordingImageService();

        using var save = Save.Run(presentation, new PictureCompressionOptions(PictureResolution.Ppi72), service);

        Assert.IsEmpty(service.Calls);
        save.Sink.AssertNone();
    }

    [TestMethod]
    public void Save_WhenTheFormatChanges_TheNewPartTakesItsName()
    {
        using var presentation = new Presentation();
        _ = AddPicture(presentation, Bmp(1000, 500), 1, 0.5);

        using var save = Save.Run(presentation, new PictureCompressionOptions(), new RecordingImageService());

        Assert.AreEqual("/ppt/media/image1.png", save.Images.Entries.Single().Name.Value);
        Assert.AreEqual("image/png", save.Images.Entries.Single().Part.ContentType);
    }

    [TestMethod]
    public void Save_WhenTheServiceGivesNoImage_Fails()
    {
        using var presentation = new Presentation();
        _ = AddPicture(presentation, Png(1000, 500), 1, 0.5);

        Assert.ThrowsExactly<InvalidOperationException>(() => Save.Run(presentation, new PictureCompressionOptions(), new RecordingImageService { Result = [1, 2, 3] }));
    }

    // ---- option records (IR-IMG-005) ------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Options_AreCheckedWhenTheyAreMade()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PictureCompressionOptions(JpegQuality: 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PictureCompressionOptions(JpegQuality: 101));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PictureCompressionOptions(CustomPpi: 35));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PictureCompressionOptions() with { CustomPpi = 1201 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PictureCompressionOptions((PictureResolution)7));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PictureCompressionOptions(ThresholdFactor: 0.5));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PictureCompressionOptions(ThresholdFactor: double.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new AddSvgOptions(FallbackScale: 0.2));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new AddSvgOptions() with { FallbackScale = 8.5 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new AddSvgOptions(Policy: (SvgFallbackPolicy)2));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RecodeOptions(0));

        ArgumentException missing = Assert.ThrowsExactly<ArgumentException>(
            () => new PptxSaveOptions { PictureCompression = new PictureCompressionOptions(PictureResolution.Custom) }.Validate());
        Assert.AreEqual(nameof(PictureCompressionOptions.CustomPpi), missing.ParamName);
        new PptxSaveOptions { PictureCompression = new PictureCompressionOptions(PictureResolution.Custom, 1200) }.Validate();
        Assert.IsNull(new PptxSaveOptions().PictureCompression);
        Assert.IsFalse(new PptxSaveOptions().DiscardImageEditingData);
    }

    // ---- helpers --------------------------------------------------------------------------------------------------------------------------------------

    private static Slide AddSlide(Presentation presentation)
    {
        if (presentation.Slides.Count > 0)
        {
            return presentation.Slides[0];
        }

        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        return slide;
    }

    private static PictureFrame AddPicture(Presentation presentation, byte[] data, double widthInches, double heightInches)
    {
        return AddFrame(AddSlide(presentation), presentation.Images.Add(data), widthInches, heightInches);
    }

    private static PictureFrame AddFrame(Slide slide, PresentationImage image, double widthInches, double heightInches)
    {
        var frame = new PictureFrame { Fill = new PictureFill(new Blip(image.Reference), mode: new StretchMode(RelativeRect.None)) };
        frame.FrameExtent = new Size2D(new Length((long)(widthInches * 914_400)), new Length((long)(heightInches * 914_400)));
        slide.Shapes.Shapes.Add(frame);
        return frame;
    }

    private static void AssertCalls(RecordingImageService service, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, service.Calls);
    }

    private static int Width(byte[] png)
    {
        return BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16));
    }

    // The signature, an 8-bit RGBA IHDR and IEND; the sniffer does not check the CRCs.
    private static byte[] Png(int width, int height)
    {
        byte[] bytes = new byte[8 + 25 + 12];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(bytes, 0);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8), 13);
        "IHDR"u8.CopyTo(bytes.AsSpan(12));
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20), height);
        bytes[24] = 8;
        bytes[25] = 6;
        "IEND"u8.CopyTo(bytes.AsSpan(37));
        return bytes;
    }

    // The file header and a BITMAPINFOHEADER of an uncompressed 24-bit bitmap; the core reads no pixels.
    private static byte[] Bmp(int width, int height)
    {
        byte[] bytes = new byte[58];
        "BM"u8.CopyTo(bytes);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(2), bytes.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(10), 54);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(14), 40);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(18), width);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(22), height);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(26), 1);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(28), 24);
        return bytes;
    }

    private static byte[] Gzip(byte[] data)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            gzip.Write(data);
        }

        return output.ToArray();
    }

    // Decodes an 8-bit RGBA PNG of one row without filters after checking the CRC of every chunk (ISO/IEC 15948 annex D).
    private static (int Width, int Height, byte[] Pixels) DecodeRgba(byte[] png)
    {
        CollectionAssert.AreEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, png[..8]);
        int width = 0;
        int height = 0;
        using var data = new MemoryStream();
        string last = string.Empty;
        for (int at = 8; at < png.Length;)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at));
            last = Encoding.ASCII.GetString(png, at + 4, 4);
            ReadOnlySpan<byte> body = png.AsSpan(at + 8, length);
            Assert.AreEqual(Crc(png.AsSpan(at + 4, length + 4)), BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(at + 8 + length)), last);
            if (last == "IHDR")
            {
                width = BinaryPrimitives.ReadInt32BigEndian(body);
                height = BinaryPrimitives.ReadInt32BigEndian(body[4..]);
                CollectionAssert.AreEqual(new byte[] { 8, 6, 0, 0, 0 }, body[8..].ToArray(), "8-bit RGBA, not interlaced.");
            }
            else if (last == "IDAT")
            {
                data.Write(body);
            }

            at += 12 + length;
        }

        Assert.AreEqual("IEND", last);
        data.Position = 0;
        using var inflate = new ZLibStream(data, CompressionMode.Decompress);
        using var raw = new MemoryStream();
        inflate.CopyTo(raw);
        byte[] rows = raw.ToArray();
        Assert.HasCount(1 + (width * 4), rows);
        Assert.AreEqual(0, rows[0], "No filter.");
        return (width, height, rows[1..]);
    }

    private static uint Crc(ReadOnlySpan<byte> data)
    {
        uint crc = uint.MaxValue;
        foreach (byte value in data)
        {
            crc ^= value;
            for (int i = 0; i < 8; i++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        return ~crc;
    }

    /// <summary>The steps of a save that concern images.</summary>
    private sealed class Save : IDisposable
    {
        private readonly OperationScope _scope;

        private Save(Presentation presentation, SaveOptions options, RecordingDiagnosticsSink sink)
        {
            Sink = sink;
            _scope = PptxWriter.CreateScope(options);
            Images = ImagePartWriter.Create(presentation, new PartNameAllocator(), PptxSaveSettings.Create(presentation, options), _scope);
        }

        public RecordingDiagnosticsSink Sink { get; }

        public ImagePartWriter Images { get; }

        public static Save Run(Presentation presentation, PictureCompressionOptions? compression, IImageProcessingService? service)
        {
            var sink = new RecordingDiagnosticsSink();
            var options = new SaveOptions
            {
                Pptx = new PptxSaveOptions { PictureCompression = compression },
                Layout = new LayoutServices { Images = service },
                Diagnostics = new DiagnosticsOptions { Sink = sink },
            };
            return new Save(presentation, options, sink);
        }

        public byte[] Content(int entry)
        {
            Assert.IsTrue(Images.TryGetContent(Images.Entries[entry].Name, out IBlobSource? content));
            using Stream stream = content.OpenRead();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            Assert.AreEqual(content.Length, copy.Length);
            return copy.ToArray();
        }

        // The cstate attribute that the picture gets in the file.
        public string? CompressionState(PictureFrame frame)
        {
            using var stream = new MemoryStream();
            using (var writer = new PptxXmlWriter(stream, _scope, "/ppt/slides/slide1.xml"))
            {
                var namespaces = new NamespaceOrder("p", "http://schemas.openxmlformats.org/presentationml/2006/main");
                BlipWriter.RegisterNamespaces(namespaces, frame.Fill);
                writer.StartRoot("root", namespaces);
                BlipWriter.WriteBlipFill(writer, frame.Fill, Images.CreateHost(new RelationshipCollection(PartName.Parse("/ppt/slides/slide1.xml"))));
                writer.EndElement();
                writer.Complete();
            }

            var root = System.Xml.Linq.XElement.Parse(Encoding.UTF8.GetString(stream.ToArray()));
            return (string?)root.Descendants(System.Xml.Linq.XName.Get("blip", "http://schemas.openxmlformats.org/drawingml/2006/main")).Single().Attribute("cstate");
        }

        public void Dispose()
        {
            _scope.Dispose();
        }
    }

    /// <summary>A service that records its calls and gives PNG headers of the size it was asked for.</summary>
    private sealed class RecordingImageService : IImageProcessingService
    {
        public List<string> Calls { get; } = [];

        public List<PresentationImage> Images { get; } = [];

        public byte[]? Result { get; init; }

        public Exception? Failure { get; init; }

        public ReadOnlyMemory<byte> RenderSvgFallback(PresentationImage svg, int pixelWidth, int pixelHeight, CancellationToken cancellationToken)
        {
            return Give(svg, pixelWidth, pixelHeight, FormattableString.Invariant($"RenderSvgFallback {pixelWidth}x{pixelHeight}"));
        }

        public ImageInfo ValidateDecodable(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
        {
            throw new InvalidOperationException("Neither path checks an image.");
        }

        public ReadOnlyMemory<byte> CropAndRecode(PresentationImage image, ImagePixelRect visible, RecodeOptions options, CancellationToken cancellationToken)
        {
            throw new InvalidOperationException("Neither path crops an image.");
        }

        public ReadOnlyMemory<byte> Downsample(PresentationImage image, int pixelWidth, int pixelHeight, RecodeOptions options, CancellationToken cancellationToken)
        {
            return Give(image, pixelWidth, pixelHeight, FormattableString.Invariant($"Downsample {pixelWidth}x{pixelHeight} q{options.JpegQuality} {options.ConvertUncompressedToPng}"));
        }

        private byte[] Give(PresentationImage image, int width, int height, string call)
        {
            Calls.Add(call);
            Images.Add(image);
            return Failure is null ? Result ?? Png(width, height) : throw Failure;
        }
    }
}
