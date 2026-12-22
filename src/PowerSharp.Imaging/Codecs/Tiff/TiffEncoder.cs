// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.Tiff;

/// <summary>The TIFF encoder of a single image: classic little-endian TIFF with one IFD (spec 14 FR-IMG-340).</summary>
internal sealed class TiffEncoder : IImageEncoder
{
    /// <inheritdoc />
    public ImageFormat Format => ImageFormat.Tiff;

    /// <inheritdoc />
    public void Encode(RasterImage image, Stream output, EncoderOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(options);
        if (options is not TiffEncoderOptions tiff)
        {
            throw new ArgumentException("The options are not TiffEncoderOptions.", nameof(options));
        }

        var page = TiffPage.Create(image, tiff, null, -1, false, cancellationToken);
        WriteHeader(output, false);
        page.Write(output, 8, 0);
    }

    /// <summary>Writes the header of a classic TIFF file whose first IFD follows it.</summary>
    internal static void WriteHeader(Stream output, bool bigEndian)
    {
        output.Write(bigEndian ? [(byte)'M', (byte)'M', 0, 42, 0, 0, 0, 8] : [(byte)'I', (byte)'I', 42, 0, 8, 0, 0, 0]);
    }
}
