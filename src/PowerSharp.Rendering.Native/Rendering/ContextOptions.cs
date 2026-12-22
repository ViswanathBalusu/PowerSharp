// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Threading;
using PowerSharp.Rendering.Native.Interop;

namespace PowerSharp.Rendering.Native.Rendering;

/// <summary>Turns the limits of a render into the options of a native context (spec 26 section 8, FR-NAT-072).</summary>
internal static class ContextOptions
{
    private const int DefaultThreads = 4;

    /// <summary>
    /// The options for the limits and the backend options of the caller. The core reads 0 as "default", so a limit of 0 is
    /// passed as 1, the smallest value it can enforce. Its display-list limits are 32-bit like the counts of the format; a
    /// larger limit never refuses a list.
    /// </summary>
    /// <param name="limits">The limits of the render.</param>
    /// <param name="backend">The options of the native backend, whose memory budget goes before that of the limits.</param>
    /// <param name="maxEffectRadiusPixels"><c>MaxEffectRadiusPoints</c> in pixels of the render.</param>
    internal static PsContextOptions Create(ResourceLimits limits, NativeBackendOptions backend, float maxEffectRadiusPixels)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(backend);
        int threads = backend.MaxThreads ?? (ParallelismPolicy.IsParallelismSupported ? Math.Min(DefaultThreads, Environment.ProcessorCount) : 1);
        return new PsContextOptions
        {
            MaxThreads = (uint)threads,
            MaxPixels = Wide(limits.MaxRenderPixels),
            MaxLayerDepth = Narrow(limits.MaxRasterLayerDepth),
            MaxLayerPixels = Wide(limits.MaxRasterLayerPixels),
            MaxIslandPixels = Wide(limits.MaxRasterIslandPixels),
            MemoryBudgetBytes = Wide(backend.MemoryBudgetBytes ?? limits.MemoryBudgetBytes),
            MaxEffectRadiusPx = maxEffectRadiusPixels,
            MaxDisplayListCommands = Narrow(limits.MaxDisplayListCommands),
            MaxDisplayListPathPoints = Narrow(limits.MaxDisplayListPathPoints),
            MaxDisplayListResourcesPerKind = Narrow(limits.MaxDisplayListResourcesPerKind),
            MaxSubListDepth = Narrow(limits.MaxSubListDepth),
        };
    }

    private static ulong Wide(long value)
    {
        return (ulong)Math.Max(value, 1);
    }

    private static uint Narrow(long value)
    {
        return (uint)Math.Clamp(value, 1, uint.MaxValue);
    }
}
