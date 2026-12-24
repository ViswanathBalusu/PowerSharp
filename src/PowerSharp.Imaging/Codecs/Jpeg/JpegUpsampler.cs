// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Runtime.InteropServices;

namespace PowerSharp.Imaging.Codecs.Jpeg;

/// <summary>How the samples of one component are brought to the resolution of the image (FR-IMG-252).</summary>
internal enum JpegUpsampling
{
    /// <summary>The component has the resolution of the image; its rows are copied.</summary>
    Copy,

    /// <summary>
    /// Every sample is repeated: the pixel at <c>(x, y)</c> takes the sample at <c>(⌊x × Hi ÷ Hmax⌋, ⌊y × Vi ÷ Vmax⌋)</c>. This covers the
    /// ratios that are not 2:1 (3:1, 4:1, 3:2, 4:3, ...).
    /// </summary>
    Replicate,

    /// <summary>Triangular (fancy) upsampling by 2:1 horizontally; the component has the vertical resolution of the image (4:2:2).</summary>
    Horizontal,

    /// <summary>Triangular (fancy) upsampling by 2:1 vertically; the component has the horizontal resolution of the image (4:4:0).</summary>
    Vertical,

    /// <summary>Triangular (fancy) upsampling by 2:1 in both directions (4:2:0).</summary>
    Both,
}

/// <summary>
/// Brings the samples of one JPEG component to the resolution of the image, row by row (FR-IMG-252). Components with sampling factors
/// 1 to 4 in any combination are handled: a component whose ratio to the finest one (<c>Hmax ÷ Hi</c> and <c>Vmax ÷ Vi</c>) is 1 is
/// copied, one with a ratio of exactly 2 in one or both directions is upsampled with the triangular filter, and every other ratio
/// replicates samples.
/// </summary>
/// <remarks>
/// <para>
/// <b>Triangular filter.</b> A 2:1 upsampling gives each output sample three parts of the nearest input sample and one part of the
/// next nearest one on the same side: with <c>a</c> the input sample that the output sample lies in, <c>p</c> its neighbour before and
/// <c>n</c> the one after, the output pair of <c>a</c> is <c>(3a + p + 1) ÷ 4</c> and <c>(3a + n + 2) ÷ 4</c> (horizontal, integer
/// division), the output pair of a row <c>(3a + above + 1) ÷ 4</c> and <c>(3a + below + 2) ÷ 4</c> (vertical). In both directions the
/// vertical step is applied first without division, on sums <c>s = 3a + above</c> or <c>3a + below</c>, and the horizontal step then gives
/// <c>(3s + sp + 8) ÷ 16</c> and <c>(3s + sn + 7) ÷ 16</c>. The rounding constants alternate so that the average of a pair is not
/// biased. Neighbours outside the component repeat the edge sample, so the first and last samples keep their value. The component
/// is read only inside its own width and height (<see cref="JpegComponent.Width"/>, <see cref="JpegComponent.Height"/>), not in the
/// padding of its last blocks.
/// </para>
/// <para>
/// An upsampler belongs to one component of one decode and is not thread-safe: the 2:1 in both directions case keeps a row of sums.
/// </para>
/// </remarks>
internal sealed class JpegUpsampler
{
    private readonly JpegUpsampling _kind;
    private readonly int _imageWidth;
    private readonly int _componentWidth;
    private readonly int _componentHeight;
    private readonly int _vertical;
    private readonly int _maxVertical;
    private readonly int[]? _columns;
    private readonly int[]? _sums;

    /// <summary>Creates the upsampler of one component.</summary>
    /// <param name="component">The component, with its sampling factors and size.</param>
    /// <param name="maxHorizontal">The largest horizontal sampling factor of the frame.</param>
    /// <param name="maxVertical">The largest vertical sampling factor of the frame.</param>
    /// <param name="imageWidth">The width of the image in pixels.</param>
    internal JpegUpsampler(JpegComponent component, int maxHorizontal, int maxVertical, int imageWidth)
    {
        _imageWidth = imageWidth;
        _componentWidth = component.Width;
        _componentHeight = component.Height;
        _vertical = component.VerticalSampling;
        _maxVertical = maxVertical;
        bool sameHorizontal = component.HorizontalSampling == maxHorizontal;
        bool sameVertical = component.VerticalSampling == maxVertical;
        bool halfHorizontal = maxHorizontal == 2 * component.HorizontalSampling;
        bool halfVertical = maxVertical == 2 * component.VerticalSampling;
        if (sameHorizontal && sameVertical)
        {
            _kind = JpegUpsampling.Copy;
        }
        else if (halfHorizontal && sameVertical)
        {
            _kind = JpegUpsampling.Horizontal;
        }
        else if (sameHorizontal && halfVertical)
        {
            _kind = JpegUpsampling.Vertical;
        }
        else if (halfHorizontal && halfVertical)
        {
            _kind = JpegUpsampling.Both;
            _sums = new int[_componentWidth];
        }
        else
        {
            _kind = JpegUpsampling.Replicate;
            _columns = new int[imageWidth];
            for (int x = 0; x < _columns.Length; x++)
            {
                _columns[x] = Math.Min(x * component.HorizontalSampling / maxHorizontal, _componentWidth - 1);
            }
        }
    }

    /// <summary>Gets how the component is brought to the resolution of the image.</summary>
    internal JpegUpsampling Kind => _kind;

