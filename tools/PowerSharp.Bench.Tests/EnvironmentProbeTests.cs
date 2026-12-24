// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Bench.Tests;

[TestClass]
public sealed class EnvironmentProbeTests
{
    [TestMethod]
    public void Capture_FillsEveryField()
    {
        (EnvironmentInfo environment, string commit) = EnvironmentProbe.Capture();

        Assert.AreNotEqual(string.Empty, environment.Machine);
        Assert.AreNotEqual(Environment.MachineName, environment.Machine);
        Assert.AreNotEqual(string.Empty, environment.Cpu);
        Assert.IsGreaterThan(0, environment.PhysicalCores);
        Assert.IsGreaterThanOrEqualTo(environment.PhysicalCores, environment.LogicalCores);
        Assert.IsGreaterThan(0L, environment.MemoryBytes);
        Assert.AreNotEqual(string.Empty, environment.Os);
        Assert.AreNotEqual(string.Empty, environment.Rid);
        Assert.AreNotEqual(string.Empty, environment.DotNetVersion);
        Assert.AreNotEqual(string.Empty, environment.GcMode);
        Assert.IsFalse(environment.NativeAot);
        Assert.AreNotEqual(string.Empty, commit);
    }
}
