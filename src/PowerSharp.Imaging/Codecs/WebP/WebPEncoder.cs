// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.WebP;

/// <summary>
/// Writes WebP files (RFC 9649). Lossless ones (section 3) use the subtract green and predictor transforms, references to the pixel before
/// and the row above, and one group of prefix codes built from the counts of the image. Lossy ones hold a VP8 key frame and, for an image
/// with alpha, the lossless alpha plane (section 2.7.1.2).
/// </summary>
internal sealed class WebPEncoder : IImageEncoder
{
    private const int MaximumSide = 16384;
    private const int MaximumLossySide = 16383;
    private const int MaximumRun = 4096;
    private const int MinimumRun = 3;
    private const int GreenSymbols = 256 + 24;
    private const byte IccFlag = 0x20;
    private const byte AlphaFlag = 0x10;

    public ImageFormat Format => ImageFormat.WebP;

    public void Encode(RasterImage image, Stream output, EncoderOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(options);
        if (options is not WebPEncoderOptions settings)
        {
            throw new ArgumentException("The options are not WebPEncoderOptions.", nameof(options));
        }

        cancellationToken.ThrowIfCancellationRequested();
        CodecSupport.RequireEncodable(image, "WebP");
        int maximumSide = settings.Lossless ? MaximumSide : MaximumLossySide;
        if (image.Width > maximumSide || image.Height > maximumSide)
        {
            DiagnosticDescriptor descriptor = DiagnosticDescriptors.ImageFeatureUnsupported;
            new DiagnosticsReporter(DiagnosticsSinks.Null).ReportAndThrow(
                descriptor,
                new UnsupportedFormatException(
                    descriptor.Code,
                    settings.Lossless ? "A lossless WebP image is at most 16384 pixels wide and high." : "A lossy WebP image is at most 16383 pixels wide and high."));
        }

        uint[] pixels = ReadPixels(image, out bool alpha, cancellationToken);
        if (settings.Lossless)
        {
            byte[] stream = Compress(pixels, image.Width, image.Height, alpha, cancellationToken);
            Write(output, image, "VP8L"u8, stream, [], alpha);
            return;
        }

        byte[] frame = EncodeFrame(pixels, image.Width, image.Height, settings.Quality, cancellationToken);
        Write(output, image, "VP8 "u8, frame, alpha ? EncodeAlpha(pixels, image.Width, image.Height, cancellationToken) : [], alpha);
    }

    // The planes of ITU-R BT.601 in studio range, the inverse of what the decoder does, padded to whole macroblocks by repeating the last
    // pixels. A chroma sample is the mean of its two by two pixels.
    private static byte[] EncodeFrame(uint[] pixels, int width, int height, int quality, CancellationToken cancellationToken)
    {
        const int LumaRed = (int)((0.299 * 219 / 255 * 65536) + 0.5);
        const int LumaGreen = (int)((0.587 * 219 / 255 * 65536) + 0.5);
        const int LumaBlue = (int)((0.114 * 219 / 255 * 65536) + 0.5);
        const int BlueRed = (int)((0.299 / 1.772 * 224 / 255 * 65536) + 0.5);
        const int BlueGreen = (int)((0.587 / 1.772 * 224 / 255 * 65536) + 0.5);
        const int RedGreen = (int)((0.587 / 1.402 * 224 / 255 * 65536) + 0.5);
        const int RedBlue = (int)((0.114 / 1.402 * 224 / 255 * 65536) + 0.5);
        int wide = (width + 15) >> 4 << 4;
        int high = (height + 15) >> 4 << 4;
        byte[] luma = new byte[(long)wide * high];
        byte[] blues = new byte[luma.Length / 4];
        byte[] reds = new byte[luma.Length / 4];
        for (int y = 0; y < high; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReadOnlySpan<uint> row = pixels.AsSpan(Math.Min(y, height - 1) * width, width);
            Span<byte> target = luma.AsSpan(y * wide, wide);
            for (int x = 0; x < width; x++)
            {
                uint pixel = row[x];
                int sum = (LumaRed * (int)((pixel >> 16) & 255)) + (LumaGreen * (int)((pixel >> 8) & 255)) + (LumaBlue * (int)(pixel & 255));
                target[x] = (byte)(16 + ((sum + 32768) >> 16));
            }

            target[width..].Fill(target[width - 1]);
        }

        for (int y = 0; y < high / 2; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReadOnlySpan<uint> upper = pixels.AsSpan(Math.Min(y * 2, height - 1) * width, width);
            ReadOnlySpan<uint> lower = pixels.AsSpan(Math.Min((y * 2) + 1, height - 1) * width, width);
            for (int x = 0; x < wide / 2; x++)
            {
                int left = Math.Min(x * 2, width - 1);
                int right = Math.Min((x * 2) + 1, width - 1);
                uint a = upper[left];
                uint b = upper[right];
                uint c = lower[left];
                uint d = lower[right];
                int red = (int)(((a >> 16) & 255) + ((b >> 16) & 255) + ((c >> 16) & 255) + ((d >> 16) & 255));
                int green = (int)(((a >> 8) & 255) + ((b >> 8) & 255) + ((c >> 8) & 255) + ((d >> 8) & 255));
                int blue = (int)((a & 255) + (b & 255) + (c & 255) + (d & 255));
                int at = (y * (wide / 2)) + x;
                blues[at] = (byte)(128 + ((((BlueRed + BlueGreen) * blue) - (BlueRed * red) - (BlueGreen * green) + (1 << 17)) >> 18));
                reds[at] = (byte)(128 + ((((RedGreen + RedBlue) * red) - (RedGreen * green) - (RedBlue * blue) + (1 << 17)) >> 18));
            }
        }

        return new Vp8Encoder(luma, blues, reds, width, height, quality, cancellationToken).Encode();
    }

