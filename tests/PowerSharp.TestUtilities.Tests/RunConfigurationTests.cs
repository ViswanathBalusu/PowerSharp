// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace PowerSharp.Testing.Tests;

/// <summary>
/// The run configuration every test project inherits from <c>tests/Directory.Build.props</c> and
/// <c>tests/testconfig.json</c> (T36.01.04): timeouts, the Microsoft.Testing.Platform extensions and the
/// globalization mode.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class RunConfigurationTests
{
    private const string InvariantGlobalizationOff = "InvariantGlobalizationOff";

    private static Assembly ThisAssembly => typeof(RunConfigurationTests).Assembly;

    /// <summary>The value of <c>InvariantGlobalization</c> that the project was built with (assembly metadata from tests/Directory.Build.props).</summary>
    private static bool BuiltInvariant()
    {
        string? value = ThisAssembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "PowerSharp.InvariantGlobalization")?.Value;
        Assert.IsNotNull(value, "tests/Directory.Build.props records the globalization mode as assembly metadata");
        return bool.Parse(value);
    }

    /// <summary>Both ways to ask for the culture matrix put the output below a bin/InvariantGlobalizationOff folder.</summary>
    private static bool BuiltForTheCultureMatrix()
    {
        char[] separators = [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar];
        return AppContext.BaseDirectory.Split(separators).Contains(InvariantGlobalizationOff);
    }
    [TestMethod]
    [Requirement("FR-TST-007")]
    public void TestConfig_CopiedNextToTheAssembly_SetsTheDefaultTestTimeout()
    {
        string file = Path.Combine(AppContext.BaseDirectory, typeof(RunConfigurationTests).Assembly.GetName().Name + ".testconfig.json");

        using var document = JsonDocument.Parse(File.ReadAllText(file));

        JsonElement timeout = document.RootElement.GetProperty("mstest").GetProperty("timeout");
        Assert.AreEqual(TestTimeouts.Default, timeout.GetProperty("test").GetInt32());
        Assert.AreEqual(10, TimeSpan.FromMilliseconds(TestTimeouts.Default).TotalSeconds);
    }

    [TestMethod]
    [Requirement("FR-TST-007")]
    public void SlowTimeout_Constant_StaysBelowTheHangDumpTimeout()
    {
        Assert.IsGreaterThan(TestTimeouts.Default, TestTimeouts.Slow);
        Assert.IsLessThan((int)TimeSpan.FromMinutes(5).TotalMilliseconds, TestTimeouts.Slow);
    }

    [TestMethod]
    [Requirement("FR-TST-011")]
    [DataRow("Microsoft.Testing.Extensions.TrxReport")]
    [DataRow("Microsoft.Testing.Extensions.CodeCoverage")]
    [DataRow("Microsoft.Testing.Extensions.CrashDump")]
    [DataRow("Microsoft.Testing.Extensions.HangDump")]
    public void Extensions_TestProject_AreReferencedByTheTestHost(string assemblyName)
    {
        string[] files = Directory.GetFiles(AppContext.BaseDirectory, assemblyName + ".dll");

        Assert.HasCount(1, files, assemblyName + ".dll should be copied next to the test assembly");
    }

    [TestMethod]
    [Requirement("FR-TST-008")]
    public void InvariantGlobalization_TestProject_RuntimeFollowsTheBuildSetting()
    {
        Assert.AreEqual(BuiltInvariant(), TestGlobalization.IsInvariant);
    }

    [TestMethod]
    [Requirement("FR-TST-008")]
    public void InvariantGlobalization_CultureMatrixOutput_IsOffAndEveryOtherOutputOn()
    {
        Assert.AreEqual(!BuiltForTheCultureMatrix(), BuiltInvariant());
    }

    [TestMethod]
    [Requirement("FR-TST-008")]
    public void CultureData_CultureMatrixConfiguration_IsAvailable()
    {
        TestGlobalization.RequireCultureData();

        var german = CultureInfo.GetCultureInfo("de-DE");
        Assert.AreEqual("de-DE", german.Name);
        Assert.AreEqual(",", german.NumberFormat.NumberDecimalSeparator);
    }

    [TestMethod]
    [Requirement("FR-TST-008")]
    public void CultureData_InvariantRun_KnowsOnlyTheInvariantCulture()
    {
        if (!TestGlobalization.IsInvariant)
        {
            Assert.Inconclusive("Only meaningful in an invariant run.");
        }

        Assert.Throws<CultureNotFoundException>(() => CultureInfo.GetCultureInfo("de-DE"));
    }
}
