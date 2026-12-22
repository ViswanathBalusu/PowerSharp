// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Pictures;

/// <summary>
/// The image part of the cross-presentation importer (T14.10.03, spec 14 FR-IMG-052). The slide copy is made here by hand, as the importer of nodes will make it: every value
/// that holds an image goes through <see cref="ImageImporter"/> before it is assigned to the copy.
/// The save and reload of the case waits for the writer of a whole presentation (T21.22.02).
/// </summary>
[TestClass]
public sealed class ImageImportTests
{
    private static readonly byte[] s_pngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static byte[] Png(int width)
    {
        byte[] data = new byte[33];
        s_pngSignature.CopyTo(data, 0);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(8), 13);
        "IHDR"u8.CopyTo(data.AsSpan(12));
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(16), (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(20), 1);
        data[24] = 8;
        data[25] = 6;
        return data;
    }

    private static byte[] Bytes(PresentationImage image)
    {
        using Stream content = image.OpenRead();
        using var copy = new MemoryStream();
        content.CopyTo(copy);
        return copy.ToArray();
    }

    private static void CopySlide(ImageImporter importer, Slide source, Slide target)
    {
        foreach (Shape shape in source.Shapes.Shapes)
        {
            Shape copy;
            if (shape is PictureFrame frame)
            {
                copy = new PictureFrame { Fill = (PictureFill)importer.Map(frame.Fill) };
                target.Shapes.Shapes.Add(copy);
            }
            else
            {
                var box = (AutoShape)shape;
                var boxCopy = new AutoShape();
                boxCopy.Format.Fill = box.Format.Fill is { } fill ? importer.Map(fill) : null;
                target.Shapes.Shapes.Add(boxCopy);
                if (box.TextBody is { } body)
                {
                    ((ITextBodyOwner)boxCopy).SetTextBody(body.Clone(importer.TextMap));
                }

                copy = boxCopy;
            }

            importer.CopyPreservedUsages(shape, copy);
        }
    }

    [TestMethod]
    public void SlidesCopiedBetweenDecks_ShareOneStoredCopy_AndReadNothingFromTheSourceAfterwards()
    {
        using Presentation target = NewPresentation();
        PresentationImage already = target.Images.Add(Png(1));
        Slide kept = AddSlide(target);
        kept.Shapes.Shapes.Add(new PictureFrame { Fill = new PictureFill(new Blip(already.Reference)) });
        Slide first = AddSlide(target);
        Slide second = AddSlide(target);

        using (Presentation source = NewPresentation())
        {
            Slide slide = AddSlide(source);
            PresentationImage shared = source.Images.Add(Png(1));
            PresentationImage other = source.Images.Add(Png(2));
            var frame = new PictureFrame { Fill = new PictureFill(new Blip(shared.Reference) { Link = new Uri("pictures/a.png", UriKind.Relative) }) };
            slide.Shapes.Shapes.Add(frame);
            source.Images.AddPreservedUsage(other.Reference, frame, "rId9");
            var box = new AutoShape();
            slide.Shapes.Shapes.Add(box);
            box.Format.Fill = new PictureFill(new Blip(other.Reference));
            box.EnsureTextBody().AddParagraph("item").Properties.Bullet = new Bullet.Picture(shared.Reference);

            var importer = new ImageImporter(source, target);
            CopySlide(importer, slide, first);
            CopySlide(new ImageImporter(source, target), slide, second);
        }

        Assert.AreEqual("1,2", string.Join(",", target.Images.Select(static image => (int)image.Info.PixelWidth)), "One stored copy of each image.");
        PresentationImage copied = target.Images.Single(static image => image.Info.PixelWidth == 2);
        CollectionAssert.AreEqual(Png(1), Bytes(already));
        CollectionAssert.AreEqual(Png(2), Bytes(copied), "The source is disposed; the bytes are the target's own.");
        foreach (Slide slide in new[] { first, second })
        {
            var frame = (PictureFrame)slide.Shapes.Shapes[0];
            var box = (AutoShape)slide.Shapes.Shapes[1];
            Assert.AreEqual(already.Reference, frame.Fill.Blip.Image);
            Assert.AreEqual("pictures/a.png", frame.Fill.Blip.Link!.OriginalString);
            Assert.AreEqual(copied.Reference, ((PictureFill)box.Format.Fill!).Blip.Image);
            Assert.AreEqual(already.Reference, ((Bullet.Picture)box.TextBody!.Paragraphs[^1].Properties.Bullet!).Image);
            Assert.AreEqual(copied.Reference, target.Images.GetPreservedImage(frame, "rId9", default));
        }

        Assert.HasCount(5, already.Usages);
        Assert.HasCount(4, copied.Usages);
    }

    [TestMethod]
    public void WithinOnePresentation_AndForAStaleHandle_TheHandleIsLeftAsItIs()
    {
        using Presentation source = NewPresentation();
        using Presentation target = NewPresentation();
        PresentationImage image = source.Images.Add(Png(3));
        var stale = new ImageReference(new PowerSharp.Primitives.Blobs.BlobId(new byte[32]));

        Assert.AreEqual(image.Reference, new ImageImporter(source, source).Map(image.Reference));
        Assert.AreEqual(stale, new ImageImporter(source, target).Map(stale));
        Assert.IsEmpty(target.Images);
    }
}
