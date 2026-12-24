// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Diagnostics;
using PowerSharp.Formats;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Pictures;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tests.Pictures;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>Tests of <see cref="BlipStoreWriter"/> (T22.20.03, FR-PPT-325, FR-PPT-326): each picture once, its name and form, and the pictures that need a conversion.</summary>
[TestClass]
public sealed class BlipStoreWriterTests
{
    private const string Svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"96\" height=\"48\"><rect width=\"96\" height=\"48\"/></svg>";

    [TestMethod]
    public void Write_PictureUsedThreeTimes_IsInTheFileOnce()
    {
        using Presentation presentation = CreateSlide(out Slide slide);
        byte[] first = PictureDeck.Png(40, 30);
        byte[] second = PictureDeck.Jpeg(60, 20, 1);
        PresentationImage image = presentation.Images.Add(first);
        _ = slide.Shapes.Shapes.AddPicture(image.Reference);
        _ = slide.Shapes.Shapes.AddPicture(image.Reference);
        _ = slide.Shapes.Shapes.AddPicture(presentation.Images.Add(second).Reference);
        slide.Shapes.Shapes.AddAutoShape(PresetShape.Ellipse, PictureDeck.Box(0, 0, 900_000, 900_000)).Format.Fill = Fill.Picture(image.Reference);

        var written = WrittenPpt.Write(presentation);

        WrittenRecord[] entries = Entries(written);
        Assert.HasCount(2, entries);
        WrittenRecord.AreEqual(entries.Select(static entry => entry.Number(24)), 3u, 1u);
        WrittenRecord.AreEqual(entries.Select(static entry => (int)entry.Body[0]), 6, 5);
        Assert.AreEqual(0u, entries[0].Number(28));
        Assert.AreEqual(entries[0].Number(20), entries[1].Number(28));
        Assert.AreEqual(8u + 17 + (uint)first.Length, entries[0].Number(20));

        PictureFrame[] pictures = [.. written.Presentation.Slides[0].Shapes.Shapes.OfType<PictureFrame>()];
        CollectionAssert.AreEqual(first, Bytes(written.Presentation, pictures[0].Image));
        Assert.AreEqual(pictures[0].Image!.Value.Id, pictures[1].Image!.Value.Id);
        CollectionAssert.AreEqual(second, Bytes(written.Presentation, pictures[2].Image));
        var fill = (PictureFill)((AutoShape)written.Presentation.Slides[0].Shapes.Shapes[3]).Format.Fill!;
        Assert.AreEqual(pictures[0].Image!.Value.Id, fill.Blip.Image!.Value.Id);
    }

