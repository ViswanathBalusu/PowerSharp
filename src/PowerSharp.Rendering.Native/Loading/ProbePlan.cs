// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using PowerSharp.Rendering.Native.Interop;

namespace PowerSharp.Rendering.Native.Loading;

/// <summary>The operating-system family that decides the library file name and the portable RID.</summary>
internal enum ProbeOs
{
    Windows,
    Linux,
    MacOS,
    Android,
    Ios,
    TvOs,
    MacCatalyst,
    Browser,
}

/// <summary>The facts about the running process that the probe plan depends on.</summary>
internal readonly record struct ProbePlatform(ProbeOs Os, Architecture Architecture, string RuntimeIdentifier)
{
    /// <summary>The platform of this process. The only OS branch of the binding (FR-PLT-013).</summary>
    internal static ProbePlatform Current { get; } = new(CurrentOs(), RuntimeInformation.ProcessArchitecture, RuntimeInformation.RuntimeIdentifier);

    /// <summary>The library is linked into the application (FR-NAT-092).</summary>
    internal bool IsStaticallyLinked => Os is ProbeOs.Ios or ProbeOs.TvOs or ProbeOs.MacCatalyst;

    /// <summary>The portable RID of spec 26 section 6.5; distro RIDs map to <c>linux-arch</c> or <c>linux-musl-arch</c>.</summary>
    internal string PortableRid
    {
        get
        {
            string system = Os switch
            {
                ProbeOs.Windows => "win",
                ProbeOs.MacOS => "osx",
                ProbeOs.Android => "android",
                ProbeOs.Ios => "ios",
                ProbeOs.TvOs => "tvos",
                ProbeOs.MacCatalyst => "maccatalyst",
                ProbeOs.Browser => "browser",
                _ => IsMusl ? "linux-musl" : "linux",
            };
            string architecture = Architecture switch
            {
                Architecture.X64 => "x64",
                Architecture.X86 => "x86",
                Architecture.Arm64 => "arm64",
                Architecture.Arm or Architecture.Armv6 => "arm",
                Architecture.RiscV64 => "riscv64",
                Architecture.LoongArch64 => "loongarch64",
                Architecture.Wasm => "wasm",
                Architecture.S390x => "s390x",
                Architecture.Ppc64le => "ppc64le",
                _ => "unknown",
            };
            return system + "-" + architecture;
        }
    }

    private bool IsMusl => RuntimeIdentifier.Contains("musl", StringComparison.Ordinal) || RuntimeIdentifier.StartsWith("alpine", StringComparison.Ordinal);

    private static ProbeOs CurrentOs()
    {
        // Mac Catalyst also answers true to IsIOS, so it is asked first.
        if (OperatingSystem.IsMacCatalyst())
        {
            return ProbeOs.MacCatalyst;
        }

        if (OperatingSystem.IsIOS())
        {
            return ProbeOs.Ios;
        }

        if (OperatingSystem.IsTvOS())
        {
            return ProbeOs.TvOs;
        }

        if (OperatingSystem.IsAndroid())
        {
            return ProbeOs.Android;
        }

        if (OperatingSystem.IsBrowser())
        {
            return ProbeOs.Browser;
        }

        if (OperatingSystem.IsWindows())
        {
            return ProbeOs.Windows;
        }

        return OperatingSystem.IsMacOS() ? ProbeOs.MacOS : ProbeOs.Linux;
    }
}

/// <summary>The candidates the resolver tries, in the order of FR-NAT-091.</summary>
internal static class ProbePlan
{
    /// <summary>The name that stands for the main program on statically linked platforms (FR-NAT-092).</summary>
    internal const string Internal = "__Internal";

    internal static IReadOnlyList<string> Create(string? libraryPath, string baseDirectory, ProbePlatform platform)
    {
        ArgumentNullException.ThrowIfNull(baseDirectory);
        if (platform.IsStaticallyLinked)
        {
            return [Internal];
        }

        string fileName = platform.Os switch
        {
            ProbeOs.Windows => NativeMethods.LibraryName + ".dll",
            ProbeOs.MacOS => "lib" + NativeMethods.LibraryName + ".dylib",
            _ => "lib" + NativeMethods.LibraryName + ".so",
        };
        var candidates = new List<string>(4);
        if (!string.IsNullOrEmpty(libraryPath))
        {
            candidates.Add(libraryPath);
        }

        candidates.Add(Path.Combine(baseDirectory, fileName));
        candidates.Add(Path.Combine(baseDirectory, "runtimes", platform.PortableRid, "native", fileName));
        candidates.Add(NativeMethods.LibraryName);
        return candidates;
    }
}
