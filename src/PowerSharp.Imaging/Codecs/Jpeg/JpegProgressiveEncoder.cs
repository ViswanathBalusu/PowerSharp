// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;

namespace PowerSharp.Imaging.Codecs.Jpeg;

/// <summary>
/// Writes quantized coefficients as a progressive frame with the scan script of spec 14 section 6.4.8 (SOF2, ITU-T T.81 annex G;
/// FR-IMG-275), or as a sequential frame for a crop without re-encoding (FR-IMG-138): tables, frame header and scans, each scan with Huffman
/// tables that are optimal for it (annex K.2).
/// </summary>
internal static class JpegProgressiveEncoder
{
    private const int BlockLength = 64;
    private const int LastCoefficient = BlockLength - 1;
    private const int MaxInterleavedBlocks = 10;

    /// <summary>One scan: its components, the band of coefficients and the bit positions of the successive approximation.</summary>
    private readonly record struct ScanPlan(int[] Components, int Start, int End, int High, int Low);

    /// <summary>Writes the tables, the frame header and the scans of a progressive frame.</summary>
    /// <param name="writer">The writer, after the application segments.</param>
    /// <param name="image">The coefficients, of 1 or 3 components.</param>
    /// <param name="restartInterval">The MCUs between restart markers, or 0 for none.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    internal static void WriteProgressive(JpegBitWriter writer, JpegCoefficientImage image, int restartInterval, CancellationToken cancellationToken)
    {
        if (image.Components.Length == 2 || image.Components.Length > 3)
        {
            throw new ArgumentException("The scan script is for images of 1 or 3 components.", nameof(image));
        }

        // Spec 14 section 6.4.8; components 1 and 2 are Cb and Cr.
        ScanPlan[] script = image.Components.Length == 1
            ?
            [
                new([0], 0, 0, 0, 1), new([0], 1, 5, 0, 2), new([0], 6, LastCoefficient, 0, 2), new([0], 1, LastCoefficient, 2, 1),
                new([0], 0, 0, 1, 0), new([0], 1, LastCoefficient, 1, 0),
            ]
            :
            [
                new([0, 1, 2], 0, 0, 0, 1), new([0], 1, 5, 0, 2), new([2], 1, LastCoefficient, 0, 1), new([1], 1, LastCoefficient, 0, 1),
                new([0], 6, LastCoefficient, 0, 2), new([0], 1, LastCoefficient, 2, 1), new([0, 1, 2], 0, 0, 1, 0),
                new([2], 1, LastCoefficient, 1, 0), new([1], 1, LastCoefficient, 1, 0), new([0], 1, LastCoefficient, 1, 0),
            ];
        Write(writer, image, JpegMarker.Sof2, script, restartInterval, cancellationToken);
    }

    /// <summary>Writes the tables, the frame header and the scans of a sequential frame.</summary>
    /// <param name="writer">The writer, after the application segments.</param>
    /// <param name="image">The coefficients.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    internal static void WriteSequential(JpegBitWriter writer, JpegCoefficientImage image, CancellationToken cancellationToken)
    {
        bool wideTables = false;
        foreach (ushort[]? table in image.Quantization)
        {
            wideTables |= NeedsTwoBytes(table);
        }

        int blocks = 0;
        int[] all = new int[image.Components.Length];
        for (int c = 0; c < all.Length; c++)
        {
            all[c] = c;
            blocks += image.Components[c].Horizontal * image.Components[c].Vertical;
        }

        ScanPlan[] script;
        if (blocks <= MaxInterleavedBlocks)
        {
            script = [new(all, 0, LastCoefficient, 0, 0)];
        }
        else
        {
            // B.2.3: an MCU has at most 10 blocks, so each component gets its own scan.
            script = new ScanPlan[all.Length];
            for (int c = 0; c < all.Length; c++)
            {
                script[c] = new([c], 0, LastCoefficient, 0, 0);
            }
        }

        Write(writer, image, wideTables ? JpegMarker.Sof1 : JpegMarker.Sof0, script, 0, cancellationToken);
    }

