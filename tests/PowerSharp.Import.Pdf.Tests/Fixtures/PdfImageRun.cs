// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using PowerSharp.Imaging;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Images;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Import.Pdf.Tests.Fixtures;

/// <summary>A page with image XObjects, whose objects start at 5 and which are named I5, I6 and so on.</summary>
internal sealed class PdfImageRun : IDisposable
{
    public PdfImageRun(string content, PdfImportLimits? limits, params (string Text, byte[]? Data)[] objects)
    {
        string names = string.Concat(objects.Select(static (_, index) => $"/I{index + 5} {index + 5} 0 R "));
        Content = new PdfContentRun(content, $"/XObject << {names} >>", limits, objects);
        Images = new ImageStore(Content.Document.Document, Content.Interpreter.Spaces, Blobs);
    }

    public PdfContentRun Content { get; }

    public BlobStore Blobs { get; } = new();

    public ImageStore Images { get; }

    public ImageMark Mark(int index = 0)
    {
        return Content.Page.Marks.OfType<ImageMark>().ElementAt(index);
    }

    public StoredImage Store(int index = 0)
    {
        StoredImage? image = Images.Store(Mark(index));
        Assert.IsNotNull(image);
        return image;
    }

    public byte[] File(StoredImage image)
    {
        using Stream stream = Blobs.Get(image.Blob).OpenRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    /// <summary>Writes the pixels of an image as RRGGBBAA, rows separated by a slash.</summary>
    public string Pixels(StoredImage image)
    {
        using var decoded = RasterImage.Decode(File(image), new DecodeOptions { PreferredFormat = PixelFormat.Rgba32 });
        return string.Join('/', Enumerable.Range(0, decoded.Height).Select(y =>
            string.Join(' ', decoded.GetRowSpan(y)[..(decoded.Width * 4)].ToArray().Chunk(4).Select(Convert.ToHexString))));
    }

    /// <summary>Stores the only image of a page and writes its pixels.</summary>
    public static string PixelsOf(string entries, byte[] data, params (string Text, byte[]? Data)[] more)
    {
        using var run = new PdfImageRun("/I5 Do", null, [($"<< /Subtype /Image {entries} >>", data), .. more]);
        string pixels = run.Pixels(run.Store());
        run.Content.AssertReported();
        return pixels;
    }

    public void Dispose()
    {
        Blobs.Dispose();
        Content.Dispose();
    }
}
