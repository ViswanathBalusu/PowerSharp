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
/// Writes lossless WebP files (RFC 9649, section 3): the subtract green and predictor transforms, references to the pixel before and the
/// row above, and one group of prefix codes built from the counts of the image.
/// </summary>
internal sealed class WebPEncoder : IImageEncoder
{
    private const int MaximumSide = 16384;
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
        if (options is not WebPEncoderOptions)
        {
            throw new ArgumentException("The options are not WebPEncoderOptions.", nameof(options));
        }

        cancellationToken.ThrowIfCancellationRequested();
        CodecSupport.RequireEncodable(image, "WebP");
        if (image.Width > MaximumSide || image.Height > MaximumSide)
        {
            DiagnosticDescriptor descriptor = DiagnosticDescriptors.ImageFeatureUnsupported;
            new DiagnosticsReporter(DiagnosticsSinks.Null).ReportAndThrow(
                descriptor,
                new UnsupportedFormatException(descriptor.Code, "A lossless WebP image is at most 16384 pixels wide and high."));
        }

        uint[] pixels = ReadPixels(image, out bool alpha, cancellationToken);
        byte[] stream = Compress(pixels, image.Width, image.Height, alpha, cancellationToken);
        Write(output, image, stream, alpha);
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

    private static void Write(Stream output, RasterImage image, byte[] stream, bool alpha)
    {
        ReadOnlyMemory<byte> profile = image.Profile is { } attached ? attached.Data : default;
        int padding = stream.Length & 1;
        long size = 4 + 8 + stream.Length + padding;
        if (!profile.IsEmpty)
        {
            size += 18 + 8 + profile.Length + (profile.Length & 1);
        }

        Span<byte> header = stackalloc byte[12];
        "RIFF"u8.CopyTo(header);
        BinaryPrimitives.WriteUInt32LittleEndian(header[4..], (uint)size);
        "WEBP"u8.CopyTo(header[8..]);
        output.Write(header);
        if (!profile.IsEmpty)
        {
            Span<byte> extended = stackalloc byte[10];
            extended.Clear();
            extended[0] = (byte)(IccFlag | (alpha ? AlphaFlag : 0));
            Write24(extended[4..], image.Width - 1);
            Write24(extended[7..], image.Height - 1);
            WriteChunk(output, "VP8X"u8, extended);
            WriteChunk(output, "ICCP"u8, profile.Span);
        }

        WriteChunk(output, "VP8L"u8, stream);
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
        // The subtract green transform (section 3.5.3).
        for (int i = 0; i < pixels.Length; i++)
        {
            uint pixel = pixels[i];
            uint green = (pixel >> 8) & 255;
            uint redBlue = ((pixel | 0x01000100) - ((green << 16) | green)) & 0x00FF00FF;
            pixels[i] = (pixel & 0xFF00FF00) | redBlue;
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

        var writer = new BitWriter();
        writer.Write(Vp8LDecoder.Signature, 8);
        writer.Write(width - 1, 14);
        writer.Write(height - 1, 14);
        writer.Write(alpha ? 1 : 0, 1);
        writer.Write(0, 3);
        writer.Write(1, 1); // A transform,
        writer.Write(2, 2); // the subtract green one.
        writer.Write(1, 1); // A second transform,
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

        return writer.ToArray();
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
