using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Testing;

namespace PowerSharp.Tools.Tests.Coverage;

/// <summary>
/// Tests of tests/coverage.runsettings and of its wiring in tests/Directory.Build.props (T36.11.01, FR-TST-440,
/// FR-TST-444): what the settings exclude and keep is decided by regular expressions, so each pattern is tried
/// against paths and names it must and must not match.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CoverageSettingsTests
{
    private static readonly string s_directory = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Coverage");

    private static XElement CodeCoverage()
    {
        var document = XDocument.Load(Path.Combine(s_directory, "coverage.runsettings"));
        Assert.AreEqual("Configuration", document.Root!.Name.LocalName);
        return document.Root.Element("CodeCoverage")!;
    }

    private static Regex[] Patterns(string section, string item)
    {
        return [.. CodeCoverage().Element(section)!.Element("Exclude")!.Elements(item)
            .Select(e => new Regex(e.Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)))];
    }

    private static bool Excluded(Regex[] patterns, string value)
    {
        return patterns.Any(p => p.IsMatch(value));
    }

    [TestMethod]
    [Requirement("FR-TST-444")]
    [DataRow(@"E:\CodeBase\PowerSharp\tests\PowerSharp.Primitives.Tests\bin\Release\net10.0\PowerSharp.Primitives.Tests.dll")]
    [DataRow("/work/PowerSharp/tests/PowerSharp.Eng.Tests/bin/Release/net10.0/PowerSharp.Eng.Tests.dll")]
    [DataRow("/work/PowerSharp/tests/PowerSharp.Rendering.Tests/bin/Release/net10.0/PowerSharp.TestUtilities.dll")]
    [DataRow("/work/PowerSharp/tests/X/bin/Release/net10.0/PowerSharp.Smoke.Scenarios.dll")]
    [DataRow("/work/PowerSharp/fuzz/PowerSharp.Fuzz.Tests/bin/Release/net10.0/PowerSharp.Fuzz.dll")]
    [DataRow(@"E:\CodeBase\PowerSharp\fuzz\PowerSharp.Fuzz.Tests\bin\Release\net10.0\PowerSharp.Fuzz.Xps.dll")]
    [DataRow("/work/PowerSharp/tests/PowerSharp.Aot.Smoke/bin/Release/net10.0/PowerSharp.Aot.Smoke.dll")]
    [DataRow("/work/PowerSharp/tests/PowerSharp.Mcp.Smoke/bin/Release/net10.0/PowerSharp.Mcp.Smoke.dll")]
    [DataRow("/work/PowerSharp/samples/Hello/bin/Release/net10.0/PowerSharp.Samples.Hello.dll")]
    [DataRow("/work/PowerSharp/samples/Hello/bin/Release/net10.0/PowerSharp.Sample.Hello.dll")]
    public void ModulePaths_TestUtilitiesSmokeSamplesAndTestAssemblies_AreExcluded(string module)
    {
        Assert.IsTrue(Excluded(Patterns("ModulePaths", "ModulePath"), module), module);
    }

    [TestMethod]
    [Requirement("FR-TST-444")]
    [DataRow(@"E:\CodeBase\PowerSharp\tests\PowerSharp.Primitives.Tests\bin\Release\net10.0\PowerSharp.Primitives.dll")]
    [DataRow("/work/PowerSharp/tests/PowerSharp.Packaging.Tests/bin/Release/net10.0/PowerSharp.Packaging.dll")]
    [DataRow("/work/PowerSharp/tests/X/bin/Release/net10.0/PowerSharp.Mcp.dll")]
    [DataRow("/work/PowerSharp/tests/X/bin/Release/net10.0/PowerSharp.Export.Pdf.dll")]
    [DataRow("/work/PowerSharp/tests/X/bin/Release/net10.0/PowerSharp.dll")]
    [DataRow("/work/PowerSharp/tests/X/bin/Release/net10.0/PowerSharp.Cli.dll")]
    [DataRow("/work/PowerSharp/tests/X/bin/Release/net10.0/PowerSharp.Rendering.Native.dll")]
    public void ModulePaths_ProductAssemblies_StayInTheReport(string module)
    {
        Assert.IsFalse(Excluded(Patterns("ModulePaths", "ModulePath"), module), module);
    }

    [TestMethod]
    [Requirement("FR-TST-444")]
    [DataRow("System.CodeDom.Compiler.GeneratedCodeAttribute")]
    [DataRow("System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverageAttribute")]
    public void Attributes_GeneratedCodeAndExcludeFromCodeCoverage_AreExcluded(string attribute)
    {
        Assert.IsTrue(Excluded(Patterns("Attributes", "Attribute"), attribute));
    }

    [TestMethod]
    [Requirement("FR-TST-440")]
    [DataRow("System.Runtime.CompilerServices.CompilerGeneratedAttribute")]
    [DataRow("System.Diagnostics.DebuggerStepThroughAttribute")]
    public void Attributes_AsyncStateMachineMarkers_StayIn(string attribute)
    {
        Assert.IsFalse(Excluded(Patterns("Attributes", "Attribute"), attribute), "the MoveNext method of an async method holds the logic of that method");
    }

    [TestMethod]
    [Requirement("FR-TST-444")]
    [DataRow(@"E:\r\src\PowerSharp.Text\Fonts\Table.g.cs")]
    [DataRow("/r/src/PowerSharp.Text/Fonts/Table.generated.cs")]
    [DataRow("/r/src/PowerSharp.Text/Page.Designer.cs")]
    [DataRow("/r/src/PowerSharp.Text/obj/Release/net10.0/PowerSharp.Text.AssemblyInfo.cs")]
    [DataRow(@"E:\r\samples\Hello\Program.cs")]
    [DataRow("/r/src/PowerSharp.Text/Table.G.CS")]
    public void Sources_GeneratedAndSampleFiles_AreExcluded(string source)
    {
        Assert.IsTrue(Excluded(Patterns("Sources", "Source"), source), source);
    }

    [TestMethod]
    [Requirement("FR-TST-440")]
    [DataRow(@"E:\r\src\PowerSharp.Primitives\Values\InvariantFormat.Decimal.cs")]
    [DataRow("/r/src/PowerSharp.Text/Logging.cs")]
    [DataRow("/r/src/PowerSharp.Text/Debug.cs")]
    [DataRow("/r/src/PowerSharp.Text/Generated/Table.cs")]
    [DataRow("/r/src/PowerSharp.Text/Samples.cs")]
    public void Sources_OrdinarySourceFiles_StayIn(string source)
    {
        Assert.IsFalse(Excluded(Patterns("Sources", "Source"), source), source);
    }

    [TestMethod]
    [Requirement("FR-TST-440")]
    public void Settings_DoNotSetCollectFromChildProcessesToFalse()
    {
        // Microsoft.Testing.Extensions.CodeCoverage 18.12.0 crashes the test host (access violation, exit code 7) with it.
        XElement? child = CodeCoverage().Element("CollectFromChildProcesses");

        Assert.IsTrue(child is null || !string.Equals(child.Value, "False", StringComparison.OrdinalIgnoreCase));
    }

    [TestMethod]
    [Requirement("FR-TST-440")]
    [Requirement("NFR-TST-013")]
    public void Settings_CollectManagedCodeOnly()
    {
        XElement settings = CodeCoverage();

        Assert.AreEqual("True", settings.Element("EnableDynamicManagedInstrumentation")?.Value);
        Assert.AreEqual("False", settings.Element("EnableStaticNativeInstrumentation")?.Value);
        Assert.AreEqual("False", settings.Element("EnableDynamicNativeInstrumentation")?.Value);
    }

    [TestMethod]
    [Requirement("FR-TST-440")]
    public void Settings_StaticManagedInstrumentationIsOff()
    {
        // Static instrumentation rewrites the product assembly in the output folder of the test project. A second run on the
        // same folder or a killed run then reports the instrumented lines with zero hits (see CoverageInstrumentationTests).
        Assert.AreEqual("False", CodeCoverage().Element("EnableStaticManagedInstrumentation")?.Value);
    }

    [TestMethod]
    [Requirement("FR-TST-440")]
    [Requirement("FR-PLT-053")]
    public void DirectoryBuildProps_CoverageRunsUseTheSettingsAndWriteCoberturaPerProject()
    {
        string props = File.ReadAllText(Path.Combine(s_directory, "tests.Directory.Build.props"));

        StringAssert.Contains(props, "--coverage --coverage-output-format cobertura");
        StringAssert.Contains(props, "--coverage-output $(MSBuildProjectName).cobertura.xml");
        StringAssert.Contains(props, "--coverage-settings \"$(PowerSharpCoverageSettings)\"");
        StringAssert.Contains(props, "<PowerSharpCoverageSettings Condition=\"'$(PowerSharpCoverageSettings)' == ''\">$(MSBuildThisFileDirectory)coverage.runsettings</PowerSharpCoverageSettings>");
        StringAssert.Contains(props, "Condition=\"'$(PowerSharpCoverage)' == 'true'\"");
        StringAssert.Contains(props, "<PowerSharpCoverage Condition=\"'$(PowerSharpCoverage)' == '' and '$(CI)' == 'true'\">true</PowerSharpCoverage>");
    }
}
