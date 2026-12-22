// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Rendering.Native;

/// <summary>What the load of the native rendering core found (FR-NAT-099).</summary>
/// <param name="Loaded">The library is loaded and speaks an ABI this binding reads.</param>
/// <param name="Version">The version string of the library, or <see langword="null"/> when not loaded.</param>
/// <param name="AbiMajor">The ABI major of the library, 0 when not loaded.</param>
/// <param name="AbiMinor">The ABI minor of the library, 0 when not loaded.</param>
/// <param name="CpuFeatures">The <c>PS_CPU_*</c> bits the core detected, 0 when not loaded.</param>
/// <param name="EnabledByGate">The gate enables the core for this platform and CPU.</param>
/// <param name="Diagnostics">The diagnostics of the load attempt.</param>
public sealed record NativeCoreStatus(
    bool Loaded,
    string? Version,
    int AbiMajor,
    int AbiMinor,
    ulong CpuFeatures,
    bool EnabledByGate,
    IReadOnlyList<Diagnostic> Diagnostics);
