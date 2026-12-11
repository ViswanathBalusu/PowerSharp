// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Diagnostics;

/// <summary>Tests that the shared <c>ActivitySource</c> and <c>Meter</c> carry the informational version (T37.02.02, FR-CMP-007).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CMP-007")]
public sealed class TelemetryVersionTests
{
    [TestMethod]
    public void ActivitySource_Version_IsTheInformationalVersionOfTheAssembly()
    {
        string expected = InformationalVersion();

        Assert.AreEqual(expected, PowerSharpTelemetry.ActivitySource.Version);
    }

    [TestMethod]
    public void Meter_Version_IsTheInformationalVersionOfTheAssembly()
    {
        string expected = InformationalVersion();

        Assert.AreEqual(expected, PowerSharpTelemetry.Meter.Version);
    }

    [TestMethod]
    public void SourceAndMeter_Version_AreEqual()
    {
        Assert.AreEqual(PowerSharpTelemetry.ActivitySource.Version, PowerSharpTelemetry.Meter.Version);
    }

    [TestMethod]
    public void InformationalVersion_StartsWithTheSemVerCore()
    {
        // SemVer 2.0.0 core, then an optional prerelease and build metadata: the first character is the major version.
        string version = InformationalVersion();

        Assert.IsNotEmpty(version);
        Assert.IsTrue(char.IsAsciiDigit(version[0]), version);
    }

    private static string InformationalVersion()
    {
        AssemblyInformationalVersionAttribute? attribute = typeof(PowerSharpTelemetry).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>();

        Assert.IsNotNull(attribute, "The assembly carries no AssemblyInformationalVersionAttribute (FR-CMP-006).");
        return attribute.InformationalVersion;
    }
}
