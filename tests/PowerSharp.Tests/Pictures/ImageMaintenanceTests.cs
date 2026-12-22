// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using PowerSharp.AgentInterface;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Pictures;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using MinimalPptx = PowerSharp.Testing.Builders.MinimalPptx;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;
using OpcRelationship = PowerSharp.Testing.Builders.OpcRelationship;

namespace PowerSharp.Tests.Pictures;

/// <summary>
/// Tests of extracting, replacing and removing images (T14.10.02, FR-IMG-048 to FR-IMG-050): the stored bytes against the parts of a saved file, reading without a copy of the image,
/// one replacement across fills, bullets and backgrounds as one change, and removals that never take an image that something still uses.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-048")]
[Requirement("FR-IMG-049")]
[Requirement("FR-IMG-050")]
public sealed class ImageMaintenanceTests
{
    private static readonly byte[] s_pngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private readonly List<string> _files = [];

    [TestCleanup]
    public void Cleanup()
    {
        foreach (string file in _files)
        {
            File.Delete(file);
        }
    }

    // ---- Fixtures ----

    // The signature, an 8-bit RGBA IHDR and IEND, then padding that makes the bytes of each image different and the image as long as the test needs.
    private static byte[] Png(int width, int padding = 0)
    {
        byte[] bytes = new byte[8 + 25 + 12 + padding];
        s_pngSignature.CopyTo(bytes, 0);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8), 13);
        "IHDR"u8.CopyTo(bytes.AsSpan(12));
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20), width);
        bytes[24] = 8;
        bytes[25] = 6;
        "IEND"u8.CopyTo(bytes.AsSpan(37));
        for (int i = 0; i < padding; i++)
        {
            bytes[41 + i] = (byte)(i * 31 + width);
        }

        return bytes;
    }

    private static string Hash(ReadOnlySpan<byte> data)
    {
        return Convert.ToHexStringLower(SHA256.HashData(data));
    }

    private static PictureFill FillOf(PresentationImage image)
    {
        return new PictureFill(new Blip(image.Reference));
    }

    // ---- The stored bytes (FR-IMG-050) ----

    [TestMethod]
    public void ExtractedBytes_AreTheBytesOfTheSourceParts_OfAPackageThatIsRead()
    {
        const string ImageType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";
        (string Id, string Part, byte[] Data)[] media =
        [
            ("rId2", "/ppt/media/image1.png", Png(10, 100)),
            ("rId3", "/ppt/media/image2.png", Png(20, 5_000)),
            ("rId4", "/ppt/media/image3.png", Png(30, 700)),
        ];
        OpcBuilder builder = MinimalPptx.CreateBuilder();
        int index = builder.Parts.ToList().FindIndex(static part => part.PartName == MinimalPptx.SlidePartName);
        BuilderPart original = builder.Parts[index];
        var slide = new BuilderPart(original.PartName, original.ContentType, original.Xml!);
        foreach (OpcRelationship relationship in original.Relationships)
        {
            slide.Relationships.Add(relationship);
        }

        foreach ((string id, string part, byte[] data) in media)
        {
            _ = slide.AddRelationship(ImageType, "../media/" + part[(part.LastIndexOf('/') + 1)..], id: id);
            _ = builder.AddPart(part, "image/png", data);
        }

        builder.Parts[index] = slide;
        byte[] bytes = builder.Build();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var package = OpcPackage.Open(new MemoryStream(bytes), PackageReadOptions.Default, scope);
        using var zip = ZipPackageReader.Open(new MemoryStream(bytes), scope);
        var graph = PartGraph.Build(package, scope);
        Packaging.Opc.OpcPart slidePart = graph.GetNode(PartName.Parse(MinimalPptx.SlidePartName))!.Part;
        using var presentation = new Presentation();
        var registrar = new BinaryPartRegistrar(presentation.Blobs, scope, PackagePartRanges.FromZip(zip, () => new MemoryStream(bytes)));
        _ = registrar.Register(PartDispatcher.DispatchAll(graph, scope));
        var images = new ImagePartReader(presentation, registrar, scope.Diagnostics);
        RelationshipBlipHost host = images.CreateHost(slidePart.Relationships);

        foreach ((string id, string part, byte[] data) in media)
        {
            Assert.IsTrue(host.TryGetImage(host.GetRelationship(id)!, out ImageReference reference));
            Assert.IsTrue(reference.TryResolve(presentation, out PresentationImage? image), part);
            Assert.AreEqual(part, Assert.ContainsSingle(image.SourcePartNames));
            CollectionAssert.AreEqual(data, image.ReadAllBytes().ToArray(), part);
            using Stream stream = image.OpenRead();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            CollectionAssert.AreEqual(data, copy.ToArray(), part);
            Assert.AreEqual(Hash(data), image.Id.ToString());
            Assert.AreEqual(data.Length, image.ByteLength);
        }
    }
    [TestMethod]
    public void OpenRead_OfAnImageInMemory_SharesTheBytes_AndReadAllBytesCopiesNothing()
    {
        using Presentation presentation = NewPresentation();
        byte[] bytes = Png(5, 4 * 1024 * 1024);
        PresentationImage image = presentation.Images.Add(bytes);

        long before = GC.GetAllocatedBytesForCurrentThread();
        long read = presentation.Blobs.Metrics.TotalBytesRead;
        using (Stream stream = image.OpenRead())
        {
            byte[] head = new byte[16];
            stream.ReadExactly(head);
            CollectionAssert.AreEqual(bytes.AsSpan(0, 16).ToArray(), head);
            Assert.IsTrue(stream.CanSeek);
            Assert.IsFalse(stream.CanWrite);
        }

        Assert.IsLessThan(1024 * 1024, GC.GetAllocatedBytesForCurrentThread() - before, "No copy of an 4 MiB image.");
        Assert.AreEqual(16, presentation.Blobs.Metrics.TotalBytesRead - read, "Only what was read is counted.");

        ReadOnlyMemory<byte> first = image.ReadAllBytes();
        ReadOnlyMemory<byte> second = image.ReadAllBytes();
        Assert.IsTrue(MemoryMarshal.TryGetArray(first, out ArraySegment<byte> segment));
        Assert.IsTrue(MemoryMarshal.TryGetArray(second, out ArraySegment<byte> again));
        Assert.AreSame(segment.Array, again.Array, "The bytes of the store are handed out, not copied.");
        Assert.AreEqual(bytes.Length, first.Length);
    }

    [TestMethod]
    public void OpenRead_OfAnImageThatStaysInItsFile_ReadsFromTheFile_AndCopiesNothing()
    {
        string path = Path.Combine(Path.GetTempPath(), "powersharp-" + Guid.NewGuid().ToString("N") + ".png");
        _files.Add(path);
        byte[] bytes = Png(6, 4 * 1024 * 1024);
        File.WriteAllBytes(path, bytes);
        using Presentation presentation = NewPresentation();
        PresentationImage image = presentation.Images.AddFile(path, new AddImageOptions(Access: SourceAccess.KeepOpen));

        long before = GC.GetAllocatedBytesForCurrentThread();
        long read = presentation.Blobs.Metrics.TotalBytesRead;
        using (Stream stream = image.OpenRead())
        {
            stream.Seek(-16, SeekOrigin.End);
            byte[] tail = new byte[16];
            stream.ReadExactly(tail);
            CollectionAssert.AreEqual(bytes.AsSpan(bytes.Length - 16).ToArray(), tail);
        }

        Assert.IsLessThan(1024 * 1024, GC.GetAllocatedBytesForCurrentThread() - before, "No copy of an 4 MiB image.");
        Assert.AreEqual(16, presentation.Blobs.Metrics.TotalBytesRead - read);
        Assert.AreEqual(bytes.Length, image.ByteLength);
    }

    // ---- ReplaceEverywhere (FR-IMG-049) ----

    [TestMethod]
    public void ReplaceEverywhere_RetargetsFillsBulletsAndBackgrounds_AsOneChange_AndOneUndoStep()
    {
        using Presentation presentation = NewPresentation();
        (SlideMaster master, SlideLayout layout) = AddMasterAndLayout(presentation);
        Slide slide = AddSlide(presentation);
        PresentationImage old = presentation.Images.Add(Png(10));
        PresentationImage next = presentation.Images.Add(Png(20));
        PresentationImage bystander = presentation.Images.Add(Png(30));
        var crop = new RelativeRect(new Ratio(10_000), Ratio.Zero, Ratio.Zero, Ratio.Zero);
        var frame = new PictureFrame { Fill = new PictureFill(new Blip(old.Reference, effects: [new GrayscaleEffect()]), crop, new StretchMode(RelativeRect.None), 150, true) };
        slide.Shapes.Shapes.Add(frame);
        var box = new AutoShape();
        slide.Shapes.Shapes.Add(box);
        box.Format.Fill = FillOf(old);
        object kept = new();
        Paragraph bulleted = box.EnsureTextBody().AddParagraph("x");
        bulleted.Properties.Bullet = new Bullet.Picture(old.Reference) { FormatState = kept };
        var placeholder = new AutoShape();
        master.Shapes.Shapes.Add(placeholder);
        placeholder.EnsureTextBody().ListStyle.GetOrCreateLevel(0).Bullet = new Bullet.Picture(old.Reference);
        layout.Background.Properties = new BackgroundProperties(FillOf(old));
        var untouched = new PictureFrame { Fill = FillOf(bystander) };
        slide.Shapes.Shapes.Add(untouched);
        PictureFill untouchedFill = untouched.Fill;
        Assert.HasCount(5, old.Usages);

        using (var transaction = DeckTransaction.Begin(presentation))
        {
            presentation.Images.ReplaceEverywhere(old, next);

            Assert.IsTrue(transaction.IsReversible);
            Assert.IsEmpty(old.Usages, "The old image is left without usages.");
            Assert.HasCount(5, next.Usages);
            Assert.AreEqual(new PictureFill(new Blip(next.Reference, effects: [new GrayscaleEffect()]), crop, new StretchMode(RelativeRect.None), 150, true), frame.Fill, "Crop, mode, DPI and effects are kept.");
            Assert.AreEqual(next.Reference, ((PictureFill)box.Format.Fill!).Blip.Image);
            Assert.AreSame(kept, ((Bullet.Picture)bulleted.Properties.Bullet!).FormatState);
            Assert.AreEqual(next.Reference, ((Bullet.Picture)bulleted.Properties.Bullet!).Image);
            Assert.AreEqual(next.Reference, ((Bullet.Picture)placeholder.TextBody!.ListStyle.GetLevel(0)!.Bullet!).Image);
            Assert.AreEqual(next.Reference, ((PictureFill)layout.Background.Properties!.Fill).Blip.Image);
            Assert.AreSame(untouchedFill, untouched.Fill);
            transaction.Rollback();
        }

        Assert.HasCount(5, old.Usages);
        Assert.IsEmpty(next.Usages);
        Assert.AreEqual(old.Reference, ((Bullet.Picture)bulleted.Properties.Bullet!).Image);

        long version = presentation.Version;
        presentation.Images.ReplaceEverywhere(old, next);

        Assert.AreEqual(version + 1, presentation.Version, "Fills, bullets and backgrounds are one change.");
        Assert.IsEmpty(old.Usages);
        Assert.AreEqual(1, presentation.Images.RemoveUnused(), "Now the old image is the only one nothing uses.");
        CollectionAssert.AreEqual(new[] { next, bystander }, presentation.Images.ToArray());
    }

    // ---- Remove and RemoveUnused (FR-IMG-048) ----

    [TestMethod]
    public void Remove_AndRemoveUnused_NeverTakeAnImageThatAnythingStillUses()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        ImageCollection images = presentation.Images;
        PresentationImage onFrame = images.Add(Png(1));
        PresentationImage onBackground = images.Add(Png(2));
        PresentationImage onBullet = images.Add(Png(3));
        PresentationImage onPreserved = images.Add(Png(4));
        PresentationImage onPreservedBullet = images.Add(Png(5));
        PresentationImage[] unused = [images.Add(Png(6)), images.Add(Png(7))];
        var frame = new PictureFrame { Fill = FillOf(onFrame) };
        slide.Shapes.Shapes.Add(frame);
        slide.Background.Properties = new BackgroundProperties(FillOf(onBackground));
        var box = new AutoShape();
        slide.Shapes.Shapes.Add(box);
        Paragraph paragraph = box.EnsureTextBody().AddParagraph("x");
        paragraph.Properties.Bullet = new Bullet.Picture(onBullet.Reference);
        images.AddPreservedUsage(onPreserved.Reference, frame, "rId7");
        images.AddPreservedUsage(onPreservedBullet.Reference, paragraph.Properties, "rId8");

        foreach (PresentationImage used in new[] { onFrame, onBackground, onBullet, onPreserved, onPreservedBullet })
        {
            Assert.IsFalse(images.Remove(used), used.Ref);
        }

        Assert.AreEqual(2, images.RemoveUnused(), "The count is the number of images that nothing used.");
        Assert.AreEqual(0, images.RemoveUnused());
        CollectionAssert.AreEqual(new[] { onBackground, onFrame, onPreserved, onBullet, onPreservedBullet }, images.ToArray());
        foreach (PresentationImage image in unused)
        {
            Assert.IsFalse(image.Reference.TryResolve(presentation, out _));
        }
    }

    [TestMethod]
    public void ARemovedImage_ComesBack_WithItsBytes_WhenTheUndoGivesItsUseBack()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        byte[] bytes = Png(9, 300);
        PresentationImage old = presentation.Images.Add(bytes);
        PresentationImage next = presentation.Images.Add(Png(10));
        PictureFrame frame = new() { Fill = FillOf(old) };
        slide.Shapes.Shapes.Add(frame);

        using (var transaction = DeckTransaction.Begin(presentation))
        {
            presentation.Images.ReplaceEverywhere(old, next);
            Assert.AreEqual(1, presentation.Images.RemoveUnused());
            Assert.IsFalse(old.Reference.TryResolve(presentation, out _));
            CollectionAssert.AreEqual(bytes, old.ReadAllBytes().ToArray(), "The bytes stay in the store after the removal.");

            transaction.Rollback();
        }

        Assert.AreEqual(old.Reference, frame.Fill.Blip.Image);
        Assert.IsTrue(old.Reference.TryResolve(presentation, out PresentationImage? back));
        Assert.AreSame(old, back);
        CollectionAssert.AreEqual(new[] { old, next }, presentation.Images.ToArray());
        CollectionAssert.AreEqual(bytes, old.ReadAllBytes().ToArray());
        Assert.IsFalse(presentation.Images.Remove(old));
    }
}
