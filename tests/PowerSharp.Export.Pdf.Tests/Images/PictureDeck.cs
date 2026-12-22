// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Numerics;
using System.Threading;
using PowerSharp.Export.Pdf.Images;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Images;
using PowerSharp.Imaging;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Pdf.Tests.Images;

/// <summary>Pictures made of real files in a blob store, and documents that draw them.</summary>
internal sealed class PictureDeck : IImageMaterializer, IDisposable
{
    private readonly BlobStore _store = new();

    /// <summary>Gets or sets whether pictures may be decoded.</summary>
    public bool Decoding { get; set; } = true;

    public static byte[] Encode(int width, int height, Func<int, int, (byte R, byte G, byte B, byte A)> pixel, EncoderOptions options)
    {
        using var image = RasterImage.Create(width, height, PixelFormat.Rgba32);
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < width; x++)
            {
                (row[4 * x], row[(4 * x) + 1], row[(4 * x) + 2], row[(4 * x) + 3]) = pixel(x, y);
            }
        }

        using var output = new MemoryStream();
        image.Encode(output, options);
        return output.ToArray();
    }

    public ImageResource Add(byte[] file, ImageFormat format, int width, int height)
    {
        return ImageResource.CreateRaster(_store.Add(file), format, new Size2I(width, height), 96f, 96f, ImageColorSpace.Srgb);
    }

    public ImageResource Png(int width, int height, Func<int, int, (byte R, byte G, byte B, byte A)> pixel)
    {
        return Add(Encode(width, height, pixel, new PngEncoderOptions()), ImageFormat.Png, width, height);
    }

    public MaterializedImage Materialize(ImageResource image, Size2I targetPixelSize, CancellationToken cancellationToken = default)
    {
        return Decoding
            ? new ImageMaterializer(new ImageMaterializerOptions { Blobs = _store }).Materialize(image, targetPixelSize, cancellationToken)
            : throw new InvalidOperationException("The picture was decoded.");
    }

    public PdfDocumentWriterSettings Settings(float? resolution, PdfImageSettings? images = null)
    {
        return ExportedPdf.PlainClassic with
        {
            ImageMaterializer = this,
            ImageResolution = resolution,
            ImageSettings = (images ?? new PdfImageSettings()) with { Files = id => _store.TryGet(id, out IBlobSource? file) ? file : null },
        };
    }

    /// <summary>Exports one page of 200 x 200 points for each matrix, each with the picture drawn once.</summary>
    public byte[] Export(float? resolution, ImageResource image, params Matrix3x2[] transforms)
    {
        var pages = new DisplayList[transforms.Length];
        for (int i = 0; i < pages.Length; i++)
        {
            var builder = new DisplayListBuilder(new SizeF(200, 200));
            builder.DrawImage(builder.AddImage(image), transforms[i], new RectangleF(0, 0, 1, 1));
            pages[i] = builder.Build();
        }

        return ExportedPdf.Export(pages, Settings(resolution));
    }

    public void Dispose()
    {
        _store.Dispose();
    }
}
