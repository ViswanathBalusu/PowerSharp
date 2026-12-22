// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Rendering.Native.Diagnostics;

/// <summary>The codes of the native core (spec 26 section 8), taken from the generated descriptors of the chapter 05 registry.</summary>
internal static class NativeDiagnosticCodes
{
    /// <summary>PS2601.</summary>
    public static DiagnosticCode LibraryUnavailable => DiagnosticDescriptors.NativeLibraryUnavailable.Code;

    /// <summary>PS2602.</summary>
    public static DiagnosticCode VersionMismatch => DiagnosticDescriptors.NativeVersionMismatch.Code;

    /// <summary>PS2603.</summary>
    public static DiagnosticCode ContextFailed => DiagnosticDescriptors.NativeContextFailed.Code;

    /// <summary>PS2604.</summary>
    public static DiagnosticCode RenderFallback => DiagnosticDescriptors.NativeRenderFallback.Code;

    /// <summary>PS2605.</summary>
    public static DiagnosticCode NotEnabledByGate => DiagnosticDescriptors.NativeNotEnabledByGate.Code;
}
