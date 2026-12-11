// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Imaging.Codecs.Jpeg;

/// <summary>
/// The quantized DCT coefficients of every block of a frame, which a progressive decode collects over its scans before it runs the IDCT
/// once per block (ITU-T T.81 annex G; FR-IMG-253, NFR-IMG-007).
/// </summary>
/// <remarks>
/// <para>
/// Each component has <c>PaddedBlocksPerLine × PaddedBlocksPerColumn</c> blocks (every block that an interleaved scan codes), each of
/// 64 signed 16-bit coefficients in zigzag order, as the scans code them, before dequantization; a new buffer holds zeros. The
/// coefficients of a block row are contiguous.
/// </para>
/// <para>
/// The memory is rented from the buffer pool of the decode and charged to its memory budget (FR-IMG-700): a component is held in chunks
/// of whole block rows of at most 4 Mi coefficients (8 MiB), so that no array approaches the largest array length whatever the frame
/// header states. Each chunk is charged before it is taken from the pool; a budget that cannot hold the buffer fails with
/// <see cref="ResourceLimitExceededException"/> and returns the chunks already rented. Disposing the buffer returns every chunk.
/// </para>
/// </remarks>
internal sealed class CoefficientBuffer : IDisposable
{
    /// <summary>The coefficients of a block.</summary>
    internal const int BlockLength = 64;

    private const int ChunkCoefficients = 1 << 22;

    private readonly ComponentCoefficients[] _components;

    private CoefficientBuffer(ComponentCoefficients[] components)
    {
        _components = components;
    }

    /// <summary>Gets the number of components.</summary>
    internal int ComponentCount => _components.Length;

    /// <summary>Allocates the cleared coefficients of every block of every component of a frame, charged to the budget of a decode.</summary>
    /// <param name="frame">The frame header.</param>
    /// <param name="request">The request of the decode, whose buffer pool the memory comes from.</param>
    /// <returns>The buffer; the caller disposes it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="frame"/> or <paramref name="request"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The coefficients do not fit in the memory budget (PS0511).</exception>
    internal static CoefficientBuffer Create(JpegFrame frame, DecodeRequest request)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(request);
        ReadOnlySpan<JpegComponent> components = frame.Components;
        var holders = new ComponentCoefficients[components.Length];
        try
        {
            for (int i = 0; i < components.Length; i++)
            {
                holders[i] = new ComponentCoefficients(components[i].PaddedBlocksPerLine, components[i].PaddedBlocksPerColumn, request);
            }
        }
        catch
        {
            foreach (ComponentCoefficients? holder in holders)
            {
                holder?.Dispose();
            }

            throw;
        }

        return new CoefficientBuffer(holders);
    }

    /// <summary>Gets the blocks of a row of a component.</summary>
    /// <param name="component">The index of the component in the frame header.</param>
    /// <returns>The blocks per line.</returns>
    internal int GetBlocksPerLine(int component)
    {
        return _components[component].BlocksPerLine;
    }

    /// <summary>Gets the block rows of a component.</summary>
    /// <param name="component">The index of the component in the frame header.</param>
    /// <returns>The block rows.</returns>
    internal int GetBlockRows(int component)
    {
        return _components[component].BlockRows;
    }

    /// <summary>Gets the 64 coefficients of one block, in zigzag order.</summary>
    /// <param name="component">The index of the component in the frame header.</param>
    /// <param name="blockColumn">The block column, 0 to the blocks per line − 1.</param>
    /// <param name="blockRow">The block row, 0 to the block rows − 1.</param>
    /// <returns>The coefficients.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The block lies outside the component.</exception>
    internal Span<short> GetBlock(int component, int blockColumn, int blockRow)
    {
        ComponentCoefficients holder = _components[component];
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)blockColumn, (uint)holder.BlocksPerLine, nameof(blockColumn));
        return holder.GetRow(blockRow).Slice(blockColumn * BlockLength, BlockLength);
    }

    /// <summary>Gets the coefficients of a row of blocks of a component: the blocks one after the other.</summary>
    /// <param name="component">The index of the component in the frame header.</param>
    /// <param name="blockRow">The block row, 0 to the block rows − 1.</param>
    /// <returns>The coefficients, 64 per block.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The row lies outside the component.</exception>
    internal Span<short> GetRow(int component, int blockRow)
    {
        return _components[component].GetRow(blockRow);
    }

    /// <summary>Returns the memory to the pool.</summary>
    public void Dispose()
    {
        foreach (ComponentCoefficients holder in _components)
        {
            holder.Dispose();
        }
    }

    // The block rows of one component, in chunks of whole rows.
    private sealed class ComponentCoefficients : IDisposable
    {
        private readonly RentedBuffer<short>[] _chunks;
        private readonly short[][] _arrays;
        private readonly int _rowsPerChunk;
        private readonly int _rowLength;

        internal ComponentCoefficients(int blocksPerLine, int blockRows, DecodeRequest request)
        {
            BlocksPerLine = blocksPerLine;
            BlockRows = blockRows;
            _rowLength = blocksPerLine * BlockLength;
            _rowsPerChunk = Math.Max(1, ChunkCoefficients / _rowLength);
            int chunkCount = (blockRows + _rowsPerChunk - 1) / _rowsPerChunk;
            _chunks = new RentedBuffer<short>[chunkCount];
            _arrays = new short[chunkCount][];
            try
            {
                for (int i = 0; i < chunkCount; i++)
                {
                    int rows = Math.Min(_rowsPerChunk, blockRows - (i * _rowsPerChunk));
                    RentedBuffer<short> chunk = request.RentBuffer<short>(rows * _rowLength);
                    chunk.Span.Clear();
                    _chunks[i] = chunk;
                    _arrays[i] = chunk.Array;
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal int BlocksPerLine { get; }

        internal int BlockRows { get; }

        internal Span<short> GetRow(int blockRow)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)blockRow, (uint)BlockRows, nameof(blockRow));
            int chunk = blockRow / _rowsPerChunk;
            return _arrays[chunk].AsSpan((blockRow - (chunk * _rowsPerChunk)) * _rowLength, _rowLength);
        }

        public void Dispose()
        {
            foreach (RentedBuffer<short>? chunk in _chunks)
            {
                chunk?.Dispose();
            }
        }
    }
}
