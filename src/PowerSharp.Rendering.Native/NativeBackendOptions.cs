// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Rendering.Native;

/// <summary>How the native rendering core is loaded and used (spec 26 section 3.3).</summary>
/// <param name="Mode">Whether the gate decides, the core is preferred or it is not used.</param>
/// <param name="LibraryPath">A library file to try first, or <see langword="null"/>. The library is loaded once per process.</param>
/// <param name="MaxThreads">Threads of one page render, 1 to 64, or <see langword="null"/> for the default.</param>
/// <param name="MemoryBudgetBytes">The memory budget of a context, or <see langword="null"/> for the default.</param>
public sealed record NativeBackendOptions(
    NativeMode Mode = NativeMode.Auto,
    string? LibraryPath = null,
    int? MaxThreads = null,
    long? MemoryBudgetBytes = null)
{
    private const int MaxThreadCount = 64;

    /// <summary>Checks the values.</summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="Mode"/> is not a defined value, <see cref="MaxThreads"/> is outside 1 to 64 or
    /// <see cref="MemoryBudgetBytes"/> is not positive.
    /// </exception>
    public void Validate()
    {
        if (!Enum.IsDefined(Mode))
        {
            throw new ArgumentOutOfRangeException(nameof(Mode), Mode, "The mode is not a NativeMode value.");
        }

        if (MaxThreads is < 1 or > MaxThreadCount)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxThreads), MaxThreads, "MaxThreads is 1 to 64.");
        }

        if (MemoryBudgetBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(MemoryBudgetBytes), MemoryBudgetBytes, "The memory budget is positive.");
        }
    }
}
