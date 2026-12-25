// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using PowerSharp.Rendering.Native.Rendering;

namespace PowerSharp.Rendering.Native.Tests.Rendering;

/// <summary>Forces the kernels of the core for a test (T26.11.05). The switch and the variable hold for the process, so its tests do not run in parallel.</summary>
internal sealed class SimdScope : IDisposable
{
    private readonly string? _before = Environment.GetEnvironmentVariable(ForcedSimd.VariableName);

    /// <summary>Sets the variable.</summary>
    /// <param name="level">The value; <see langword="null"/> removes the variable.</param>
    /// <param name="isAllowed">Whether the switch is set, without which the variable is ignored.</param>
    public SimdScope(string? level, bool isAllowed = true)
    {
        Environment.SetEnvironmentVariable(ForcedSimd.VariableName, level);
        AppContext.SetSwitch(ForcedSimd.SwitchName, isAllowed);
    }

    /// <summary>Gets a level that no library for this processor architecture has.</summary>
    public static string Foreign => RuntimeInformation.ProcessArchitecture is Architecture.X64 or Architecture.X86 ? "neon" : "avx2";

    /// <summary>Gets the levels that the core has for a processor. It has no kernels for AVX-512 (T26.11.06).</summary>
    /// <param name="features">The <c>PS_CPU_*</c> bits that the core found.</param>
    /// <returns>The values of the variable, the reference path first.</returns>
    public static IReadOnlyList<string> Available(ulong features)
    {
        List<string> levels = ["scalar"];
        foreach ((string level, int bit) in new[] { ("sse41", 1), ("avx2", 2), ("neon", 16) })
        {
            if ((features & (1UL << bit)) != 0)
            {
                levels.Add(level);
            }
        }

        return levels;
    }

    public void Dispose()
    {
        AppContext.SetSwitch(ForcedSimd.SwitchName, false);
        Environment.SetEnvironmentVariable(ForcedSimd.VariableName, _before);
    }
}
