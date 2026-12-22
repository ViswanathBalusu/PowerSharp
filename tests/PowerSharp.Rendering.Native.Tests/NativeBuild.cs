// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;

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
}
