// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Text;

/// <summary>
/// The read-only defaults of <c>PowerSharp.Text</c> (chapter 12 section 3.3, FR-LYT-048). There is no global mutable configuration:
/// the defaults are values that are created once and never change.
/// </summary>
public static class PowerSharpTextDefaults
{
    private static readonly Lazy<FontProvider> s_fontProvider = new(CreateFontProvider, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>
    /// Gets the default font provider: a provider of the system fonts of the host with the built-in substitutions and fallbacks
    /// (<see cref="FontOptions.Default"/>). It is created on first use, which scans the system font folders, and is then shared by
    /// every caller of the process; it is thread-safe and ignores <see cref="FontProvider.Dispose"/>. Its diagnostics are discarded:
    /// create a provider with a sink to see them.
    /// </summary>
    public static FontProvider FontProvider => s_fontProvider.Value;

    private static FontProvider CreateFontProvider()
    {
        return FontProvider.CreateCore(FontOptions.Default, new DiagnosticsReporter(DiagnosticsSinks.Null), isShared: true);
    }
}
