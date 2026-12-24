// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Rendering.Native.Rendering;

/// <summary>
/// The kernels that a test forces (FR-NAT-152). <c>PS_NATIVE_FORCE_SIMD</c> counts only while the switch <see cref="SwitchName"/> is set, which
/// only test projects do, so the environment of an application never changes how it draws.
/// </summary>
internal static class ForcedSimd
{
    /// <summary>The AppContext switch that lets the variable count.</summary>
    internal const string SwitchName = "PowerSharp.Rendering.Native.AllowForcedSimd";

    /// <summary>The environment variable: <c>scalar</c>, <c>sse41</c>, <c>avx2</c>, <c>avx512</c> or <c>neon</c>.</summary>
    internal const string VariableName = "PS_NATIVE_FORCE_SIMD";

    /// <summary>A value that the core refuses, for a name that is none of the five: a test must not run with other kernels than it asked for.</summary>
    internal const uint Unknown = uint.MaxValue;

    /// <summary>Gets the value of <c>PsContextOptions.simd_override</c>: 0 lets the core choose.</summary>
    internal static uint Current
    {
        get
        {
            if (!AppContext.TryGetSwitch(SwitchName, out bool isAllowed) || !isAllowed)
            {
                return 0;
            }

            return Environment.GetEnvironmentVariable(VariableName) switch
            {
                null or "" => 0,
                "scalar" => 1,
                "sse41" => 2,
                "avx2" => 3,
                "avx512" => 4,
                "neon" => 5,
                _ => Unknown,
            };
        }
    }
}