    /// <summary>Writes one row of the image from the samples of the component.</summary>
    /// <param name="plane">The sample plane of the component, as <see cref="JpegDecodedFrame.GetPlane"/> returns it.</param>
    /// <param name="row">The row of the image, from 0 to the height of the image minus 1.</param>
    /// <param name="destination">Receives the samples; it holds at least the width of the image.</param>
    internal void ReadRow(RasterImage plane, int row, Span<byte> destination)
    {
        ReadRow<byte>(plane, row, destination);
    }

    /// <summary>Writes one row of the image for planes of 16 bits a sample (12-bit precision, FR-IMG-264), as the overload for bytes does.</summary>
    /// <param name="plane">The plane of the component, <see cref="PixelFormat.Gray16"/>.</param>
    /// <param name="row">The row of the image.</param>
    /// <param name="destination">Receives the samples.</param>
    internal void ReadRow(RasterImage plane, int row, Span<ushort> destination)
    {
        ReadRow<ushort>(plane, row, destination);
    }

    private static ReadOnlySpan<T> Row<T>(RasterImage plane, int row)
        where T : unmanaged, IBinaryInteger<T>
    {
        return MemoryMarshal.Cast<byte, T>(plane.GetRowSpan(row));
    }

    private void ReadRow<T>(RasterImage plane, int row, Span<T> destination)
        where T : unmanaged, IBinaryInteger<T>
    {
        ArgumentNullException.ThrowIfNull(plane);
        Span<T> output = destination[.._imageWidth];
        switch (_kind)
        {
            case JpegUpsampling.Copy:
                Row<T>(plane, row)[.._imageWidth].CopyTo(output);
                break;
            case JpegUpsampling.Replicate:
                Replicate(Row<T>(plane, Math.Min(row * _vertical / _maxVertical, _componentHeight - 1)), output);
                break;
            case JpegUpsampling.Horizontal:
                Horizontal(Row<T>(plane, row), output);
                break;
            case JpegUpsampling.Vertical:
                Vertical(plane, row, output);
                break;
            default:
                Both(plane, row, output);
                break;
        }
    }

    private void Replicate<T>(ReadOnlySpan<T> source, Span<T> output)
        where T : unmanaged, IBinaryInteger<T>
    {
        int[] columns = _columns!;
        for (int x = 0; x < output.Length; x++)
        {
            output[x] = source[columns[x]];
        }
    }

    // out[2i] = (3 in[i] + in[i-1] + 1) >> 2, out[2i+1] = (3 in[i] + in[i+1] + 2) >> 2, with the edge sample repeated.
    private void Horizontal<T>(ReadOnlySpan<T> source, Span<T> output)
        where T : unmanaged, IBinaryInteger<T>
    {
        int last = _componentWidth - 1;
        for (int x = 0; x < output.Length; x++)
        {
            int i = x >> 1;
            int near = int.CreateTruncating(source[i]);
            output[x] = (x & 1) == 0
                ? T.CreateTruncating(((3 * near) + int.CreateTruncating(source[Math.Max(i - 1, 0)]) + 1) >> 2)
                : T.CreateTruncating(((3 * near) + int.CreateTruncating(source[Math.Min(i + 1, last)]) + 2) >> 2);
        }
    }

    // out[2j] = (3 in[j] + in[j-1] + 1) >> 2, out[2j+1] = (3 in[j] + in[j+1] + 2) >> 2 on rows, with the edge row repeated.
    private void Vertical<T>(RasterImage plane, int row, Span<T> output)
        where T : unmanaged, IBinaryInteger<T>
    {
        int j = row >> 1;
        bool upper = (row & 1) == 0;
        ReadOnlySpan<T> near = Row<T>(plane, j);
        ReadOnlySpan<T> far = Row<T>(plane, upper ? Math.Max(j - 1, 0) : Math.Min(j + 1, _componentHeight - 1));
        int bias = upper ? 1 : 2;
        for (int x = 0; x < output.Length; x++)
        {
            output[x] = T.CreateTruncating(((3 * int.CreateTruncating(near[x])) + int.CreateTruncating(far[x]) + bias) >> 2);
        }
    }

    // Vertical sums s[i] = 3 near[i] + far[i], then out[2i] = (3 s[i] + s[i-1] + 8) >> 4 and out[2i+1] = (3 s[i] + s[i+1] + 7) >> 4.
    private void Both<T>(RasterImage plane, int row, Span<T> output)
        where T : unmanaged, IBinaryInteger<T>
    {
        int[] sums = _sums!;
        int j = row >> 1;
        ReadOnlySpan<T> near = Row<T>(plane, j);
        ReadOnlySpan<T> far = Row<T>(plane, (row & 1) == 0 ? Math.Max(j - 1, 0) : Math.Min(j + 1, _componentHeight - 1));
        int last = _componentWidth - 1;
        int needed = Math.Min(_componentWidth, (output.Length + 1) >> 1);
        for (int i = 0; i < needed; i++)
        {
            sums[i] = (3 * int.CreateTruncating(near[i])) + int.CreateTruncating(far[i]);
        }

        for (int x = 0; x < output.Length; x++)
        {
            int i = x >> 1;
            int sum = 3 * sums[i];
            output[x] = (x & 1) == 0
                ? T.CreateTruncating((sum + sums[Math.Max(i - 1, 0)] + 8) >> 4)
                : T.CreateTruncating((sum + sums[Math.Min(i + 1, last)] + 7) >> 4);
        }
    }
}
