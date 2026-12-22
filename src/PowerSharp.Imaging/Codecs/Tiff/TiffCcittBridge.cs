// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Imaging.Codecs.Ccitt;

namespace PowerSharp.Imaging.Codecs.Tiff;

/// <summary>Maps the CCITT compressions of TIFF to <see cref="CcittFax"/> (FR-IMG-350).</summary>
internal static class TiffCcittBridge
{
    /// <summary>The parameters of a strip or tile of a compression 2, 3 or 4.</summary>
    internal static CcittFaxParameters Parameters(int compression, int columns, int rows, uint t4Options, bool leastSignificantBitFirst)
    {
        bool group3 = compression == TiffTags.CompressionGroup3;
        return new CcittFaxParameters(
            K: compression == TiffTags.CompressionGroup4 ? -1 : group3 && (t4Options & 1) != 0 ? 1 : 0,
            Columns: columns,
            Rows: rows,
            EncodedByteAlign: group3 && (t4Options & 4) != 0,
            EndOfBlock: compression == TiffTags.CompressionGroup4,
            EndOfLine: group3,
            ByteAlignedRowsWithoutEol: compression == TiffTags.CompressionCcittRle,
            LeastSignificantBitFirst: leastSignificantBitFirst);
    }

    /// <summary>Encodes rows of which a set bit is white, as an Indexed1 image holds them, as one strip.</summary>
    internal static void Encode(RasterImage image, int firstRow, int rows, int compression, Stream output, CancellationToken cancellationToken)
    {
        int stride = (image.Width + 7) / 8;
        byte[] black = new byte[checked(stride * rows)];
        for (int y = 0; y < rows; y++)
        {
            ReadOnlySpan<byte> row = image.GetRowSpan(firstRow + y)[..stride];
            Span<byte> target = black.AsSpan(y * stride, stride);
            for (int i = 0; i < stride; i++)
            {
                target[i] = (byte)~row[i];
            }
        }

        CcittFaxParameters parameters = Parameters(compression, image.Width, rows, 0, false);
        var options = new CcittDecoderOptions(
            parameters.K,
            parameters.Columns,
            parameters.Rows,
            parameters.EncodedByteAlign,
            parameters.EndOfLine,
            parameters.EndOfBlock,
            parameters.ByteAlignedRowsWithoutEol,
            parameters.LeastSignificantBitFirst);
        output.Write(CcittEncoder.Encode(black, rows, options, cancellationToken));
    }
}
