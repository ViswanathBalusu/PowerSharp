// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Native.Tests;

/// <summary>
/// T26.01.02: loads the Rust library that <c>cargo build --release --locked</c> produced in <c>native/</c> and checks
/// the ABI negotiation through its only export, <c>ps_get_api</c>, and the header of the function table it returns
/// (spec 26 section 3.2, FR-NAT-003, FR-NAT-020, FR-NAT-021). The tests are inconclusive, not failed, when the library
/// has not been built. They use <see cref="NativeLibrary"/> and marshalled delegates because this project must not
/// allow unsafe code; the binding itself uses function pointers (FR-NAT-090, S26.10).
/// </summary>
/// <remarks>
/// The packing of the retired placeholder export <c>psr_abi_version</c> (open question 9 of spec 26) no longer matters:
/// T26.01.02 removed it, and the ABI version is read from <c>abi_major</c> and <c>abi_minor</c> of the table.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class AbiVersionTests
{
    // The ABI of this library build: PS_ABI_MAJOR and PS_ABI_MINOR in native/include/powersharp_render.h.
    private const ushort AbiMajor = 1;
    private const ushort AbiMinor = 0;

    // PsStatus values of spec 26 section 6.2.
    private const int PsOk = 0;
    private const int PsErrInvalidArgument = -1;
    private const int PsErrAbiMismatch = -2;

    // Entries of the 1.0 table after the 12-byte header: version, cpu_features, context_create, context_destroy,
    // display_list_load, display_list_release, render_page, render_island, resample, blur, last_error and five path_sink_*.
    private const int TableFunctionCount = 16;

    // Position of last_error among the table functions (version is 0).
    private const int LastErrorIndex = 10;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int GetApiDelegate(ushort major, ushort minMinor, ref IntPtr api);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int GetApiNullOutDelegate(ushort major, ushort minMinor, IntPtr api);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr VersionDelegate();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate nuint LastErrorDelegate(IntPtr context, [In, Out] byte[]? buffer, nuint capacity);

    [TestMethod]
    [Requirement("FR-NAT-020")]
    public void GetApi_MajorOneMinorZero_ReturnsTheTable()
    {
        using var core = NativeCore.LoadOrInconclusive();
        IntPtr api = Sentinel;

        int status = core.GetApi(AbiMajor, 0, ref api);

        Assert.AreEqual(PsOk, status);
        Assert.AreNotEqual(Sentinel, api);
        Assert.AreNotEqual(IntPtr.Zero, api);
    }

    [TestMethod]
    [Requirement("FR-NAT-020")]
    [Requirement("FR-NAT-021")]
    public void GetApi_Table_StartsWithSizeAndTheAbiVersion()
    {
        using var core = NativeCore.LoadOrInconclusive();

        IntPtr api = core.NegotiateOrFail();

        // size (u32) at 0, abi_major and abi_minor (u16) at 4 and 6, display_list_major and display_list_max_minor at 8 and 10,
        // then pointer-aligned function pointers.
        int firstFunction = (12 + IntPtr.Size - 1) / IntPtr.Size * IntPtr.Size;
        Assert.AreEqual((uint)(firstFunction + (TableFunctionCount * IntPtr.Size)), (uint)Marshal.ReadInt32(api, 0));
        Assert.AreEqual(AbiMajor, (ushort)Marshal.ReadInt16(api, 4));
        Assert.AreEqual(AbiMinor, (ushort)Marshal.ReadInt16(api, 6));
        Assert.AreEqual((ushort)1, (ushort)Marshal.ReadInt16(api, 8));
        Assert.AreEqual((ushort)0, (ushort)Marshal.ReadInt16(api, 10));
        for (int i = 0; i < TableFunctionCount; i++)
        {
            Assert.AreNotEqual(IntPtr.Zero, Marshal.ReadIntPtr(api, firstFunction + (i * IntPtr.Size)), $"table entry {i} is null");
        }
    }

    [TestMethod]
    [Requirement("FR-NAT-020")]
    [DataRow((ushort)0, (ushort)0)]
    [DataRow((ushort)2, (ushort)0)]
    [DataRow((ushort)1, (ushort)1)]
    [DataRow(ushort.MaxValue, (ushort)0)]
    [DataRow((ushort)1, ushort.MaxValue)]
    public void GetApi_OtherMajorOrMinimumMinorAboveTheLibrary_ReturnsAbiMismatchAndLeavesOutUnchanged(ushort major, ushort minMinor)
    {
        using var core = NativeCore.LoadOrInconclusive();
        IntPtr api = Sentinel;

        int status = core.GetApi(major, minMinor, ref api);

        Assert.AreEqual(PsErrAbiMismatch, status);
        Assert.AreEqual(Sentinel, api);
    }

    [TestMethod]
    [Requirement("FR-NAT-020")]
    public void GetApi_NullOut_ReturnsInvalidArgument()
    {
        using var core = NativeCore.LoadOrInconclusive();

        int status = core.GetApiNullOut(AbiMajor, AbiMinor, IntPtr.Zero);

        Assert.AreEqual(PsErrInvalidArgument, status);
    }

    [TestMethod]
    [Requirement("FR-NAT-020")]
    public void Version_Table_ReturnsCrateVersionAndTheAbiSuffix()
    {
        using var core = NativeCore.LoadOrInconclusive();
        IntPtr api = core.NegotiateOrFail();
        int versionOffset = (12 + IntPtr.Size - 1) / IntPtr.Size * IntPtr.Size;
        VersionDelegate version = Marshal.GetDelegateForFunctionPointer<VersionDelegate>(Marshal.ReadIntPtr(api, versionOffset));

        IntPtr first = version();
        IntPtr second = version();
        string? text = Marshal.PtrToStringUTF8(first);

        Assert.IsNotNull(text);
        Assert.IsTrue(Regex.IsMatch(text, @"^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?\+abi\.1\.0$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)), text);
        Assert.AreEqual($"+abi.{AbiMajor}.{AbiMinor}", text[text.IndexOf("+abi.", StringComparison.Ordinal)..]);
        Assert.AreEqual(first, second, "the string is static, so the pointer is stable");
    }

    [TestMethod]
    [Requirement("FR-NAT-023")]
    public void LastError_NullContext_ReportsTheFixedTextTruncatedToTheCapacity()
    {
        using var core = NativeCore.LoadOrInconclusive();
        IntPtr api = core.NegotiateOrFail();
        int firstFunction = (12 + IntPtr.Size - 1) / IntPtr.Size * IntPtr.Size;
        LastErrorDelegate lastError = Marshal.GetDelegateForFunctionPointer<LastErrorDelegate>(Marshal.ReadIntPtr(api, firstFunction + (LastErrorIndex * IntPtr.Size)));

        byte[] roomy = new byte[32];
        Array.Fill(roomy, (byte)0x55);
        nuint length = lastError(IntPtr.Zero, roomy, (nuint)roomy.Length);
        byte[] tight = new byte[5];
        Array.Fill(tight, (byte)0x55);
        nuint tightLength = lastError(IntPtr.Zero, tight, (nuint)tight.Length);
        nuint nothing = lastError(IntPtr.Zero, null, 0);

        Assert.AreEqual((nuint)10, length);
        Assert.AreEqual("no context", System.Text.Encoding.UTF8.GetString(roomy, 0, 10));
        Assert.AreEqual((byte)0, roomy[10]);
        Assert.AreEqual((byte)0x55, roomy[11], "bytes after the terminating NUL are not written");
        Assert.AreEqual((nuint)10, tightLength, "the return value is the full length");
        Assert.AreEqual("no c", System.Text.Encoding.UTF8.GetString(tight, 0, 4));
        Assert.AreEqual((byte)0, tight[4]);
        Assert.AreEqual((nuint)10, nothing);
    }

    [TestMethod]
    [Requirement("FR-NAT-003")]
    public void Exports_Library_ProvidesPsGetApiAndNotThePlaceholderProbe()
    {
        using var core = NativeCore.LoadOrInconclusive();

        Assert.IsTrue(core.HasExport("ps_get_api"));
        Assert.IsFalse(core.HasExport("psr_abi_version"), "T26.01.02 replaced the placeholder export");
    }

    private static IntPtr Sentinel => new(0x1000);

    /// <summary>The loaded library and the negotiation entry point; frees the library on dispose.</summary>
    private sealed class NativeCore : IDisposable
    {
        private readonly IntPtr _handle;

        private NativeCore(IntPtr handle)
        {
            _handle = handle;
            IntPtr export = NativeLibrary.GetExport(handle, "ps_get_api");
            GetApi = Marshal.GetDelegateForFunctionPointer<GetApiDelegate>(export);
            GetApiNullOut = Marshal.GetDelegateForFunctionPointer<GetApiNullOutDelegate>(export);
        }

        public GetApiDelegate GetApi { get; }

        public GetApiNullOutDelegate GetApiNullOut { get; }

        public static NativeCore LoadOrInconclusive()
        {
            string fileName = LibraryFileName();
            string[] searched = [.. TargetDirectories().Select(directory => Path.Combine(directory, fileName))];
            string? path = searched.FirstOrDefault(File.Exists);
            if (path is null)
            {
                Assert.Inconclusive($"The native library is not built. Run `cargo build --release --locked` in native/. Looked for: {string.Join(", ", searched)}");
            }

            return new NativeCore(NativeLibrary.Load(path));
        }

        public IntPtr NegotiateOrFail()
        {
            IntPtr api = Sentinel;
            Assert.AreEqual(PsOk, GetApi(AbiMajor, AbiMinor, ref api));
            return api;
        }

        public bool HasExport(string name)
        {
            return NativeLibrary.TryGetExport(_handle, name, out _);
        }

        public void Dispose()
        {
            NativeLibrary.Free(_handle);
        }

        private static string LibraryFileName()
        {
            if (OperatingSystem.IsWindows())
            {
                return "powersharp_render.dll";
            }

            return OperatingSystem.IsMacOS() ? "libpowersharp_render.dylib" : "libpowersharp_render.so";
        }

        private static IEnumerable<string> TargetDirectories()
        {
            string? targetDirectory = typeof(AbiVersionTests).Assembly
                .GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(static attribute => attribute.Key == "PowerSharp.NativeTargetDir")?.Value;
            if (string.IsNullOrEmpty(targetDirectory))
            {
                yield break;
            }

            yield return Path.Combine(targetDirectory, "release");
            yield return Path.Combine(targetDirectory, "debug");
        }
    }
}
