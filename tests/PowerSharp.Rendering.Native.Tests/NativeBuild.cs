// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Native.Loading;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Rendering.Native.Tests;

/// <summary>Finds the library that cargo built; a test that needs it is inconclusive when there is none.</summary>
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
            Assert.Inconclusive($"The native library is not built. Looked for: {string.Join(", ", searched)}");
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

    /// <summary>Gets the functions of the library; the test is inconclusive when it is not built.</summary>
    /// <returns>The functions.</returns>
    public static INativeRenderApi ApiOrInconclusive()
    {
        _ = FactoryOrInconclusive();
        string name = Path.GetFileName(ProbePlan.Create(null, AppContext.BaseDirectory, ProbePlatform.Current)[0]);
        return NativeCoreHost.Shared.Load(PathOrInconclusive(name)).Api!;
    }
}
