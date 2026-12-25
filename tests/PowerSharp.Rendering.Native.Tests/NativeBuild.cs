// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Runtime.InteropServices;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Native.Loading;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Rendering.Native.Tests;

/// <summary>Finds the library that cargo built; a test that needs it is inconclusive when there is none, or fails with POWERSHARP_REQUIRE_NATIVE=1.</summary>
internal static class NativeBuild
{
    public static string PathOrInconclusive(string fileName)
    {
        string root = typeof(NativeBuild).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .First(static attribute => attribute.Key == "PowerSharp.NativeTargetDir").Value!;
        string[] searched = [Path.Combine(root, "release", fileName), Path.Combine(root, "debug", fileName)];
        string? path = searched.FirstOrDefault(File.Exists);
        if (path is null)
        {
            string message = $"The native library is not built. Looked for: {string.Join(", ", searched)}";
            if (Environment.GetEnvironmentVariable("POWERSHARP_REQUIRE_NATIVE") == "1")
            {
                // Where a library is tested, its absence is a failure (T26.12.02).
                Assert.Fail(message);
            }

            Assert.Inconclusive(message);
        }

        return path!;
    }

    /// <summary>The factory that draws with the library that cargo built, whatever the gate says. The library is loaded once per process.</summary>
    public static IRasterBackendFactory FactoryOrInconclusive()
    {
        string name = Path.GetFileName(ProbePlan.Create(null, AppContext.BaseDirectory, ProbePlatform.Current)[0]);
        IRasterBackendFactory factory = NativeRenderCore.CreateFactory(new NativeBackendOptions(NativeMode.Prefer, PathOrInconclusive(name)));
        if (!factory.IsAvailable)
        {
            Assert.Inconclusive("The native core is not available: " + factory.UnavailableReason);
        }

        return factory;
    }

    /// <summary>
    /// Gets <c>ps_get_api</c> of a library that cargo built with other features beside the regular one, whose folder below the target folder is
    /// <paramref name="variant"/>; the test is inconclusive when it is not built. The binding loads one library per process, so these are loaded here.
    /// </summary>
    /// <param name="variant">
    /// <c>unsupported</c> (features <c>test-disable-sweep,test-disable-operators,test-disable-blur</c>), <c>abi2</c> (<c>test-abi-major-2</c>) or
    /// <c>perturb</c> (<c>parity-perturb</c>).
    /// </param>
    /// <returns>The address of the function.</returns>
    public static nint VariantOrInconclusive(string variant)
    {
        string regular = PathOrInconclusive(Path.GetFileName(ProbePlan.Create(null, AppContext.BaseDirectory, ProbePlatform.Current)[0]));
        string path = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(regular)!, "..", variant, "release", Path.GetFileName(regular)));
        if (!File.Exists(path))
        {
            Assert.Inconclusive("Not built: " + path);
        }

        return NativeLibrary.GetExport(NativeLibrary.Load(path), "ps_get_api");
    }

    /// <summary>Gets the functions of a library of <see cref="VariantOrInconclusive"/>.</summary>
    /// <param name="variant">The name of the variant.</param>
    /// <returns>The functions.</returns>
    public static INativeRenderApi VariantApiOrInconclusive(string variant)
    {
        INativeRenderApi? api = NativeApi.TryCreateFrom(VariantOrInconclusive(variant), out PsStatus status, out string? failure, out _);
        Assert.AreEqual(PsStatus.Ok, status, failure);
        return api!;
    }

    /// <summary>Gets the functions of the library; the test is inconclusive when it is not built.</summary>
    /// <returns>The functions.</returns>
    public static INativeRenderApi ApiOrInconclusive()
    {
        _ = FactoryOrInconclusive();
        string name = Path.GetFileName(ProbePlan.Create(null, AppContext.BaseDirectory, ProbePlatform.Current)[0]);
        return NativeCoreHost.Shared.Load(PathOrInconclusive(name)).Api!;
    }
}
