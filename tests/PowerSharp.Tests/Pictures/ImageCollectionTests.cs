// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using PowerSharp.AgentInterface;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Refs;

namespace PowerSharp.Tests.Pictures;

/// <summary>
/// Tests of the image collection, its images and the image handles (T14.01.02). Digests are computed with <see cref="SHA256"/> of the framework, and the
/// images are headers written by hand, because the document core never decodes pixels.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-040")]
[Requirement("FR-IMG-041")]
[Requirement("FR-IMG-042")]
[Requirement("FR-IMG-043")]
[Requirement("FR-IMG-044")]
[Requirement("FR-IMG-045")]
[Requirement("FR-IMG-046")]
[Requirement("FR-IMG-047")]
[Requirement("FR-IMG-048")]
[Requirement("FR-IMG-049")]
[Requirement("FR-IMG-050")]
[Requirement("FR-IMG-051")]
[Requirement("FR-IMG-052")]
[Requirement("IR-IMG-007")]
public sealed class ImageCollectionTests
{
    private static readonly byte[] s_pngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private readonly List<string> _directories = [];

    // ---- Fixtures ----

    // The signature, an 8-bit RGBA IHDR and IEND; the sniffer does not check the CRCs.
    private static byte[] Png(int width, int height)
    {
        byte[] bytes = new byte[8 + 25 + 12];
        s_pngSignature.CopyTo(bytes, 0);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8), 13);
        "IHDR"u8.CopyTo(bytes.AsSpan(12));
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20), height);
        bytes[24] = 8;
        bytes[25] = 6;
        "IEND"u8.CopyTo(bytes.AsSpan(37));
        return bytes;
    }

    private static string Hex(byte[] data)
    {
        return Convert.ToHexStringLower(SHA256.HashData(data));
    }

    private static PictureFrame AddFrame(SlideBase page, PresentationImage image)
    {
        var frame = new PictureFrame { Fill = new PictureFill(new Blip(image.Reference)) };
        page.Shapes.Shapes.Add(frame);
        return frame;
    }

    private static PictureFill FillOf(PresentationImage image)
    {
        return new PictureFill(new Blip(image.Reference));
    }

    private static void AssertImages(Presentation presentation, params PresentationImage[] expected)
    {
        CollectionAssert.AreEqual(expected, presentation.Images.ToArray());
        Assert.HasCount(expected.Length, presentation.Images);
    }

    private string NewFile(string name, byte[] content)
    {
        string directory = Directory.CreateTempSubdirectory("powersharp-images-").FullName;
        string path = Path.Combine(directory, name);
        File.WriteAllBytes(path, content);
        _directories.Add(directory);
        return path;
    }

    [TestCleanup]
    public void DeleteFiles()
    {
        foreach (string directory in _directories)
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    // ---- Add (FR-IMG-041 to FR-IMG-044) ----

    [TestMethod]
    public void Add_StoresTheBytes_AndDescribesTheImage()
    {
        using var presentation = Presentation.Create();
        byte[] png = Png(192, 96);

        PresentationImage image = presentation.Images.Add(png);

        Assert.AreEqual(Hex(png), image.Id.ToString());
        Assert.AreEqual("image:" + Hex(png)[..8], image.Ref);
        Assert.AreEqual(ImageFormat.Png, image.Format);
        Assert.AreEqual("image/png", image.ContentType);
        Assert.AreEqual(png.Length, image.ByteLength);
        Assert.AreEqual(192, image.Info.PixelWidth);
        Assert.AreEqual(96, image.Info.PixelHeight);
        Assert.AreEqual(new Size2D(new Length(1_828_800), new Length(914_400)), image.NaturalSize, "192 px by 96 px at 96 DPI is 2 in by 1 in.");
        Assert.AreEqual(image.Id, image.Reference.Id);
        Assert.IsEmpty(image.Usages);
        AssertImages(presentation, image);
    }

    [TestMethod]
    public void Add_OfEqualBytes_ReturnsTheSameImage_WhateverTheSourceIs()
    {
        using var presentation = Presentation.Create();
        byte[] png = Png(10, 10);
        PresentationImage first = presentation.Images.Add(png);

        Assert.AreSame(first, presentation.Images.Add((byte[])png.Clone()));
        Assert.AreSame(first, presentation.Images.Add(new MemoryStream(png)));
        Assert.AreSame(first, presentation.Images.AddFile(NewFile("a.png", png)));
        Assert.AreSame(first, presentation.Images.AddFile(NewFile("a.png", png), new AddImageOptions(Access: SourceAccess.CopyToTemp)));
        AssertImages(presentation, first);
        Assert.AreEqual(1, presentation.Blobs.Count);
        Assert.AreEqual(0, presentation.Blobs.TemporaryFileCount);
    }

    [TestMethod]
    public void Add_OfAnUnknownFormat_IsRejected_AndAddsNothing()
    {
        using var presentation = Presentation.Create();
        byte[] text = "not an image"u8.ToArray();
        string file = NewFile("looks-like.png", text);
        var hint = new AddImageOptions(FileNameHint: "looks-like.png");

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => presentation.Images.Add(text, hint));
        Assert.AreEqual("PS1404", exception.Code.ToString());
        Assert.ThrowsExactly<UnsupportedFormatException>(() => presentation.Images.Add(ReadOnlyMemory<byte>.Empty));
        Assert.ThrowsExactly<UnsupportedFormatException>(() => presentation.Images.AddFile(file));
        foreach (SourceAccess access in Enum.GetValues<SourceAccess>())
        {
            Assert.ThrowsExactly<UnsupportedFormatException>(() => presentation.Images.Add(new MemoryStream(text), hint with { Access = access }));
            Assert.ThrowsExactly<UnsupportedFormatException>(() => presentation.Images.AddFile(file, hint with { Access = access }));
        }

        Assert.AreEqual(0, presentation.Blobs.Count, "Rejected bytes of a seekable source are not stored.");
        Assert.ThrowsExactly<UnsupportedFormatException>(() => presentation.Images.Add(new ForwardOnlyStream(text), hint));
        Assert.IsEmpty(presentation.Images);
        File.Delete(file);
        Assert.IsFalse(File.Exists(file), "A refused file is not kept open.");
    }

    [TestMethod]
    public void Add_WithoutHeaderValidation_KeepsUnknownData()
    {
        using var presentation = Presentation.Create();
        byte[] text = "not an image"u8.ToArray();

        PresentationImage image = presentation.Images.Add(text, new AddImageOptions(ValidateHeader: false, FileNameHint: "a.png"));

        Assert.AreEqual(ImageFormat.Unknown, image.Format);
        Assert.AreEqual("application/octet-stream", image.ContentType);
        Assert.AreEqual(ImageFormat.Unknown, image.Info.Format);
        Assert.AreEqual(0, image.Info.PixelWidth);
        Assert.IsNull(image.NaturalSize);
        CollectionAssert.AreEqual(text, image.ReadAllBytes().ToArray());
    }

    [TestMethod]
    public void Add_IgnoresTheFileNameHint()
    {
        using var presentation = Presentation.Create();

        Assert.AreEqual(ImageFormat.Png, presentation.Images.Add(Png(1, 1), new AddImageOptions(FileNameHint: "photo.jpg")).Format);
        Assert.AreEqual(ImageFormat.Png, presentation.Images.AddFile(NewFile("photo.jpg", Png(2, 2))).Format);
    }

    [TestMethod]
    public void Add_OfAStream_StartsAtItsPosition_AndLeavesItOpen()
    {
        using var presentation = Presentation.Create();
        byte[] png = Png(30, 20);
        foreach (SourceAccess access in Enum.GetValues<SourceAccess>())
        {
            var stream = new MemoryStream([1, 2, 3, .. png]) { Position = 3 };

            PresentationImage image = presentation.Images.Add(stream, new AddImageOptions(Access: access));

            Assert.AreEqual(Hex(png), image.Id.ToString(), access.ToString());
            Assert.IsTrue(stream.CanRead, access.ToString());
        }
    }

    [TestMethod]
    [DataRow(SourceAccess.LoadIntoMemory, BlobBackingKind.Memory)]
    [DataRow(SourceAccess.CopyToTemp, BlobBackingKind.PackageRange)]
    [DataRow(SourceAccess.KeepOpen, BlobBackingKind.PackageRange)]
    public void Add_HonoursTheSourceAccess(SourceAccess access, BlobBackingKind backing)
    {
        byte[] png = Png(30, 20);
        string path = NewFile("a.png", png);
        using (var presentation = Presentation.Create())
        {
            var options = new AddImageOptions(Access: access);
            PresentationImage fromFile = presentation.Images.AddFile(path, options);
            byte[] other = Png(31, 20);
            var stream = new MemoryStream(other);
            PresentationImage fromStream = presentation.Images.Add(stream, options);

            Assert.IsTrue(presentation.Blobs.TryGetBackingKind(fromFile.Id, out BlobBackingKind kind));
            Assert.AreEqual(backing, kind);
            CollectionAssert.AreEqual(png, fromFile.ReadAllBytes().ToArray());
            Assert.AreEqual(30, fromFile.Info.PixelWidth);
            if (access == SourceAccess.KeepOpen)
            {
                CollectionAssert.AreEqual(other, fromStream.ReadAllBytes().ToArray());
                stream.SetLength(3);
                Assert.ThrowsExactly<CorruptDocumentException>(() => fromStream.ReadAllBytes(), "The bytes are read from the caller's stream.");
            }
            else
            {
                stream.Dispose();
                File.Delete(path);
                CollectionAssert.AreEqual(other, fromStream.ReadAllBytes().ToArray());
                CollectionAssert.AreEqual(png, fromFile.ReadAllBytes().ToArray());
            }
        }

        // Disposing the presentation releases the file.
        File.Delete(path);
    }

    [TestMethod]
    [DataRow(SourceAccess.LoadIntoMemory)]
    [DataRow(SourceAccess.CopyToTemp)]
    [DataRow(SourceAccess.KeepOpen)]
    public void Add_OfAStreamThatCannotSeek_CopiesIt(SourceAccess access)
    {
        using var presentation = Presentation.Create();
        byte[] png = Png(30, 20);
        var stream = new ForwardOnlyStream(png);

        PresentationImage image = presentation.Images.Add(stream, new AddImageOptions(Access: access));
        stream.Dispose();

        Assert.AreEqual(ImageFormat.Png, image.Format);
        CollectionAssert.AreEqual(png, image.ReadAllBytes().ToArray());
    }

    [TestMethod]
    public void AddFile_LetsFileSystemErrorsThrough()
    {
        using var presentation = Presentation.Create();
        string path = NewFile("a.png", Png(1, 1));
        string directory = Path.GetDirectoryName(path)!;
        foreach (SourceAccess access in Enum.GetValues<SourceAccess>())
        {
            var options = new AddImageOptions(Access: access);
            Assert.ThrowsExactly<FileNotFoundException>(() => presentation.Images.AddFile(Path.Combine(directory, "missing.png"), options));
            Assert.ThrowsExactly<UnauthorizedAccessException>(() => presentation.Images.AddFile(directory, options));
        }
    }

    [TestMethod]
    public void Add_ChecksItsArguments()
    {
        using var presentation = Presentation.Create();
        ImageCollection images = presentation.Images;
        var undefined = new AddImageOptions(Access: (SourceAccess)9);

        Assert.ThrowsExactly<ArgumentNullException>(() => images.Add((Stream)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => images.AddFile(null!));
        Assert.ThrowsExactly<ArgumentException>(() => images.AddFile(string.Empty));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => images.Add(Png(1, 1), undefined));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => images.Add(new MemoryStream(Png(1, 1)), undefined));
        Assert.ThrowsExactly<ArgumentException>(() => images.Add(new DeflateStream(new MemoryStream(), CompressionMode.Compress)));
        Assert.IsEmpty(images);
    }

    [TestMethod]
    public void Add_OfAFormatPowerPointMayNotDisplay_WorksWithoutTheProcessingService()
    {
        using var presentation = Presentation.Create();
        byte[] webp = [.. "RIFF"u8, 26, 0, 0, 0, .. "WEBPVP8L"u8, 14, 0, 0, 0, 0x2F, 9, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];

        PresentationImage image = presentation.Images.Add(webp);

        Assert.AreEqual(ImageFormat.WebP, image.Format);
        CollectionAssert.AreEqual(webp, image.ReadAllBytes().ToArray());
    }

    // ---- Bytes and laziness (FR-IMG-050, FR-IMG-051) ----

    [TestMethod]
    public void OpenRead_GivesTheStoredBytes()
    {
        using var presentation = Presentation.Create();
        byte[] png = [.. Png(5, 5), 1, 2, 3];
        PresentationImage image = presentation.Images.Add(png);

        using Stream stream = image.OpenRead();
        var copy = new MemoryStream();
        stream.CopyTo(copy);

        CollectionAssert.AreEqual(png, copy.ToArray());
        Assert.IsFalse(stream.CanWrite);
    }

    [TestMethod]
    public void RegisterLoaded_ReadsNothing_UntilTheHeaderIsAskedFor()
    {
        using var presentation = Presentation.Create();
        byte[] png = [.. Png(40, 30), .. new byte[500_000]];
        BlobId id = presentation.Blobs.AddRange(BlobId.Parse(Hex(png)), () => new MemoryStream(png), 0, png.Length);

        PresentationImage image = presentation.Images.RegisterLoaded(id, "image/x-declared", "/ppt/media/image7.png");
        _ = presentation.Images.RegisterLoaded(id, "image/other", "/ppt/media/image8.png");

        Assert.AreEqual(png.Length, image.ByteLength);
        Assert.AreEqual("image/x-declared", image.ContentType, "The first declared content type is kept.");
        Assert.AreEqual("/ppt/media/image7.png", image.Reference.PartName);
        Assert.AreEqual("/ppt/media/image7.png /ppt/media/image8.png", string.Join(' ', image.SourcePartNames));
        AssertImages(presentation, image);
        Assert.AreEqual(0, presentation.Blobs.Metrics.TotalBytesRead, "Registering reads no payload.");

        Assert.AreEqual(40, image.Info.PixelWidth);
        Assert.AreEqual(ImageFormat.Png, image.Format);
        Assert.IsLessThan(200_000, presentation.Blobs.Metrics.TotalBytesRead, "Only the header is read.");
        Assert.ThrowsExactly<ArgumentException>(() => presentation.Images.RegisterLoaded(BlobId.Compute([1])));
    }

    // ---- References (FR-IMG-045, FR-IMG-046) ----

    [TestMethod]
    public void Ref_ExtendsToTheShortestUniquePrefix_WhenTwoImagesShareEightDigits()
    {
        (byte[] a, byte[] b) = FindCollision();
        string hexA = Hex(a);
        string hexB = Hex(b);
        int digits = 8;
        while (hexA[..digits] == hexB[..digits])
        {
            digits++;
        }

        using var presentation = Presentation.Create();
        ImageCollection images = presentation.Images;
        PresentationImage first = images.Add(a);
        Assert.AreEqual("image:" + hexA[..8], first.Ref);

        PresentationImage second = images.Add(b);

        Assert.IsGreaterThan(8, digits);
        Assert.AreEqual("image:" + hexA[..digits], first.Ref);
        Assert.AreEqual("image:" + hexB[..digits], second.Ref);
        Assert.AreSame(first, images.Find(first.Ref));
        Assert.AreSame(second, images.Find(second.Ref));
        Assert.IsNull(images.Find("image:" + hexA[..8]), "An ambiguous prefix finds nothing.");

        Assert.IsTrue(images.Remove(second));
        Assert.AreEqual("image:" + hexA[..8], first.Ref);
    }

    [TestMethod]
    public void Find_AcceptsHexRefsAndIds()
    {
        using var presentation = Presentation.Create();
        ImageCollection images = presentation.Images;
        byte[] png = Png(10, 10);
        string hex = Hex(png);
        PresentationImage image = images.Add(png);
        _ = images.Add(Png(11, 11));

        Assert.AreSame(image, images.Find(image.Id));
        Assert.AreSame(image, images.Find(hex));
        Assert.AreSame(image, images.Find(hex.ToUpperInvariant()));
        Assert.AreSame(image, images.Find("image:" + hex));
        Assert.AreSame(image, images.Find("image:" + hex[..8]));
        Assert.AreSame(image, images.Find("image:" + hex[..63]));
        foreach (string miss in new[] { string.Empty, "image:", "image:" + hex[..7], hex[..8], "image:" + hex + "0", "image:zzzzzzzz", "IMAGE:" + hex[..8], "slide:" + hex[..8], new string('0', 64) })
        {
            Assert.IsNull(images.Find(miss), miss);
        }

        Assert.IsNull(images.Find(default(BlobId)));
        Assert.IsNull(images.Find(BlobId.Compute([1])));
        Assert.ThrowsExactly<ArgumentNullException>(() => images.Find(null!));
    }

    // ---- Order and usages (FR-IMG-040, FR-IMG-047) ----

    [TestMethod]
    public void Images_AreInFirstReferenceOrder_ThenTheUnusedOnes()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        ImageCollection images = presentation.Images;
        PresentationImage[] all = [.. Enumerable.Range(1, 9).Select(i => images.Add(Png(i, i)))];
        (SlideMaster master, SlideLayout layout) = RefFixtures.AddMasterAndLayout(presentation);
        Slide first = RefFixtures.AddSlide(presentation);
        Slide second = RefFixtures.AddSlide(presentation);

        master.Background.Properties = new BackgroundProperties(FillOf(all[0]));
        _ = AddFrame(layout, all[1]);
        _ = AddFrame(second, all[2]);
        _ = AddFrame(second, all[3]);
        var group = new GroupShape();
        group.Format.Fill = FillOf(all[6]);
        first.Shapes.Shapes.Add(group);
        group.Shapes.Add(new PictureFrame { Fill = FillOf(all[4]) });
        first.Background.Properties = new BackgroundProperties(FillOf(all[3]));

        // Slides in order (background, then shapes in drawing order, groups before their content), layouts, masters, then unused in the order they were added.
        AssertImages(presentation, all[3], all[6], all[4], all[2], all[1], all[0], all[5], all[7], all[8]);
        Assert.AreSame(all[6], images[1]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => images[9]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => images[-1]);
    }

    [TestMethod]
    public void Usages_FollowFramesThatAreAddedAndDeleted()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        PresentationImage image = presentation.Images.Add(Png(10, 10));

        PictureFrame first = AddFrame(slide, image);
        PictureFrame second = AddFrame(slide, image);

        CollectionAssert.AreEqual(
            new[] { new ImageUsage(first, ImageUsageKind.Picture, ImageUsageRole.Image), new ImageUsage(second, ImageUsageKind.Picture, ImageUsageRole.Image) },
            image.Usages.ToArray());

        Assert.IsTrue(slide.Shapes.Shapes.Remove(first));
        Assert.HasCount(1, image.Usages);
        Assert.IsTrue(slide.Shapes.Shapes.Remove(second));
        Assert.IsEmpty(image.Usages);
    }

    [TestMethod]
    public void Usages_CoverEveryHolderOfAFill_AndEveryHandleOfABlip()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        PresentationImage image = presentation.Images.Add(Png(10, 10));
        PictureFill plain = FillOf(image);
        var everything = new PictureFill(new Blip(
            image.Reference,
            svgImage: image.Reference,
            imageLayer: new ImageLayerInfo(image.Reference),
            effects: [new FillOverlayImageEffect(plain, BlendMode.Over)]));
        var overlay = new EffectList(FillOverlay: new FillOverlay(plain, BlendMode.Over));
        slide.Background.Properties = new BackgroundProperties(Fill.None, overlay);
        var frame = new PictureFrame { Fill = everything };
        frame.Format.Fill = plain;
        var box = new AutoShape();
        box.Format.Fill = plain;
        var connector = new Connector();
        connector.Format.Fill = plain;
        foreach (Shape shape in new Shape[] { frame, box, connector })
        {
            slide.Shapes.Shapes.Add(shape);
        }

        CollectionAssert.AreEqual(
            new[]
            {
                new ImageUsage(slide, ImageUsageKind.Background, ImageUsageRole.Image),
                new ImageUsage(frame, ImageUsageKind.Picture, ImageUsageRole.Image),
                new ImageUsage(frame, ImageUsageKind.Picture, ImageUsageRole.Svg),
                new ImageUsage(frame, ImageUsageKind.Picture, ImageUsageRole.LayerOriginal),
                new ImageUsage(frame, ImageUsageKind.Picture, ImageUsageRole.Image),
                new ImageUsage(frame, ImageUsageKind.ShapeFill, ImageUsageRole.Image),
                new ImageUsage(box, ImageUsageKind.ShapeFill, ImageUsageRole.Image),
                new ImageUsage(connector, ImageUsageKind.ShapeFill, ImageUsageRole.Image),
            },
            image.Usages.ToArray());

        PresentationImage other = presentation.Images.Add(Png(20, 20));
        presentation.Images.ReplaceEverywhere(image, other);

        Assert.IsEmpty(image.Usages);
        Assert.HasCount(8, other.Usages);
    }

    [TestMethod]
    public void PreservedUsages_CountWhileTheirNodeBelongsToThePresentation()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        ImageCollection images = presentation.Images;
        PresentationImage image = images.Add(Png(10, 10));
        PresentationImage other = images.Add(Png(20, 20));
        var shape = new AutoShape();
        slide.Shapes.Shapes.Add(shape);

        images.AddPreservedUsage(image.Id, shape, "rId4");
        images.AddPreservedUsage(image.Id, shape, "rId4");

        Assert.AreEqual(new ImageUsage(shape, ImageUsageKind.Preserved, ImageUsageRole.Image, "rId4"), image.Usages.Single());
        Assert.IsFalse(images.Remove(image));

        long version = presentation.Version;
        images.ReplaceEverywhere(image, other);
        Assert.AreEqual(version + 1, presentation.Version);
        Assert.IsEmpty(image.Usages);
        Assert.AreEqual("rId4", other.Usages.Single().RelationshipId);

        slide.Shapes.Shapes.Remove(shape);
        Assert.IsEmpty(other.Usages);
    }

    [TestMethod]
    public void Images_ListAHandleTheModelUses_WhoseBytesThePresentationHolds()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        BlobId held = presentation.Blobs.Add(Png(10, 10));
        var reference = new ImageReference(held);
        Assert.IsFalse(reference.TryResolve(presentation, out _), "Bytes that nothing refers to are not an image.");

        slide.Shapes.Shapes.Add(new PictureFrame { Fill = new PictureFill(new Blip(reference)) });
        var stale = new PictureFrame { Fill = new PictureFill(new Blip(new ImageReference(BlobId.Compute([1])))) };
        slide.Shapes.Shapes.Add(stale);

        AssertImages(presentation, reference.Resolve(presentation));
        Assert.IsNull(stale.NaturalSize);
        Assert.IsFalse(stale.Image!.Value.TryResolve(presentation, out _));
    }

    // ---- Remove (FR-IMG-048) ----

    [TestMethod]
    public void Remove_RefusesAUsedImage_AndMakesHandlesStale()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        using var elsewhere = Presentation.Create();
        Slide slide = RefFixtures.AddSlide(presentation);
        ImageCollection images = presentation.Images;
        PresentationImage image = images.Add(Png(10, 10));
        PictureFrame frame = AddFrame(slide, image);
        ImageReference handle = image.Reference;

        Assert.IsFalse(images.Remove(image));
        Assert.AreSame(image, handle.Resolve(presentation));

        slide.Shapes.Shapes.Remove(frame);
        long version = presentation.Version;
        Assert.IsTrue(images.Remove(image));

        Assert.AreEqual(version, presentation.Version, "An unused image is not part of the document.");
        Assert.IsFalse(handle.TryResolve(presentation, out PresentationImage? resolved));
        Assert.IsNull(resolved);
        Assert.ThrowsExactly<KeyNotFoundException>(() => handle.Resolve(presentation));
        Assert.IsFalse(images.Remove(image), "It is not in the collection any more.");
        Assert.IsFalse(images.Remove(elsewhere.Images.Add(Png(10, 10))));
        Assert.IsEmpty(images);
        Assert.AreSame(image, images.Add(Png(10, 10)), "The same bytes are the same image again.");
        Assert.IsFalse(default(ImageReference).TryResolve(presentation, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => handle.Resolve(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => images.Remove(null!));
    }

    [TestMethod]
    public void RemoveUnused_RemovesExactlyTheUnusedImages()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        ImageCollection images = presentation.Images;
        _ = images.Add(Png(1, 1));
        PresentationImage used = images.Add(Png(2, 2));
        _ = images.Add(Png(3, 3));
        _ = AddFrame(slide, used);

        Assert.AreEqual(2, images.RemoveUnused());
        AssertImages(presentation, used);
        Assert.AreEqual(0, images.RemoveUnused());
    }

    [TestMethod]
    public void Usages_AreCurrentInsideATransaction()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        PresentationImage old = presentation.Images.Add(Png(1, 1));
        PresentationImage next = presentation.Images.Add(Png(2, 2));
        PictureFrame frame = AddFrame(slide, old);

        using (var transaction = DeckTransaction.Begin(presentation))
        {
            presentation.Images.ReplaceEverywhere(old, next);
            Assert.IsEmpty(old.Usages);
            Assert.HasCount(1, next.Usages);
            Assert.IsTrue(transaction.IsReversible);
            transaction.Rollback();
        }

        Assert.AreEqual(old.Id, frame.Image!.Value.Id);
        Assert.HasCount(1, old.Usages);
        Assert.IsEmpty(next.Usages);
    }

    // ---- ReplaceEverywhere (FR-IMG-049) ----

    [TestMethod]
    public void ReplaceEverywhere_IsOneChange_AndKeepsCropsAndEffects()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        Slide second = RefFixtures.AddSlide(presentation);
        ImageCollection images = presentation.Images;
        PresentationImage old = images.Add(Png(10, 10));
        PresentationImage next = images.Add(Png(192, 96));
        PresentationImage bystander = images.Add(Png(30, 30));
        var crop = new RelativeRect(new Ratio(10_000), Ratio.Zero, new Ratio(5_000), Ratio.Zero);
        var blip = new Blip(old.Reference, effects: [new GrayscaleEffect()], svgImage: bystander.Reference);
        var mode = new StretchMode(RelativeRect.None);
        var frame = new PictureFrame { Fill = new PictureFill(blip, crop, mode, 150, true) };
        slide.Shapes.Shapes.Add(frame);
        PictureFrame other = AddFrame(second, old);
        second.Background.Properties = new BackgroundProperties(FillOf(old), shadeToTitle: true);
        PictureFrame untouched = AddFrame(second, bystander);
        PictureFill untouchedFill = untouched.Fill;

        long version = presentation.Version;
        images.ReplaceEverywhere(old, next);

        Assert.AreEqual(version + 1, presentation.Version);
        Assert.AreEqual(new PictureFill(blip with { Image = next.Reference }, crop, mode, 150, true), frame.Fill);
        Assert.AreEqual(next.Id, other.Image!.Value.Id);
        Assert.AreEqual(new BackgroundProperties(FillOf(next), shadeToTitle: true), second.Background.Properties);
        Assert.AreSame(untouchedFill, untouched.Fill);
        Assert.AreEqual(next.NaturalSize, frame.NaturalSize);
        Assert.IsEmpty(old.Usages);
        Assert.HasCount(3, next.Usages);
        AssertImages(presentation, next, bystander, old);

        images.ReplaceEverywhere(old, next);
        images.ReplaceEverywhere(next, next);
        Assert.AreEqual(version + 1, presentation.Version, "Nothing uses the old image, so nothing changes.");
    }

    [TestMethod]
    public void ImagesInsideEffectContainers_AreInUse_AndAreReplaced()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        Slide slide = RefFixtures.AddSlide(presentation);
        ImageCollection images = presentation.Images;
        PresentationImage old = images.Add(Png(10, 10));
        PresentationImage next = images.Add(Png(20, 20));
        PresentationImage textOnly = images.Add(Png(30, 30));

        // The tree names the old image through a blend, a nested container and an overlay; the text of the graph names one more image that the tree does not show.
        static EffectContainer Container(PresentationImage image)
        {
            return new EffectContainer(children:
            [
                new DagContainer(new EffectContainer(children: [new DagBlend(BlendMode.Over, new EffectContainer(children: [new DagFill(FillOf(image))]))])),
                new DagListEffect(new EffectList(FillOverlay: new FillOverlay(FillOf(image), BlendMode.Over))),
                new DagAlphaOutset(new Length(1)),
            ]);
        }

        var source = new EffectDagSource(
            "<a:effectDag/>",
            [new EffectDagRelationship("rId1", old.Reference, null), new EffectDagRelationship("rId2", textOnly.Reference, null), new EffectDagRelationship("rId3", null, null)]);
        slide.Background.Properties = new BackgroundProperties(Fill.None, new EffectDag(Container(old), source, isComplete: false));
        var frame = new PictureFrame { Fill = new PictureFill(new Blip(next.Reference, effects: [new AlphaModulateEffect(Container(old))])) };
        slide.Shapes.Shapes.Add(frame);

        Assert.HasCount(4, old.Usages);
        Assert.HasCount(1, textOnly.Usages);
        Assert.AreEqual(0, images.RemoveUnused());

        images.ReplaceEverywhere(old, next);

        Assert.IsEmpty(old.Usages);
        Assert.HasCount(1, textOnly.Usages);
        var dag = (EffectDag)slide.Background.Properties!.Effects!;
        Assert.AreEqual(Container(next), dag.Root);
        Assert.AreEqual("<a:effectDag/>", dag.Source.Xml);
        Assert.AreEqual(next.Id, dag.Source.Relationships[0].Image!.Value.Id);
        Assert.AreEqual(textOnly.Id, dag.Source.Relationships[1].Image!.Value.Id);
        Assert.AreEqual(new AlphaModulateEffect(Container(next)), ((PictureFill)frame.Fill).Blip.Effects.Single());
    }

    [TestMethod]
    public void ReplaceEverywhere_NeedsTwoImagesOfTheCollection()
    {
        using Presentation presentation = RefFixtures.NewPresentation();
        using var elsewhere = Presentation.Create();
        ImageCollection images = presentation.Images;
        PresentationImage image = images.Add(Png(10, 10));
        PresentationImage foreign = elsewhere.Images.Add(Png(20, 20));
        PresentationImage removed = images.Add(Png(30, 30));
        PictureFrame frame = AddFrame(RefFixtures.AddSlide(presentation), image);
        images.Remove(removed);

        Assert.ThrowsExactly<ArgumentNullException>(() => images.ReplaceEverywhere(null!, image));
        Assert.ThrowsExactly<ArgumentNullException>(() => images.ReplaceEverywhere(image, null!));
        Assert.ThrowsExactly<ArgumentException>(() => images.ReplaceEverywhere(image, foreign));
        Assert.ThrowsExactly<ArgumentException>(() => images.ReplaceEverywhere(foreign, image));
        Assert.ThrowsExactly<ArgumentException>(() => images.ReplaceEverywhere(image, removed));
        Assert.AreEqual(image.Id, frame.Image!.Value.Id);
    }

    // ---- Import and disposal (FR-IMG-052) ----

    [TestMethod]
    public void Import_CopiesTheBytes_OrReusesTheImageThatIsThere()
    {
        using var target = Presentation.Create();
        byte[] png = Png(10, 10);
        PresentationImage copy;
        using (var source = Presentation.Create())
        {
            PresentationImage image = source.Images.Add(png);
            copy = target.Images.Import(image);

            Assert.AreNotSame(image, copy);
            Assert.AreSame(copy, target.Images.Import(image));
            Assert.AreSame(copy, target.Images.Import(copy));
        }

        Assert.AreEqual(Hex(png), copy.Id.ToString());
        CollectionAssert.AreEqual(png, copy.ReadAllBytes().ToArray());
        AssertImages(target, copy);
    }

    [TestMethod]
    public void ADisposedPresentation_RefusesToReadImages()
    {
        var presentation = Presentation.Create();
        PresentationImage image = presentation.Images.Add(Png(10, 10));
        presentation.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => image.OpenRead());
        Assert.ThrowsExactly<ObjectDisposedException>(() => image.Usages);
        Assert.ThrowsExactly<ObjectDisposedException>(() => presentation.Images.Count);
        Assert.ThrowsExactly<ObjectDisposedException>(() => presentation.Images.Add(Png(10, 10)));
    }

    // Two images whose digests share the first 32 bits: about 80,000 digests hold such a pair with even odds. The search is deterministic.
    private static (byte[] First, byte[] Second) FindCollision()
    {
        byte[] data = [.. s_pngSignature, 0, 0, 0, 0];
        var seen = new Dictionary<uint, int>();
        Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
        for (int i = 0; i < 2_000_000; i++)
        {
            BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(8), i);
            SHA256.HashData(data, digest);
            if (!seen.TryAdd(BinaryPrimitives.ReadUInt32BigEndian(digest), i))
            {
                byte[] first = (byte[])data.Clone();
                BinaryPrimitives.WriteInt32BigEndian(first.AsSpan(8), seen[BinaryPrimitives.ReadUInt32BigEndian(digest)]);
                return (first, data);
            }
        }

        throw new InvalidOperationException("No two digests share 32 bits.");
    }

    private sealed class ForwardOnlyStream(byte[] data) : MemoryStream(data)
    {
        public override bool CanSeek => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override long Seek(long offset, SeekOrigin loc)
        {
            throw new NotSupportedException();
        }
    }
}
