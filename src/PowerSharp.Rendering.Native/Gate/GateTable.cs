// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Rendering.Native.Gate;

/// <summary>A platform the gate enables: the RID and the <c>PS_CPU_*</c> bits the CPU must have.</summary>
internal readonly record struct GateEntry(string Rid, ulong RequiredCpuFeatures);

/// <summary>The gate decisions of this package version (spec 26 section 4.7).</summary>
internal static class GateTable
{
    /// <summary>Empty until S26.15 runs the gate, so <c>Auto</c> stays managed.</summary>
    internal static IReadOnlyList<GateEntry> Entries { get; } = [];

    internal static bool IsEnabled(IReadOnlyList<GateEntry> entries, string rid, ulong cpuFeatures)
    {
        for (int i = 0; i < entries.Count; i++)
        {
            if (string.Equals(entries[i].Rid, rid, StringComparison.Ordinal) && (cpuFeatures & entries[i].RequiredCpuFeatures) == entries[i].RequiredCpuFeatures)
            {
                return true;
            }
        }

        return false;
    }
}
