// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.InteropServices;
using PowerSharp.Rendering.Native.Loading;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Native.Tests.Loading;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ProbePlanTests
{
    private static readonly string s_base = Path.Combine("app", "bin");

    [TestMethod]
    [Requirement("FR-NAT-091")]
    [DataRow(nameof(ProbeOs.Windows), Architecture.X64, "win-x64", "powersharp_render.dll", "win-x64")]
    [DataRow(nameof(ProbeOs.Linux), Architecture.Arm64, "linux-musl-arm64", "libpowersharp_render.so", "linux-musl-arm64")]
    [DataRow(nameof(ProbeOs.MacOS), Architecture.Arm64, "osx-arm64", "libpowersharp_render.dylib", "osx-arm64")]
    [DataRow(nameof(ProbeOs.Linux), Architecture.X64, "ubuntu.24.04-x64", "libpowersharp_render.so", "linux-x64")]
    [DataRow(nameof(ProbeOs.Linux), Architecture.X64, "alpine.3.20-x64", "libpowersharp_render.so", "linux-musl-x64")]
    public void Create_Platform_ListsExplicitBaseRuntimesAndBareName(string os, Architecture architecture, string runtime, string file, string rid)
    {
        var platform = new ProbePlatform(Enum.Parse<ProbeOs>(os), architecture, runtime);

        IReadOnlyList<string> plan = ProbePlan.Create("explicit.bin", s_base, platform);
        IReadOnlyList<string> withoutPath = ProbePlan.Create(null, s_base, platform);

        string[] expected = ["explicit.bin", Path.Combine(s_base, file), Path.Combine(s_base, "runtimes", rid, "native", file), "powersharp_render"];
        CollectionAssert.AreEqual(expected, plan.ToArray());
        CollectionAssert.AreEqual(expected[1..], withoutPath.ToArray());
    }

    [TestMethod]
    [Requirement("FR-NAT-092")]
    [DataRow(nameof(ProbeOs.Ios))]
    [DataRow(nameof(ProbeOs.TvOs))]
    [DataRow(nameof(ProbeOs.MacCatalyst))]
    public void Create_StaticallyLinkedPlatform_IsInternalOnly(string os)
    {
        var platform = new ProbePlatform(Enum.Parse<ProbeOs>(os), Architecture.Arm64, "ios-arm64");

        IReadOnlyList<string> plan = ProbePlan.Create("explicit.bin", s_base, platform);

        Assert.AreEqual("__Internal", plan.Single());
    }
}
