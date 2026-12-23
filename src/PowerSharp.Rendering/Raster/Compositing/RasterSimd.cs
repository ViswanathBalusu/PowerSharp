// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Runtime.Intrinsics;

namespace PowerSharp.Rendering.Raster.Compositing;

/// <summary>The set of kernels that a backend instance composites with.</summary>
internal enum SimdKernelSet : byte
{
    /// <summary>The scalar kernels: plain integer arithmetic on one channel at a time.</summary>
    Scalar = 0,

    /// <summary>The <see cref="Vector128"/> kernels: four pixels per step in 16-bit lanes.</summary>
    Vector128 = 1,
}

/// <summary>
/// Selects the kernels of the span compositor for one backend instance (spec 25, FR-RAS-046, RR-RAS-012, TR-RAS-011). Every set gives
/// byte-identical surfaces; the choice only changes the speed.
/// </summary>
/// <remarks>
/// <para>
/// <b>Forcing.</b> A forced width of 0 selects the scalar kernels and 128, 256 or 512 the widest kernels that exist for that width.
/// Only the scalar and the <see cref="Vector128"/> kernels exist so far (T25.01.06), so 256 and 512 fall back to <see cref="Vector128"/>;
/// the wide kernels of S25.17 take the two widths over without a change of the contract. A forced width is honoured whether or not the
/// hardware accelerates it, because the kernels are correct on every machine and the equivalence tests need to run them everywhere. Any
/// other width is refused.
/// </para>
/// <para>
/// <b>Default.</b> Without a forced width the selection follows the hardware: <see cref="Vector128"/> when
/// <see cref="Vector128.IsHardwareAccelerated"/> is true, otherwise scalar. The default of the forced width of a backend comes from the
/// <see cref="AppContext"/> value <c>PowerSharp.Rendering.Raster.ForceSimdWidth</c> (<see cref="ForceWidthSwitch"/>): an integer 0, 128,
/// 256 or 512, given as a number or as a string of digits, read by <see cref="ReadForcedWidthSwitch"/>.
/// </para>
/// <para>The kernels use only the cross-platform <c>Vector128&lt;T&gt;</c> operations, so the same code runs on x64, Arm64 and browser-wasm.</para>
/// </remarks>
internal readonly struct RasterSimd : IEquatable<RasterSimd>
{
    /// <summary>The name of the <see cref="AppContext"/> value that sets the default forced width.</summary>
    internal const string ForceWidthSwitch = "PowerSharp.Rendering.Raster.ForceSimdWidth";

    private RasterSimd(SimdKernelSet kernels, int requestedWidth)
    {
        Kernels = kernels;
        RequestedWidth = requestedWidth;
    }

    /// <summary>Gets the selection that follows the hardware (no forced width).</summary>
    internal static RasterSimd Automatic => Select(null);

    /// <summary>Gets the kernel set in use.</summary>
    internal SimdKernelSet Kernels { get; }

    /// <summary>Gets the forced width that was asked for (0, 128, 256 or 512), or −1 when the selection follows the hardware.</summary>
    internal int RequestedWidth { get; }

    /// <summary>Gets the width in bits of the kernels in use: 0 for the scalar kernels and 128 for the <see cref="Vector128"/> kernels.</summary>
    internal int Width => Kernels == SimdKernelSet.Vector128 ? 128 : 0;

    /// <summary>Names the selection for diagnostics and telemetry, for example <c>vector128 (automatic)</c> or <c>scalar (forced 0)</c>.</summary>
    internal string Describe()
    {
        string kernels = Kernels == SimdKernelSet.Vector128 ? "vector128" : "scalar";
        return RequestedWidth < 0 ? kernels + " (automatic)" : string.Create(CultureInfo.InvariantCulture, $"{kernels} (forced {RequestedWidth})");
    }

    /// <summary>Tells whether a width can be forced: 0, 128, 256 or 512.</summary>
    /// <param name="width">The width.</param>
    /// <returns><see langword="true"/> for a width that <see cref="Select"/> accepts.</returns>
    internal static bool IsValidForcedWidth(int width)
    {
        return width is 0 or 128 or 256 or 512;
    }

    /// <summary>Selects the kernels.</summary>
    /// <param name="forcedWidth">The forced width (0, 128, 256 or 512), or <see langword="null"/> to follow the hardware.</param>
    /// <returns>The selection.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="forcedWidth"/> is not <see langword="null"/>, 0, 128, 256 or 512.</exception>
    internal static RasterSimd Select(int? forcedWidth)
    {
        if (forcedWidth is not { } width)
        {
            return new RasterSimd(Vector128.IsHardwareAccelerated ? SimdKernelSet.Vector128 : SimdKernelSet.Scalar, -1);
        }

        if (!IsValidForcedWidth(width))
        {
            throw new ArgumentOutOfRangeException(nameof(forcedWidth), width, "A forced SIMD width must be 0, 128, 256 or 512.");
        }

        return new RasterSimd(width == 0 ? SimdKernelSet.Scalar : SimdKernelSet.Vector128, width);
    }

    /// <summary>
    /// Reads the forced width from the <see cref="AppContext"/> value <see cref="ForceWidthSwitch"/>. A value that is missing, is not an
    /// integer or is not a valid width counts as no forcing.
    /// </summary>
    /// <returns>The forced width, or <see langword="null"/> when the selection should follow the hardware.</returns>
    internal static int? ReadForcedWidthSwitch()
    {
        object? data = AppContext.GetData(ForceWidthSwitch);
        int width;
        switch (data)
        {
            case int number:
                width = number;
                break;
            case string text when int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed):
                width = parsed;
                break;
            default:
                return null;
        }

        return IsValidForcedWidth(width) ? width : null;
    }

    /// <inheritdoc/>
    public bool Equals(RasterSimd other)
    {
        return Kernels == other.Kernels && RequestedWidth == other.RequestedWidth;
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is RasterSimd other && Equals(other);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(Kernels, RequestedWidth);
    }

    /// <summary>Compares two selections.</summary>
    /// <param name="left">The first selection.</param>
    /// <param name="right">The second selection.</param>
    /// <returns><see langword="true"/> when both name the same kernels and the same forced width.</returns>
    public static bool operator ==(RasterSimd left, RasterSimd right)
    {
        return left.Equals(right);
    }

    /// <summary>Compares two selections.</summary>
    /// <param name="left">The first selection.</param>
    /// <param name="right">The second selection.</param>
    /// <returns><see langword="true"/> when the selections differ.</returns>
    public static bool operator !=(RasterSimd left, RasterSimd right)
    {
        return !left.Equals(right);
    }
}