    private static void Write(JpegBitWriter writer, JpegCoefficientImage image, byte frameMarker, ScanPlan[] script, int restartInterval, CancellationToken cancellationToken)
    {
        WriteQuantization(writer, image);
        WriteFrame(writer, image, frameMarker);
        if (restartInterval > 0)
        {
            writer.WriteRaw([0xFF, 0xDD, 0x00, 0x04, (byte)(restartInterval >> 8), (byte)restartInterval]);
        }

        foreach (ScanPlan scan in script)
        {
            var counter = new Coder(null);
            CodeScan(counter, image, scan, restartInterval, cancellationToken);
            var coder = new Coder(writer);
            coder.WriteTables(counter);
            WriteScanHeader(writer, image, scan);
            CodeScan(coder, image, scan, restartInterval, cancellationToken);
        }
    }

    private static bool NeedsTwoBytes(ushort[]? table)
    {
        return table is not null && table.AsSpan().ContainsAnyExceptInRange((ushort)0, (ushort)255);
    }

    private static void WriteQuantization(JpegBitWriter writer, JpegCoefficientImage image)
    {
        ReadOnlySpan<ushort[]?> tables = image.Quantization;
        for (int slot = 0; slot < tables.Length; slot++)
        {
            if (tables[slot] is not { } table)
            {
                continue;
            }

            bool wide = NeedsTwoBytes(table);
            int length = 3 + (wide ? 2 * BlockLength : BlockLength);
            writer.WriteRaw([0xFF, JpegMarker.Dqt, (byte)(length >> 8), (byte)length, (byte)((wide ? 0x10 : 0) | slot)]);
            foreach (ushort value in table)
            {
                if (wide)
                {
                    writer.WriteRaw([(byte)(value >> 8)]);
                }

                writer.WriteRaw([(byte)value]);
            }
        }
    }

    private static void WriteFrame(JpegBitWriter writer, JpegCoefficientImage image, byte marker)
    {
        ReadOnlySpan<JpegCoefficientComponent> components = image.Components;
        Span<byte> header = stackalloc byte[10];
        header[0] = 0xFF;
        header[1] = marker;
        BinaryPrimitives.WriteUInt16BigEndian(header[2..], (ushort)(8 + (components.Length * 3)));
        header[4] = 8;
        BinaryPrimitives.WriteUInt16BigEndian(header[5..], (ushort)image.Height);
        BinaryPrimitives.WriteUInt16BigEndian(header[7..], (ushort)image.Width);
        header[9] = (byte)components.Length;
        writer.WriteRaw(header);
        foreach (JpegCoefficientComponent component in components)
        {
            writer.WriteRaw([component.Id, (byte)((component.Horizontal << 4) | component.Vertical), (byte)component.QuantizationSlot]);
        }
    }

    private static void WriteScanHeader(JpegBitWriter writer, JpegCoefficientImage image, ScanPlan scan)
    {
        int length = 6 + (scan.Components.Length * 2);
        writer.WriteRaw([0xFF, JpegMarker.Sos, (byte)(length >> 8), (byte)length, (byte)scan.Components.Length]);
        foreach (int index in scan.Components)
        {
            JpegCoefficientComponent component = image.Components[index];
            writer.WriteRaw([component.Id, (byte)((component.HuffmanSlot << 4) | component.HuffmanSlot)]);
        }

        writer.WriteRaw([(byte)scan.Start, (byte)scan.End, (byte)((scan.High << 4) | scan.Low)]);
    }

