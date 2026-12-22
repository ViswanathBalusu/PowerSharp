// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace PowerSharp.Rendering.Native.Interop;

/// <summary>The only import of the binding (FR-NAT-090): everything else is reached through the table it returns.</summary>
// SAFETY: the one parameter that is a pointer is an out slot the caller provides; the library writes a pointer to its static table or nothing.
internal static unsafe partial class NativeMethods
{
    /// <summary>The library name that the resolver of <c>NativeLibraryLoader</c> answers to.</summary>
    internal const string LibraryName = "powersharp_render";

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [DefaultDllImportSearchPaths(DllImportSearchPath.ApplicationDirectory | DllImportSearchPath.SafeDirectories)]
    internal static partial PsStatus ps_get_api(ushort major, ushort minMinor, PsApi** table);
}
