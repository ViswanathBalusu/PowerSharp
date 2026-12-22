// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;

namespace PowerSharp.Imaging.Tests.Codecs.WebP;

internal static class WebPTestData
{
    internal static byte[] File(string base64)
    {
        return Convert.FromBase64String(base64);
    }

    internal static byte[] Inflate(string base64)
    {
        using var input = new MemoryStream(Convert.FromBase64String(base64));
        using var deflate = new DeflateStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        deflate.CopyTo(output);
        return output.ToArray();
    }

    /// <summary>Returns the pixels of an image as RGBA bytes.</summary>
    internal static byte[] Rgba(RasterImage image)
    {
        int bytes = image.PixelFormat == PixelFormat.Rgb24 ? 3 : 4;
        byte[] result = new byte[image.Width * image.Height * 4];
        for (int y = 0; y < image.Height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < image.Width; x++)
            {
                int target = ((y * image.Width) + x) * 4;
                row.Slice(x * bytes, bytes).CopyTo(result.AsSpan(target));
                if (bytes == 3)
                {
                    result[target + 3] = 255;
                }
            }
        }

        return result;
    }

    /// <summary>Compares colors of pixels that are not fully transparent, and all alphas.</summary>
    internal static void AssertClose(byte[] expected, byte[] actual, int tolerance)
    {
        Assert.HasCount(expected.Length, actual);
        for (int i = 0; i < expected.Length; i++)
        {
            if (expected[(i & ~3) + 3] == 0 && (i & 3) != 3)
            {
                continue;
            }

            Assert.IsLessThanOrEqualTo(tolerance, Math.Abs(expected[i] - actual[i]), "Byte " + i);
        }
    }
}