    [TestMethod]
    public void Write_Bitmap_LosesItsFileHeader()
    {
        using Presentation presentation = CreateSlide(out Slide slide);
        byte[] bitmap = CreateBitmap();
        _ = slide.Shapes.Shapes.AddPicture(presentation.Images.Add(bitmap).Reference);

        var written = WrittenPpt.Write(presentation);

        Assert.AreEqual(7, Entries(written)[0].Body[0]);
        Assert.AreEqual(8u + 17 + (uint)bitmap.Length - 14, Entries(written)[0].Number(20));
        CollectionAssert.AreEqual(bitmap, Bytes(written.Presentation, ((PictureFrame)written.Presentation.Slides[0].Shapes.Shapes[0]).Image));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Write_Metafile_IsCompressedWhenAsked(bool compress)
    {
        using Presentation presentation = PptCorpus.Load("ppt-pictures");
        var options = new PptSaveOptions { CompressMetafiles = compress };

        var written = WrittenPpt.Write(presentation, options);

        // The EMF and WMF files of PowerPoint come back byte for byte, with the size that they had.
        PictureFrame[] before = [.. Metafiles(presentation)];
        PictureFrame[] after = [.. Metafiles(written.Presentation)];
        Assert.IsNotEmpty(before);
        Assert.HasCount(before.Length, after);
        for (int i = 0; i < before.Length; i++)
        {
            CollectionAssert.AreEqual(Bytes(presentation, before[i].Image), Bytes(written.Presentation, after[i].Image));
            Assert.AreEqual(before[i].Image!.Value.ContentType, after[i].Image!.Value.ContentType);
        }

        long length = Entries(written).Where(static entry => entry.Body[0] is 2 or 3).Sum(static entry => (long)entry.Number(20));
        long plain = before.Select(static frame => frame.Image).Distinct().Sum(image => (long)Bytes(presentation, image).Length);
        Assert.AreEqual(compress, length < plain);

        static IEnumerable<PictureFrame> Metafiles(Presentation deck)
        {
            return deck.Slides.SelectMany(static slide => slide.Shapes.Shapes).OfType<PictureFrame>().Where(static frame => frame.Image?.ContentType is "image/x-emf" or "image/x-wmf");
        }
    }

    [TestMethod]
    public void Write_Svg_BecomesPngThroughTheService()
    {
        using Presentation presentation = CreateSlide(out Slide slide);
        _ = slide.Shapes.Shapes.AddPicture(presentation.Images.Add(Encoding.UTF8.GetBytes(Svg)).Reference);
        var service = new Renderer();

        (WrittenPpt written, string[] codes) = Write(presentation, new LayoutServices { Images = service });

        WrittenRecord.AreEqual(codes, "PS2255");
        Assert.AreEqual((192, 96), service.Size);
        Assert.AreEqual("image/png", ((PictureFrame)written.Presentation.Slides[0].Shapes.Shapes[0]).Image!.Value.ContentType);
        Assert.AreEqual(6, Entries(written)[0].Body[0]);
    }

    [TestMethod]
    public void Write_Gif_BecomesPngThroughTheTranscoder()
    {
        using Presentation presentation = CreateSlide(out Slide slide);
        byte[] gif = [.. "GIF89a"u8, 4, 0, 3, 0, 0, 0, 0, 0x3B];
        _ = slide.Shapes.Shapes.AddPicture(presentation.Images.Add(gif).Reference);
        _ = slide.Shapes.Shapes.AddPicture(presentation.Images.Add(gif).Reference);

        (WrittenPpt written, string[] codes) = Write(presentation, new LayoutServices { ImageTranscoder = new Transcoder() });

        WrittenRecord.AreEqual(codes, "PS2255");
        Assert.HasCount(1, Entries(written));
        CollectionAssert.AreEqual(PictureDeck.Png(4, 3), Bytes(written.Presentation, ((PictureFrame)written.Presentation.Slides[0].Shapes.Shapes[1]).Image));
    }

    [TestMethod]
    public void Write_SvgWithoutAService_IsReportedAndTheShapeStays()
    {
        using Presentation presentation = CreateSlide(out Slide slide);
        _ = slide.Shapes.Shapes.AddPicture(presentation.Images.Add(Encoding.UTF8.GetBytes(Svg)).Reference);

        var written = WrittenPpt.Write(presentation);

        WrittenRecord.AreEqual(written.WriteCodes, "PS0102");
        Assert.HasCount(1, written.Presentation.Slides[0].Shapes.Shapes);
    }

    [TestMethod]
    public void Write_PictureOfABullet_IsReadBack()
    {
        using Presentation presentation = CreateSlide(out Slide slide);
        byte[] png = PictureDeck.Png(9, 9);
        AutoShape box = slide.Shapes.Shapes.AddTextBox(PictureDeck.Box(0, 0, 3_000_000, 900_000), "One\nTwo");
        foreach (Paragraph paragraph in box.TextBody!.Paragraphs)
        {
            paragraph.Properties.Bullet = new Bullet.Picture(presentation.Images.Add(png).Reference);
        }

        var written = WrittenPpt.Write(presentation);

        Assert.HasCount(1, written.Document.Tag("___PPT9").First(static record => record.Type == RecordType.BlipCollection9).Children);
        foreach (Paragraph paragraph in ((AutoShape)written.Presentation.Slides[0].Shapes.Shapes[0]).TextBody!.Paragraphs)
        {
            CollectionAssert.AreEqual(png, Bytes(written.Presentation, ((Bullet.Picture)paragraph.Properties.Bullet!).Image));
        }
    }

    [TestMethod]
    public void CreatePatternPng_EveryPattern_IsRecognized()
    {
        foreach (PresetPattern pattern in Enum.GetValues<PresetPattern>())
        {
            if (PatternMasks.Find(pattern) is { } mask)
            {
                Assert.IsTrue(PatternBitmap.TryReadPng(BlipStoreWriter.CreatePatternPng(mask.Foreground), out ulong read), pattern.ToString());
                Assert.AreEqual(mask.Foreground, read, pattern.ToString());
            }
        }

        using Presentation presentation = CreateSlide(out Slide slide);
        slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, PictureDeck.Box(0, 0, 900_000, 900_000)).Format.Fill =
            Fill.Pattern(PresetPattern.Percent50, ColorSpec.FromSrgb(1, 2, 3), ColorSpec.FromSrgb(4, 5, 6));
        Assert.HasCount(1, Entries(WrittenPpt.Write(presentation)));
    }

    private static (WrittenPpt Written, string[] Codes) Write(Presentation presentation, LayoutServices services)
    {
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var options = new PptSaveOptions();
        var written = WrittenPpt.Write(presentation, options, new PptDrawingStage(presentation, options, scope, services));
        return (written, [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)]);
    }

    private static Presentation CreateSlide(out Slide slide)
    {
        var presentation = Presentation.Create();
        slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        slide.Shapes.Shapes.Clear();
        return presentation;
    }

    private static WrittenRecord[] Entries(WrittenPpt written)
    {
        return [.. written.Document[RecordType.DrawingGroup].All.Where(static record => record.Type == RecordType.OfficeArtFBSE)];
    }

    private static byte[] Bytes(Presentation presentation, ImageReference? image)
    {
        return presentation.Images.FindForUse(image!.Value)!.ReadAllBytes().ToArray();
    }

    // Two pixels of 24 bits.
    private static byte[] CreateBitmap()
    {
        byte[] bitmap = new byte[14 + 40 + 8];
        using var writer = new BinaryWriter(new MemoryStream(bitmap));
        writer.Write("BM"u8);
        writer.Write(bitmap.Length);
        writer.Write(0);
        writer.Write(54);
        writer.Write(40);
        writer.Write(2);
        writer.Write(1);
        writer.Write((short)1);
        writer.Write((short)24);
        writer.Write(0);
        writer.Write(8);
        return bitmap;
    }

    private sealed class Transcoder : IImageTranscoder
    {
        public ReadOnlyMemory<byte>? Transcode(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
        {
            return PictureDeck.Png(4, 3);
        }

        public ReadOnlyMemory<byte>? Reorient(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
        {
            return null;
        }
    }

    private sealed class Renderer : IImageProcessingService
    {
        public (int Width, int Height) Size { get; private set; }

        public ReadOnlyMemory<byte> RenderSvgFallback(PresentationImage svg, int pixelWidth, int pixelHeight, CancellationToken cancellationToken)
        {
            Size = (pixelWidth, pixelHeight);
            return PictureDeck.Png(pixelWidth, pixelHeight);
        }

        public ImageInfo ValidateDecodable(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public ReadOnlyMemory<byte> CropAndRecode(PresentationImage image, ImagePixelRect visible, RecodeOptions options, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public ReadOnlyMemory<byte> Downsample(PresentationImage image, int pixelWidth, int pixelHeight, RecodeOptions options, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }
    }
}