    // The entropy-coded segments of a scan: an interleaved scan goes MCU by MCU, a scan of one component block by block (A.2).
    private static void CodeScan(Coder coder, JpegCoefficientImage image, ScanPlan scan, int restartInterval, CancellationToken cancellationToken)
    {
        bool interleaved = scan.Components.Length > 1;
        (int perLine, int rows) = interleaved ? (image.McusPerLine, image.McusPerColumn) : image.GetBlocks(scan.Components[0]);
        Span<int> predictors = stackalloc int[4];
        int untilRestart = restartInterval;
        int restarts = 0;
        for (int row = 0; row < rows; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (int mcu = 0; mcu < perLine; mcu++)
            {
                if (restartInterval > 0 && untilRestart-- == 0)
                {
                    coder.Restart(restarts++ & 7);
                    predictors.Clear();
                    untilRestart = restartInterval - 1;
                }

                for (int i = 0; i < scan.Components.Length; i++)
                {
                    int index = scan.Components[i];
                    JpegCoefficientComponent component = image.Components[index];
                    int horizontal = interleaved ? component.Horizontal : 1;
                    int vertical = interleaved ? component.Vertical : 1;
                    for (int by = 0; by < vertical; by++)
                    {
                        ReadOnlySpan<short> line = image.GetRow(index, (row * vertical) + by);
                        for (int bx = 0; bx < horizontal; bx++)
                        {
                            ReadOnlySpan<short> block = line.Slice(((mcu * horizontal) + bx) * BlockLength, BlockLength);
                            CodeBlock(coder, block, scan, component.HuffmanSlot, ref predictors[i]);
                        }
                    }
                }
            }
        }

        coder.Finish();
    }

    private static void CodeBlock(Coder coder, ReadOnlySpan<short> block, ScanPlan scan, int slot, ref int predictor)
    {
        if (scan.Start == 0)
        {
            if (scan.High != 0)
            {
                coder.Bits((uint)(block[0] >> scan.Low) & 1, 1);
                return;
            }

            int value = block[0] >> scan.Low;
            coder.Value(slot, 0, value - predictor);
            predictor = value;
            if (scan.End > 0)
            {
                CodeSequentialAc(coder, block, slot);
            }
        }
        else if (scan.High == 0)
        {
            CodeFirstAc(coder, block, scan, slot);
        }
        else
        {
            CodeRefinedAc(coder, block, scan, slot);
        }
    }

    // F.1.2.2: run and size symbols, ZRL for 16 zeros and EOB for the zeros up to the end.
    private static void CodeSequentialAc(Coder coder, ReadOnlySpan<short> block, int slot)
    {
        int run = 0;
        for (int k = 1; k < BlockLength; k++)
        {
            int value = block[k];
            if (value == 0)
            {
                run++;
                continue;
            }

            for (; run >= 16; run -= 16)
            {
                coder.Symbol(Coder.AcTable + slot, 0xF0);
            }

            coder.Value(Coder.AcTable + slot, run, value);
            run = 0;
        }

        if (run > 0)
        {
            coder.Symbol(Coder.AcTable + slot, 0);
        }
    }

    // G.1.2.2: as the sequential AC, on magnitudes without their low bits, and with one symbol for a run of blocks that have no more values.
    private static void CodeFirstAc(Coder coder, ReadOnlySpan<short> block, ScanPlan scan, int slot)
    {
        int run = 0;
        for (int k = scan.Start; k <= scan.End; k++)
        {
            int magnitude = Math.Abs((int)block[k]) >> scan.Low;
            if (magnitude == 0)
            {
                run++;
                continue;
            }

            coder.FlushEnds();
            for (; run >= 16; run -= 16)
            {
                coder.Symbol(Coder.AcTable + slot, 0xF0);
            }

            coder.Value(Coder.AcTable + slot, run, block[k] < 0 ? -magnitude : magnitude);
            run = 0;
        }

        if (run > 0)
        {
            coder.EndBlock(slot, []);
        }
    }

    // G.1.2.3: a coefficient that becomes nonzero is coded with the run of zeros before it and its sign; the next bit of the coefficients
    // that already are nonzero follows the symbol that passes over them.
    private static void CodeRefinedAc(Coder coder, ReadOnlySpan<short> block, ScanPlan scan, int slot)
    {
        Span<byte> corrections = stackalloc byte[BlockLength];
        int count = 0;
        int lastNew = 0;
        for (int k = scan.Start; k <= scan.End; k++)
        {
            if (Math.Abs((int)block[k]) >> scan.Low == 1)
            {
                lastNew = k;
            }
        }

        int run = 0;
        for (int k = scan.Start; k <= scan.End; k++)
        {
            int magnitude = Math.Abs((int)block[k]) >> scan.Low;
            if (magnitude == 0)
            {
                run++;
                continue;
            }

            // Zeros after the last new coefficient go with the end of the block, so ZRL is for those before it.
            while (run >= 16 && k <= lastNew)
            {
                coder.FlushEnds();
                coder.Symbol(Coder.AcTable + slot, 0xF0);
                coder.Corrections(corrections[..count]);
                count = 0;
                run -= 16;
            }

            if (magnitude > 1)
            {
                corrections[count++] = (byte)(magnitude & 1);
                continue;
            }

            coder.FlushEnds();
            coder.Symbol(Coder.AcTable + slot, (run << 4) | 1);
            coder.Bits(block[k] < 0 ? 0u : 1u, 1);
            coder.Corrections(corrections[..count]);
            count = 0;
            run = 0;
        }

        if (run > 0 || count > 0)
        {
            coder.EndBlock(slot, corrections[..count]);
        }
    }

