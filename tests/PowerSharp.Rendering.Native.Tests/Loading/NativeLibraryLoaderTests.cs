// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.InteropServices;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Native.Loading;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Native.Tests.Loading;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class NativeLibraryLoaderTests
{
    [TestMethod]
    [Requirement("FR-NAT-093")]
    public void Load_EmptyLibraryFile_ReportsPs2601WithEveryProbedPath()
    {
        DirectoryInfo directory = Directory.CreateTempSubdirectory("ps-native-");
        try
        {
            ProbePlatform platform = ProbePlatform.Current;
            string file = Path.GetFileName(ProbePlan.Create(null, directory.FullName, platform)[0]);
            File.WriteAllBytes(Path.Combine(directory.FullName, file), []);
            string[] plan = [.. ProbePlan.Create(Path.Combine(directory.FullName, "missing", file), directory.FullName, platform)];

            // The bare name finds the library when another test of this process has loaded it.
            plan[^1] = "powersharp_render_that_does_not_exist";

            NativeLoadResult result = new NativeLibraryLoader().Load(plan);

            Assert.IsFalse(result.Loaded);
            Assert.HasCount(4, result.Attempts);
            Assert.AreEqual(DiagnosticCode.Parse("PS2601"), result.Diagnostic!.Code);
            Assert.AreEqual(DiagnosticSeverity.Info, result.Diagnostic.Severity);
            foreach (string path in plan)
            {
                StringAssert.Contains(result.Diagnostic.Message, path, StringComparison.Ordinal);
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    [Requirement("FR-NAT-091")]
    public void Load_LibraryUnderRuntimes_Loads()
    {
        ProbePlatform platform = ProbePlatform.Current;
        string directory = Path.Combine(Path.GetTempPath(), "ps-native-" + Guid.NewGuid().ToString("N"));
        IReadOnlyList<string> plan = ProbePlan.Create(null, directory, platform);
        string built = NativeBuild.PathOrInconclusive(Path.GetFileName(plan[0]));
        Directory.CreateDirectory(Path.GetDirectoryName(plan[1])!);
        File.Copy(built, plan[1]);
        NativeLoadResult result = new NativeLibraryLoader().Load(plan);
        try
        {
            Assert.IsTrue(result.Loaded);
            Assert.IsNull(result.Diagnostic);
            Assert.AreEqual(new ProbeAttempt(plan[1], true), result.Attempts[^1]);
            Assert.HasCount(2, result.Attempts);
            Assert.IsTrue(NativeLibrary.TryGetExport(result.Handle, "ps_get_api", out _));
        }
        finally
        {
            NativeLibrary.Free(result.Handle);
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (UnauthorizedAccessException)
            {
                // Windows may keep the image mapped for a moment; the temporary folder is cleaned by the system.
            }
        }
    }

    [TestMethod]
    [Requirement("FR-NAT-093")]
    public void TryCreate_WithOrWithoutTheLibrary_NeverThrows()
    {
        var api = NativeApi.TryCreate(out PsStatus status, out string? failure, out _);

        if (api is null)
        {
            Assert.AreNotEqual(PsStatus.Ok, status);
            Assert.IsNotNull(failure);
        }
        else
        {
            Assert.AreEqual(1, api.AbiMajor);
            Assert.AreEqual(PsStatus.Ok, api.CreateContext(default, out nint context));
            api.DestroyContext(context);
        }
    }
}
