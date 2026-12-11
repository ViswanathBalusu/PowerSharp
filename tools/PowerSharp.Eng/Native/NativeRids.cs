// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.InteropServices;

namespace PowerSharp.Eng.Native;

/// <summary>One row of the RID table of spec 26 section 6.5.</summary>
/// <param name="Rid">The .NET runtime identifier, for example <c>win-x64</c>.</param>
/// <param name="Triple">The Rust target triple.</param>
/// <param name="Artifact">The file name of the native asset that the package ships for the RID.</param>
internal sealed record NativeRid(string Rid, string Triple, string Artifact);

/// <summary>The RID to Rust target to artifact table of spec 26 section 6.5 (T02.07.02; the same table is repeated in <c>native/xtask</c> by T26.01.06).</summary>
internal static class NativeRids
{
    private const string Dll = "powersharp_render.dll";
    private const string So = "libpowersharp_render.so";
    private const string Dylib = "libpowersharp_render.dylib";
    private const string Static = "libpowersharp_render.a";

    /// <summary>Every RID of the table, in the order of the spec.</summary>
    public static IReadOnlyList<NativeRid> All { get; } =
    [
        new("win-x64", "x86_64-pc-windows-msvc", Dll),
        new("win-x86", "i686-pc-windows-msvc", Dll),
        new("win-arm64", "aarch64-pc-windows-msvc", Dll),
        new("linux-x64", "x86_64-unknown-linux-gnu", So),
        new("linux-arm64", "aarch64-unknown-linux-gnu", So),
        new("linux-arm", "armv7-unknown-linux-gnueabihf", So),
        new("linux-musl-x64", "x86_64-unknown-linux-musl", So),
        new("linux-musl-arm64", "aarch64-unknown-linux-musl", So),
        new("osx-x64", "x86_64-apple-darwin", Dylib),
        new("osx-arm64", "aarch64-apple-darwin", Dylib),
        new("android-arm64", "aarch64-linux-android", So),
        new("android-x64", "x86_64-linux-android", So),
        new("android-arm", "armv7-linux-androideabi", So),
        new("android-x86", "i686-linux-android", So),
        new("ios-arm64", "aarch64-apple-ios", Static),
        new("iossimulator-arm64", "aarch64-apple-ios-sim", Static),
        new("iossimulator-x64", "x86_64-apple-ios", Static),
        new("tvos-arm64", "aarch64-apple-tvos", Static),
        new("tvossimulator-arm64", "aarch64-apple-tvos-sim", Static),
        new("maccatalyst-arm64", "aarch64-apple-ios-macabi", Static),
        new("maccatalyst-x64", "x86_64-apple-ios-macabi", Static),
        new("browser-wasm", "wasm32-unknown-emscripten", Static),
        new("linux-riscv64", "riscv64gc-unknown-linux-gnu", So),
        new("linux-loongarch64", "loongarch64-unknown-linux-gnu", So),
    ];

    /// <summary>The RIDs whose reproducibility the <c>native</c> workflow checks on its own runner (T02.07.02): one host build per RID, no cross-compilation.</summary>
    public static IReadOnlyList<string> ReproducibleHostRids { get; } = ["linux-x64", "linux-arm64", "win-x64", "osx-arm64"];

    /// <summary>The row of <paramref name="rid"/>, or <see langword="null"/> when the table has none.</summary>
    public static NativeRid? Find(string rid)
    {
        foreach (NativeRid row in All)
        {
            if (string.Equals(row.Rid, rid, StringComparison.Ordinal))
            {
                return row;
            }
        }

        return null;
    }

    /// <summary>The RID of the machine that runs the tool, for the three desktop operating systems and the architectures of the table; otherwise <see langword="null"/>.</summary>
    public static NativeRid? ForHost()
    {
        string architecture = RuntimeInformation.OSArchitecture switch
        {
            Architecture.X64 => "x64",
            Architecture.Arm64 => "arm64",
            Architecture.X86 => "x86",
            Architecture.Arm => "arm",
            _ => string.Empty,
        };

        string prefix;
        if (OperatingSystem.IsWindows())
        {
            prefix = "win";
        }
        else if (OperatingSystem.IsMacOS())
        {
            prefix = "osx";
        }
        else if (OperatingSystem.IsLinux())
        {
            prefix = "linux";
        }
        else
        {
            return null;
        }

        return Find(prefix + "-" + architecture);
    }
}
