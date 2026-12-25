// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Effects;

/// <summary>One 16-bit sample per pixel: the alpha that shadows are made of. A <see cref="Surface16"/> holds four times the memory, for three channels that are always 0.</summary>
internal sealed class AlphaPlane : IDisposable
{
    private readonly RentedBuffer<ushort> _buffer;

    private AlphaPlane(RentedBuffer<ushort> buffer, int width, int height)
    {
        _buffer = buffer;
        Width = width;
        Height = height;
    }

    /// <summary>Gets the width in pixels, which is also the number of samples from one row to the next.</summary>
    internal int Width { get; }

    /// <summary>Gets the height in pixels.</summary>
    internal int Height { get; }

    /// <summary>Gets all samples, row by row.</summary>
    internal Span<ushort> Samples => _buffer.Span;

    /// <summary>Rents a plane whose samples are 0.</summary>
    /// <param name="context">The context of the render, whose budget is charged.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <returns>The plane, which the caller disposes.</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The plane does not fit in the memory budget.</exception>
    internal static AlphaPlane Rent(RenderContext context, int width, int height)
    {
        RentedBuffer<ushort> buffer = context.Budget.Buffers.Rent<ushort>(checked(width * height));
        buffer.Span.Clear();
        return new AlphaPlane(buffer, width, height);
    }

    /// <summary>Gets the samples of a row.</summary>
    /// <param name="y">The row.</param>
    internal Span<ushort> GetRow(int y)
    {
        return Samples.Slice(checked(y * Width), Width);
    }

    /// <summary>Returns the samples.</summary>
    public void Dispose()
    {
        _buffer.Dispose();
    }
}

/// <summary>The alpha of a surface or a plane as 16-bit samples, whatever its storage is.</summary>
internal readonly struct AlphaRows
{
    private readonly Surface? _surface;
    private readonly Surface16? _surface16;
    private readonly AlphaPlane? _plane;

    /// <summary>Reads the alpha of an 8-bit surface, widened.</summary>
    internal AlphaRows(Surface surface)
    {
        _surface = surface;
        Width = surface.Width;
        Height = surface.Height;
    }

    /// <summary>Reads the alpha of a 16-bit surface.</summary>
    internal AlphaRows(Surface16 surface)
    {
        _surface16 = surface;
        Width = surface.Width;
        Height = surface.Height;
    }

    /// <summary>Reads a plane.</summary>
    internal AlphaRows(AlphaPlane plane)
    {
        _plane = plane;
        Width = plane.Width;
        Height = plane.Height;
    }

    /// <summary>Gets the width in pixels.</summary>
    internal int Width { get; }

    /// <summary>Gets the height in pixels.</summary>
    internal int Height { get; }

    /// <summary>Copies the alpha of a row.</summary>
    /// <param name="y">The row.</param>
    /// <param name="destination">Receives <see cref="Width"/> samples.</param>
    internal void CopyRow(int y, Span<ushort> destination)
    {
        Span<ushort> to = destination[..Width];
        if (_plane is not null)
        {
            _plane.GetRow(y).CopyTo(to);
        }
        else if (_surface16 is not null)
        {
            ReadOnlySpan<ushort> from = _surface16.GetRow(y);
            for (int x = 0; x < to.Length; x++)
            {
                to[x] = from[(x * Surface16.SamplesPerPixel) + 3];
            }
        }
        else
        {
            ReadOnlySpan<byte> from = _surface!.GetRow(y);
            for (int x = 0; x < to.Length; x++)
            {
                to[x] = Surface16.Widen(from[(x * Surface.BytesPerPixel) + 3]);
            }
        }
    }
}