    /// <summary>Counts the symbols of a scan, or writes them with the tables that were made from the counts.</summary>
    private sealed class Coder(JpegBitWriter? writer)
    {
        /// <summary>The index of the first AC table; the DC tables are 0 and 1.</summary>
        internal const int AcTable = 2;

        private const int Tables = 4;
        private const int MaxEnds = 0x7FFF;
        private const int MaxCorrections = 1000;

        private readonly long[]?[] _counts = new long[]?[Tables];
        private readonly HuffmanEncoder?[] _tables = new HuffmanEncoder?[Tables];

        // The blocks that ended with zeros and are not written yet, and the correction bits that follow their symbol.
        private readonly List<byte> _corrections = [];
        private int _ends;
        private int _endTable;

        internal void WriteTables(Coder counter)
        {
            for (int table = 0; table < Tables; table++)
            {
                if (counter._counts[table] is not { } counts)
                {
                    continue;
                }

                var encoder = HuffmanEncoder.Optimize(counts);
                _tables[table] = encoder;
                int length = 19 + encoder.Symbols.Length;
                writer!.WriteRaw([0xFF, JpegMarker.Dht, (byte)(length >> 8), (byte)length, (byte)(table >= AcTable ? 0x10 | (table - AcTable) : table)]);
                writer.WriteRaw(encoder.Counts);
                writer.WriteRaw(encoder.Symbols);
            }
        }

        internal void Symbol(int table, int symbol)
        {
            if (writer is null)
            {
                (_counts[table] ??= new long[HuffmanEncoder.MaxSymbols])[symbol]++;
            }
            else
            {
                _tables[table]!.Write(writer, symbol);
            }
        }

        // A symbol of a run and the size of a value, and the bits of the value: its ones' complement when it is negative.
        internal void Value(int table, int run, int value)
        {
            int magnitude = Math.Abs(value);
            int size = magnitude == 0 ? 0 : BitOperations.Log2((uint)magnitude) + 1;
            Symbol(table, (run << 4) | size);
            Bits((uint)(value < 0 ? value - 1 : value) & ((1u << size) - 1), size);
        }

        internal void Bits(uint value, int count)
        {
            writer?.PutBits(value, count);
        }

        internal void Corrections(ReadOnlySpan<byte> bits)
        {
            foreach (byte bit in bits)
            {
                Bits(bit, 1);
            }
        }

        internal void EndBlock(int slot, ReadOnlySpan<byte> corrections)
        {
            _ends++;
            _endTable = AcTable + slot;
            _corrections.AddRange(corrections);
            if (_ends == MaxEnds || _corrections.Count > MaxCorrections - BlockLength)
            {
                FlushEnds();
            }
        }

        // EOBn: 2ⁿ blocks and more, as n further bits say (G.1.2.2).
        internal void FlushEnds()
        {
            if (_ends == 0)
            {
                return;
            }

            int size = BitOperations.Log2((uint)_ends);
            Symbol(_endTable, size << 4);
            Bits((uint)_ends & ((1u << size) - 1), size);
            _ends = 0;
            foreach (byte bit in _corrections)
            {
                Bits(bit, 1);
            }

            _corrections.Clear();
        }

        internal void Restart(int number)
        {
            Finish();
            writer?.WriteMarker((byte)(0xD0 + number));
        }

        internal void Finish()
        {
            FlushEnds();
            writer?.AlignWithOnes();
        }
    }
}
