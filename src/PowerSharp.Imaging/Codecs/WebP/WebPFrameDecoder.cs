// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.WebP;

/// <summary>Decodes one image of a WebP file, lossless or lossy with its alpha chunk, to pixels of the form 0xAARRGGBB.</summary>
internal static class WebPFrameDecoder
{
    /// <summary>Reads the size of the image without decoding it.</summary>
    internal static bool TryReadSize(byte[] data, in WebPContainer.Frame frame, DecodeRequest request, out int width, out int height)
    {
        (int offset, int length) = frame.Bitstream.GetOffsetAndLength(data.Length);
        string? error;
        if (frame.Lossless)
        {
            var lossless = new Vp8LDecoder(data, offset, length, request.CancellationToken);
            if (lossless.TryReadHeader(out width, out height, out _))
            {
                return true;
            }

            error = lossless.Error;
        }
        else
        {
            var lossy = new Vp8Decoder(data, offset, length, request.CancellationToken);
            bool read = lossy.TryReadHeader();
            width = lossy.Width;
            height = lossy.Height;
            if (read)
            {
                return true;
            }

            error = lossy.Error;
        }

        request.Fail(ImageFormat.WebP, error!, offset);
        return false;
    }

    /// <summary>Decodes the image. The caller has checked its size against the limits.</summary>
    internal static uint[] Decode(byte[] data, in WebPContainer.Frame frame, DecodeRequest request)
    {
        (int offset, int length) = frame.Bitstream.GetOffsetAndLength(data.Length);
        if (frame.Lossless)
        {
            var lossless = new Vp8LDecoder(data, offset, length, request.CancellationToken);
            if (lossless.TryReadHeader(out int width, out int height, out _))
            {
                uint[] decoded = new uint[(long)width * height];
                if (lossless.TryDecode(width, height, decoded))
                {
                    return decoded;
                }
            }

            request.Fail(ImageFormat.WebP, lossless.Error!, offset);
        }

        var lossy = new Vp8Decoder(data, offset, length, request.CancellationToken);
        if (!lossy.TryReadHeader() || !lossy.TryDecode())
        {
            request.Fail(ImageFormat.WebP, lossy.Error!, offset);
        }

        uint[] pixels = ToRgb(lossy, request);
        if (frame.HasAlphaChunk)
        {
            ApplyAlpha(data, frame.Alpha, lossy.Width, lossy.Height, pixels, request);
        }

        return pixels;
    }

    // ITU-R BT.601 (section 2.5), which RFC 9649 names for the conversion: E'Y = 0.299 E'R + 0.587 E'G + 0.114 E'B, E'Cb = (E'B - E'Y) / 1.772,
    // E'Cr = (E'R - E'Y) / 1.402, and in 8 bits Y = 219 E'Y + 16 and C = 224 E'C + 128. The factors below invert that in 16-bit fixed point.
    // RFC 6386 leaves the upsampling of the chroma planes open; a chroma sample lies in the middle of its two by two pixels, so the nearer
    // sample weighs three quarters in each direction.
    private static uint[] ToRgb(Vp8Decoder frame, DecodeRequest request)
    {
        const int LumaFactor = (int)((255.0 / 219 * 65536) + 0.5);
        const int RedFromRed = (int)((1.402 * 255 / 224 * 65536) + 0.5);
        const int GreenFromBlue = (int)((0.114 * 1.772 / 0.587 * 255 / 224 * 65536) + 0.5);
        const int GreenFromRed = (int)((0.299 * 1.402 / 0.587 * 255 / 224 * 65536) + 0.5);
        const int BlueFromBlue = (int)((1.772 * 255 / 224 * 65536) + 0.5);
        int width = frame.Width;
        int height = frame.Height;
        uint[] pixels = new uint[(long)width * height];
        int lastColumn = ((width + 1) >> 1) - 1;
        int lastRow = ((height + 1) >> 1) - 1;
        for (int y = 0; y < height; y++)
        {
            request.CancellationToken.ThrowIfCancellationRequested();
            int near = frame.ChromaOrigin + ((y >> 1) * frame.ChromaStride);
            int far = frame.ChromaOrigin + (Math.Clamp((y >> 1) + ((y & 1) != 0 ? 1 : -1), 0, lastRow) * frame.ChromaStride);
            int luma = frame.LumaOrigin + (y * frame.LumaStride);
            for (int x = 0; x < width; x++)
            {
                int column = x >> 1;
                int beside = Math.Clamp(column + ((x & 1) != 0 ? 1 : -1), 0, lastColumn);
                byte[] u = frame.ChromaBlue;
                byte[] v = frame.ChromaRed;
                int blue = (((9 * u[near + column]) + (3 * u[near + beside]) + (3 * u[far + column]) + u[far + beside] + 8) >> 4) - 128;
                int red = (((9 * v[near + column]) + (3 * v[near + beside]) + (3 * v[far + column]) + v[far + beside] + 8) >> 4) - 128;
                int light = ((frame.Luma[luma + x] - 16) * LumaFactor) + 32768;
                int r = Math.Clamp((light + (RedFromRed * red)) >> 16, 0, 255);
                int g = Math.Clamp((light - (GreenFromBlue * blue) - (GreenFromRed * red)) >> 16, 0, 255);
                int b = Math.Clamp((light + (BlueFromBlue * blue)) >> 16, 0, 255);
                pixels[((long)y * width) + x] = 0xFF000000 | ((uint)r << 16) | ((uint)g << 8) | (uint)b;
            }
        }

        return pixels;
    }

    // RFC 9649, section 2.7.1.2.
    private static void ApplyAlpha(byte[] data, Range chunk, int width, int height, uint[] pixels, DecodeRequest request)
    {
        (int offset, int length) = chunk.GetOffsetAndLength(data.Length);
        if (length < 1)
        {
            request.Fail(ImageFormat.WebP, "The alpha chunk is empty.", offset);
        }

        int method = data[offset] & 3;
        int filter = (data[offset] >> 2) & 3;
        byte[] alpha = new byte[pixels.Length];
        if (method == 0 && length - 1 >= alpha.Length)
        {
            data.AsSpan(offset + 1, alpha.Length).CopyTo(alpha);
        }
        else if (method == 1)
        {
            var lossless = new Vp8LDecoder(data, offset + 1, length - 1, request.CancellationToken);
            uint[] decoded = new uint[pixels.Length];
            if (!lossless.TryDecode(width, height, decoded))
            {
                request.Fail(ImageFormat.WebP, lossless.Error!, offset);
            }

            for (int i = 0; i < alpha.Length; i++)
            {
                alpha[i] = (byte)(decoded[i] >> 8);
            }
        }
        else
        {
            request.Fail(ImageFormat.WebP, "The alpha chunk ends early or names an unknown compression.", offset);
        }

        for (int y = 0; y < height; y++)
        {
            request.CancellationToken.ThrowIfCancellationRequested();
            for (int x = 0; x < width; x++)
            {
                int i = (y * width) + x;
                int predictor = 0;
                if (filter != 0 && i != 0)
                {
                    // The first row predicts from the left and the first column from above, whatever the filter.
                    predictor = y == 0 ? alpha[i - 1]
                        : x == 0 ? alpha[i - width]
                        : filter == 1 ? alpha[i - 1]
                        : filter == 2 ? alpha[i - width]
                        : Math.Clamp(alpha[i - 1] + alpha[i - width] - alpha[i - width - 1], 0, 255);
                }

                alpha[i] = (byte)(alpha[i] + predictor);
                pixels[i] = (pixels[i] & 0x00FFFFFF) | ((uint)alpha[i] << 24);
            }
        }
    }
}