    // The alpha plane as the green channel of a lossless image without a header, with no filter of its own.
    private static byte[] EncodeAlpha(uint[] pixels, int width, int height, CancellationToken cancellationToken)
    {
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = 0xFF000000 | (pixels[i] >> 24 << 8);
        }

        var writer = new BitWriter();
        writer.Write(1, 8); // Lossless compression, no filter, no reduced levels.
        CompressPixels(writer, pixels, width, subtractGreen: false, cancellationToken);
        return writer.ToArray();
    }

    private static uint[] ReadPixels(RasterImage image, out bool alpha, CancellationToken cancellationToken)
    {
        int width = image.Width;
        uint[] pixels = new uint[(long)width * image.Height];
        byte[] row = new byte[width * 4];
        alpha = false;
        for (int y = 0; y < image.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            PixelConverter.ConvertRow(image.GetRowSpan(y), image.PixelFormat, row, PixelFormat.Rgba32, width);
            for (int x = 0; x < width; x++)
            {
                uint value = BinaryPrimitives.ReadUInt32BigEndian(row.AsSpan(x * 4));
                alpha |= (byte)value != 255;
                pixels[((long)y * width) + x] = (value >> 8) | (value << 24);
            }
        }

        return pixels;
    }

    private static void Write(Stream output, RasterImage image, ReadOnlySpan<byte> name, byte[] stream, byte[] alphaPlane, bool alpha)
    {
        ReadOnlyMemory<byte> profile = image.Profile is { } attached ? attached.Data : default;
        int padding = stream.Length & 1;
        long size = 4L + 8 + stream.Length + padding;
        if (!profile.IsEmpty)
        {
            size += 8 + profile.Length + (profile.Length & 1);
        }

        if (alphaPlane.Length != 0)
        {
            size += 8L + alphaPlane.Length + (alphaPlane.Length & 1);
        }

        bool isExtended = !profile.IsEmpty || alphaPlane.Length != 0;
        size += isExtended ? 18 : 0;

        Span<byte> header = stackalloc byte[12];
        "RIFF"u8.CopyTo(header);
        BinaryPrimitives.WriteUInt32LittleEndian(header[4..], (uint)size);
        "WEBP"u8.CopyTo(header[8..]);
        output.Write(header);
        if (isExtended)
        {
            Span<byte> extended = stackalloc byte[10];
            extended.Clear();
            extended[0] = (byte)((profile.IsEmpty ? 0 : IccFlag) | (alpha ? AlphaFlag : 0));
            Write24(extended[4..], image.Width - 1);
            Write24(extended[7..], image.Height - 1);
            WriteChunk(output, "VP8X"u8, extended);
        }

        if (!profile.IsEmpty)
        {
            WriteChunk(output, "ICCP"u8, profile.Span);
        }

        if (alphaPlane.Length != 0)
        {
            WriteChunk(output, "ALPH"u8, alphaPlane);
        }

        WriteChunk(output, name, stream);
    }

    private static void Write24(Span<byte> target, int value)
    {
        target[0] = (byte)value;
        target[1] = (byte)(value >> 8);
        target[2] = (byte)(value >> 16);
    }

    private static void WriteChunk(Stream output, ReadOnlySpan<byte> name, ReadOnlySpan<byte> body)
    {
        Span<byte> header = stackalloc byte[8];
        name.CopyTo(header);
        BinaryPrimitives.WriteUInt32LittleEndian(header[4..], (uint)body.Length);
        output.Write(header);
        output.Write(body);
        if ((body.Length & 1) != 0)
        {
            output.WriteByte(0);
        }
    }

    private static byte[] Compress(uint[] pixels, int width, int height, bool alpha, CancellationToken cancellationToken)
    {
        var writer = new BitWriter();
        writer.Write(Vp8LDecoder.Signature, 8);
        writer.Write(width - 1, 14);
        writer.Write(height - 1, 14);
        writer.Write(alpha ? 1 : 0, 1);
        writer.Write(0, 3);
        CompressPixels(writer, pixels, width, subtractGreen: true, cancellationToken);
        return writer.ToArray();
    }

    // Writes the transforms and the entropy-coded image, and overwrites the pixels.
    private static void CompressPixels(BitWriter writer, uint[] pixels, int width, bool subtractGreen, CancellationToken cancellationToken)
    {
        if (subtractGreen)
        {
            // Section 3.5.3.
            for (int i = 0; i < pixels.Length; i++)
            {
                uint pixel = pixels[i];
                uint green = (pixel >> 8) & 255;
                uint redBlue = ((pixel | 0x01000100) - ((green << 16) | green)) & 0x00FF00FF;
                pixels[i] = (pixel & 0xFF00FF00) | redBlue;
            }
        }

        Predict(pixels, width, cancellationToken);
        List<Token> tokens = Tokenize(pixels, width, cancellationToken);
        int[] green0 = new int[GreenSymbols];
        int[] red = new int[256];
        int[] blue = new int[256];
        int[] alphas = new int[256];
        int[] distances = new int[40];
        foreach (Token token in tokens)
        {
            if (token.Length == 0)
            {
                green0[(token.Value >> 8) & 255]++;
                red[(token.Value >> 16) & 255]++;
                blue[token.Value & 255]++;
                alphas[token.Value >> 24]++;
            }
            else
            {
                green0[256 + Prefix(token.Length, out _, out _)]++;
                distances[Prefix((int)token.Value, out _, out _)]++;
            }
        }

        if (subtractGreen)
        {
            writer.Write(1, 1); // A transform,
            writer.Write(2, 2); // the subtract green one.
        }

        writer.Write(1, 1); // Another transform,
        writer.Write(0, 2); // the predictor,
        WritePredictorImage(writer);
        writer.Write(0, 1); // and no other.
        writer.Write(0, 1); // No color cache.
        writer.Write(0, 1); // One group of prefix codes.
        Code greenCode = WriteCode(writer, green0);
        Code redCode = WriteCode(writer, red);
        Code blueCode = WriteCode(writer, blue);
        Code alphaCode = WriteCode(writer, alphas);
        Code distanceCode = WriteCode(writer, distances);
        int since = 0;
        foreach (Token token in tokens)
        {
            if ((++since & 0xFFFF) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            if (token.Length == 0)
            {
                greenCode.Write(writer, (int)((token.Value >> 8) & 255));
                redCode.Write(writer, (int)((token.Value >> 16) & 255));
                blueCode.Write(writer, (int)(token.Value & 255));
                alphaCode.Write(writer, (int)(token.Value >> 24));
                continue;
            }

            int symbol = Prefix(token.Length, out int extraBits, out int extra);
            greenCode.Write(writer, 256 + symbol);
            writer.Write(extra, extraBits);
            symbol = Prefix((int)token.Value, out extraBits, out extra);
            distanceCode.Write(writer, symbol);
            writer.Write(extra, extraBits);
        }
    }

    // The predictor transform (section 3.5.1) with mode 11, the choice between the pixel to the left and the pixel above, in every block.
    // The residuals replace the pixels from the last one to the first, so every prediction reads original values.
    private static void Predict(uint[] pixels, int width, CancellationToken cancellationToken)
    {
        for (int i = pixels.Length - 1; i >= 0; i--)
        {
            if ((i & 0xFFFF) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            uint predicted = i == 0 ? 0xFF000000
                : i < width ? pixels[i - 1]
                : i % width == 0 ? pixels[i - width]
                : Vp8LDecoder.Select(pixels[i - 1], pixels[i - width], pixels[i - width - 1]);
            uint pixel = pixels[i];
            uint alphaGreen = ((pixel | 0x00FF00FF) - (predicted & 0xFF00FF00)) & 0xFF00FF00;
            uint redBlue = ((pixel | 0xFF00FF00) - (predicted & 0x00FF00FF)) & 0x00FF00FF;
            pixels[i] = alphaGreen | redBlue;
        }
    }

    // The image of the modes: the largest blocks of 512 pixels, each with a mode that takes no bits, as every code has one symbol.
    private static void WritePredictorImage(BitWriter writer)
    {
        writer.Write(7, 3);
        writer.Write(0, 1); // No color cache.
        int[] green = new int[GreenSymbols];
        green[11] = 1;
        _ = WriteCode(writer, green);
        for (int i = 0; i < 3; i++)
        {
            _ = WriteCode(writer, new int[256]);
        }

        _ = WriteCode(writer, new int[40]);
    }

    // Literals and backward references. A reference names its distance by the code of section 3.6.2.2.1: 1 is the pixel above, 2 the pixel before.
    private static List<Token> Tokenize(uint[] pixels, int width, CancellationToken cancellationToken)
    {
        var tokens = new List<Token>();
        int position = 0;
        int next = 0;
        while (position < pixels.Length)
        {
            if (position >= next)
            {
                cancellationToken.ThrowIfCancellationRequested();
                next = position + 65536;
            }

            int before = position >= 1 ? RunLength(pixels, position, 1) : 0;
            int above = position >= width ? RunLength(pixels, position, width) : 0;
            int length = Math.Max(before, above);
            if (length >= MinimumRun)
            {
                tokens.Add(new Token(length, above >= before ? 1u : 2u));
                position += length;
            }
            else
            {
                tokens.Add(new Token(0, pixels[position]));
                position++;
            }
        }

        return tokens;
    }

    private static int RunLength(uint[] pixels, int position, int distance)
    {
        int limit = Math.Min(MaximumRun, pixels.Length - position);
        return pixels.AsSpan(position, limit).CommonPrefixLength(pixels.AsSpan(position - distance, limit));
    }

    // The LZ77 prefix coding of a length or distance code (section 3.6.2.2).
    private static int Prefix(int value, out int extraBits, out int extra)
    {
        int rest = value - 1;
        if (rest < 4)
        {
            extraBits = 0;
            extra = 0;
            return rest;
        }

        int high = int.Log2(rest);
        extraBits = high - 1;
        extra = rest & ((1 << extraBits) - 1);
        return (2 * high) + ((rest >> (high - 1)) & 1);
    }

    // Writes the description of the prefix code of one alphabet (section 3.7.2.1) and returns the code.
    private static Code WriteCode(BitWriter writer, int[] counts)
    {
        int used = 0;
        int first = 0;
        int second = 0;
        for (int i = 0; i < counts.Length; i++)
        {
            if (counts[i] == 0)
            {
                continue;
            }

            if (used++ == 0)
            {
                first = i;
            }
            else
            {
                second = i;
            }
        }

        if (used <= 2 && first < 256 && second < 256)
        {
            writer.Write(1, 1);
            writer.Write(used == 2 ? 1 : 0, 1);
            writer.Write(1, 1);
            writer.Write(first, 8);
            byte[] lengths = new byte[counts.Length];
            if (used == 2)
            {
                writer.Write(second, 8);
                lengths[first] = lengths[second] = 1;
            }

            return Code.Create(lengths);
        }

        byte[] code = Lengths(counts, 15);
        int[] lengthCounts = new int[19];
        foreach (byte length in code)
        {
            lengthCounts[length]++;
        }

        byte[] lengthCode = Lengths(lengthCounts, 7);
        writer.Write(0, 1);
        writer.Write(19 - 4, 4);
        ReadOnlySpan<byte> order = [17, 18, 0, 1, 2, 3, 4, 5, 16, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15];
        foreach (byte symbol in order)
        {
            writer.Write(lengthCode[symbol], 3);
        }

        writer.Write(0, 1); // All lengths of the alphabet follow.
        var coder = Code.Create(lengthCode);
        foreach (byte length in code)
        {
            coder.Write(writer, length);
        }

        return Code.Create(code);
    }

    // The lengths of a Huffman code of at most the given length. Counts are halved until the longest code fits.
    private static byte[] Lengths(int[] counts, int maximum)
    {
        byte[] lengths = new byte[counts.Length];
        long[] weights = Array.ConvertAll(counts, static count => (long)count);
        var queue = new PriorityQueue<int, (long Weight, int Order)>();
        int[] parents = new int[counts.Length * 2];
        while (true)
        {
            queue.Clear();
            Array.Fill(parents, -1);
            for (int i = 0; i < weights.Length; i++)
            {
                if (weights[i] != 0)
                {
                    queue.Enqueue(i, (weights[i], i));
                }
            }

            if (queue.Count == 1)
            {
                // A code of one symbol has a length of 1 and takes no bits.
                lengths[queue.Dequeue()] = 1;
                return lengths;
            }

            int node = counts.Length;
            while (queue.Count > 1)
            {
                _ = queue.TryDequeue(out int left, out (long Weight, int Order) leftWeight);
                _ = queue.TryDequeue(out int right, out (long Weight, int Order) rightWeight);
                parents[left] = node;
                parents[right] = node;
                queue.Enqueue(node, (leftWeight.Weight + rightWeight.Weight, node));
                node++;
            }

            int longest = 0;
            for (int i = 0; i < weights.Length; i++)
            {
                int depth = 0;
                if (weights[i] != 0)
                {
                    for (int at = i; parents[at] >= 0; at = parents[at])
                    {
                        depth++;
                    }
                }

                lengths[i] = (byte)Math.Min(depth, 255);
                longest = Math.Max(longest, depth);
            }

            if (longest <= maximum)
            {
                return lengths;
            }

            for (int i = 0; i < weights.Length; i++)
            {
                weights[i] = weights[i] == 0 ? 0 : (weights[i] + 1) / 2;
            }
        }
    }

    private readonly record struct Token(int Length, uint Value);

    private sealed class Code
    {
        private readonly int[] _codes;
        private readonly byte[] _lengths;

        private Code(int[] codes, byte[] lengths)
        {
            _codes = codes;
            _lengths = lengths;
        }

        // Canonical codes, with their bits reversed as the stream holds them. A code of one symbol writes nothing.
        internal static Code Create(byte[] lengths)
        {
            int[] codes = new int[lengths.Length];
            Span<int> counts = stackalloc int[16];
            counts.Clear();
            int used = 0;
            foreach (byte length in lengths)
            {
                if (length != 0)
                {
                    counts[length]++;
                    used++;
                }
            }

            if (used < 2)
            {
                return new Code(codes, new byte[lengths.Length]);
            }

            Span<int> next = stackalloc int[16];
            int value = 0;
            counts[0] = 0;
            for (int length = 1; length < 16; length++)
            {
                value = (value + counts[length - 1]) << 1;
                next[length] = value;
            }

            for (int symbol = 0; symbol < lengths.Length; symbol++)
            {
                int length = lengths[symbol];
                if (length == 0)
                {
                    continue;
                }

                int code = next[length]++;
                int reversed = 0;
                for (int i = 0; i < length; i++)
                {
                    reversed |= ((code >> i) & 1) << (length - 1 - i);
                }

                codes[symbol] = reversed;
            }

            return new Code(codes, lengths);
        }

        internal void Write(BitWriter writer, int symbol)
        {
            writer.Write(_codes[symbol], _lengths[symbol]);
        }
    }

    // Bits fill each byte from the lowest (section 3.2).
    private sealed class BitWriter
    {
        private readonly List<byte> _bytes = [];
        private ulong _bits;
        private int _count;

        internal void Write(int value, int count)
        {
            _bits |= (ulong)(uint)value << _count;
            _count += count;
            while (_count >= 8)
            {
                _bytes.Add((byte)_bits);
                _bits >>= 8;
                _count -= 8;
            }
        }

        internal byte[] ToArray()
        {
            if (_count > 0)
            {
                _bytes.Add((byte)_bits);
                _bits = 0;
                _count = 0;
            }

            return [.. _bytes];
        }
    }
}
