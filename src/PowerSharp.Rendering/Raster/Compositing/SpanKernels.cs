// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Rendering.Raster.Compositing;

/// <content>The kernels by the set that <see cref="RasterSimd"/> chose. All sets give the same bytes.</content>
internal static partial class SpanKernels
{
    /// <summary>Sets every pixel of <paramref name="destination"/> to one premultiplied colour.</summary>
    internal static void Fill(SimdKernelSet kernels, Span<byte> destination, byte red, byte green, byte blue, byte alpha)
    {
        switch (kernels)
        {
            case SimdKernelSet.Vector512:
                FillVector512(destination, Pack(red, green, blue, alpha));
                break;
            case SimdKernelSet.Vector256:
                FillVector256(destination, Pack(red, green, blue, alpha));
                break;
            case SimdKernelSet.Vector128:
                FillVector128(destination, Pack(red, green, blue, alpha));
                break;
            default:
                FillScalar(destination, red, green, blue, alpha);
                break;
        }
    }

    /// <summary>Composites one constant premultiplied colour, coverage already applied, source-over onto <paramref name="destination"/>.</summary>
    internal static void SourceOverSolid(SimdKernelSet kernels, Span<byte> destination, byte red, byte green, byte blue, byte alpha)
    {
        switch (kernels)
        {
            case SimdKernelSet.Vector512:
                SourceOverSolidVector512(destination, red, green, blue, alpha);
                break;
            case SimdKernelSet.Vector256:
                SourceOverSolidVector256(destination, red, green, blue, alpha);
                break;
            case SimdKernelSet.Vector128:
                SourceOverSolidVector128(destination, red, green, blue, alpha);
                break;
            default:
                SourceOverSolidScalar(destination, red, green, blue, alpha);
                break;
        }
    }

    /// <summary>Composites a row of premultiplied colours, each first multiplied by a coverage, source-over onto <paramref name="destination"/>.</summary>
    internal static void SourceOverRow(SimdKernelSet kernels, Span<byte> destination, ReadOnlySpan<byte> source, byte coverage)
    {
        switch (kernels)
        {
            case SimdKernelSet.Vector512:
                SourceOverRowVector512(destination, source, coverage);
                break;
            case SimdKernelSet.Vector256:
                SourceOverRowVector256(destination, source, coverage);
                break;
            case SimdKernelSet.Vector128:
                SourceOverRowVector128(destination, source, coverage);
                break;
            default:
                SourceOverRowScalar(destination, source, coverage);
                break;
        }
    }

    /// <summary>Multiplies values by a coverage.</summary>
    internal static void Multiply(SimdKernelSet kernels, Span<byte> values, byte coverage)
    {
        switch (kernels)
        {
            case SimdKernelSet.Vector512:
                MultiplyVector512(values, coverage);
                break;
            case SimdKernelSet.Vector256:
                MultiplyVector256(values, coverage);
                break;
            case SimdKernelSet.Vector128:
                MultiplyVector128(values, coverage);
                break;
            default:
                MultiplyScalar(values, coverage);
                break;
        }
    }

    /// <summary>Multiplies every channel of pixels by the value that a mask has for the pixel.</summary>
    internal static void MultiplyMask(SimdKernelSet kernels, Span<byte> destination, ReadOnlySpan<byte> mask)
    {
        switch (kernels)
        {
            case SimdKernelSet.Vector512:
                MultiplyMaskVector512(destination, mask);
                break;
            case SimdKernelSet.Vector256:
                MultiplyMaskVector256(destination, mask);
                break;
            case SimdKernelSet.Vector128:
                MultiplyMaskVector128(destination, mask);
                break;
            default:
                MultiplyMaskScalar(destination, mask);
                break;
        }
    }
}
