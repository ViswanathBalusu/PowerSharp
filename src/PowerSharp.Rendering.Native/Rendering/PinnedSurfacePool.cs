// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using PowerSharp.Rendering.Native.Interop;

namespace PowerSharp.Rendering.Native.Rendering;

/// <summary>A rented target surface: premultiplied RGBA8 rows on the pinned object heap, each starting on a 64-byte boundary.</summary>
internal sealed class PinnedSurface : IDisposable
{
    private readonly PinnedSurfacePool _pool;
    private readonly int _offset;
    private byte[]? _array;

    internal PinnedSurface(PinnedSurfacePool pool, byte[] array, int offset, int width, int height, int stride)
    {
        _pool = pool;
        _array = array;
        _offset = offset;
        Width = width;
        Height = height;
        Stride = stride;
        Address = Marshal.UnsafeAddrOfPinnedArrayElement(array, offset);
    }

    internal int Width { get; }

    internal int Height { get; }

    internal int Stride { get; }

    /// <summary>The address of the first pixel; it never changes, the pinned object heap is not compacted.</summary>
    internal nint Address { get; }

    internal Span<byte> Pixels
    {
        get
        {
            ObjectDisposedException.ThrowIf(_array is null, this);
            return _array.AsSpan(_offset, Stride * Height);
        }
    }

    /// <summary>The descriptor to pass to the core; valid until <see cref="Dispose"/>.</summary>
    // SAFETY: the address points into the pinned array this object holds, which covers Stride * Height bytes.
    internal unsafe PsSurfaceDesc Describe()
    {
        ObjectDisposedException.ThrowIf(_array is null, this);
        return new PsSurfaceDesc { Pixels = (byte*)Address, Width = (uint)Width, Height = (uint)Height, Stride = (nuint)Stride, Format = PinnedSurfacePool.FormatRgba8Premultiplied };
    }

    public void Dispose()
    {
        byte[]? array = Interlocked.Exchange(ref _array, null);
        if (array is not null)
        {
            _pool.Return(array);
        }
    }
}

/// <summary>Keeps pinned arrays for reuse, up to a byte budget (FR-NAT-096).</summary>
internal sealed class PinnedSurfacePool(long maxRetainedBytes = PinnedSurfacePool.DefaultRetainedBytes)
{
    internal const long DefaultRetainedBytes = 64L * 1024 * 1024;

    /// <summary><c>PS_FORMAT_RGBA8_PREMUL</c>.</summary>
    internal const uint FormatRgba8Premultiplied = 1;

    private const int Alignment = 64;

    /// <summary>The most bytes of the rows of a surface.</summary>
    internal static readonly long MaxSurfaceBytes = Array.MaxLength - (Alignment - 1);

    private readonly Lock _gate = new();
    private readonly List<byte[]> _free = [];
    private long _retained;

    internal long RetainedBytes
    {
        get
        {
            lock (_gate)
            {
                return _retained;
            }
        }
    }

    /// <summary>Rents a surface whose contents are undefined. The caller has checked the pixel limits.</summary>
    internal PinnedSurface Rent(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        long stride = ((width * 4L) + Alignment - 1) & ~(long)(Alignment - 1);
        long needed = (stride * height) + Alignment - 1;
        if (stride > int.MaxValue || needed > Array.MaxLength)
        {
            throw new ArgumentOutOfRangeException(nameof(height), height, "The surface does not fit in one array.");
        }

        byte[] array = Take((int)needed) ?? GC.AllocateUninitializedArray<byte>((int)needed, pinned: true);
        nint start = Marshal.UnsafeAddrOfPinnedArrayElement(array, 0);
        int offset = (int)((Alignment - (start % Alignment)) % Alignment);
        return new PinnedSurface(this, array, offset, width, height, (int)stride);
    }

    internal void Return(byte[] array)
    {
        lock (_gate)
        {
            if (_retained + array.Length <= maxRetainedBytes)
            {
                _free.Add(array);
                _retained += array.Length;
            }
        }
    }

    /// <summary>The smallest retained array that holds <paramref name="needed"/> bytes and is at most twice as long.</summary>
    private byte[]? Take(int needed)
    {
        lock (_gate)
        {
            int best = -1;
            for (int i = 0; i < _free.Count; i++)
            {
                int length = _free[i].Length;
                if (length >= needed && length / 2 <= needed && (best < 0 || length < _free[best].Length))
                {
                    best = i;
                }
            }

            if (best < 0)
            {
                return null;
            }

            byte[] array = _free[best];
            _free.RemoveAt(best);
            _retained -= array.Length;
            return array;
        }
    }
}
