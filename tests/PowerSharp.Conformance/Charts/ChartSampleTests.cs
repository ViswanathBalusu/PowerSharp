// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Conformance.Charts;

/// <summary>T16.30.03: the files that the samples of <c>samples/Charts</c> save are valid against the schemas. Their output is checked by <c>powersharp-eng run-samples</c>.</summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
[Requirement("FR-CHM-397")]
[Requirement("FR-CHM-437")]
public sealed class ChartSampleTests
{
    [TestMethod]
    [DataRow("CreateCharts")]
    [DataRow("EditChartData")]
    [DataRow("AgentChartBatch")]
    public void TheFileOfASample_IsValid(string name)
    {
        // The project refers to the samples, so they are built before it, in the same configuration as this test.
        var output = new DirectoryInfo(AppContext.BaseDirectory);
        string assembly = Path.Combine(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory), "samples", "Charts", name, "bin", output.Parent!.Name, output.Name, name + ".dll");
        if (!File.Exists(assembly))
        {
            Assert.Inconclusive("The sample is not built: " + assembly);
        }

        string folder = Directory.CreateTempSubdirectory("powersharp-chart-sample-").FullName;
        try
        {
            string file = Path.Combine(folder, name + ".pptx");
            Run(assembly, file, folder);
            SchemaAssert.Valid(ChartScenarios.ToPrintedSchema(File.ReadAllBytes(file)), message: name);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static void Run(string assembly, string file, string folder)
    {
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host ? host : "dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = folder,
        };
        start.ArgumentList.Add(assembly);
        start.ArgumentList.Add(file);
        using Process child = Process.Start(start)!;
        Task<string> output = child.StandardOutput.ReadToEndAsync();
        Task<string> error = child.StandardError.ReadToEndAsync();
        if (!child.WaitForExit(TimeSpan.FromMinutes(2)))
        {
            child.Kill(entireProcessTree: true);
            Assert.Fail("The sample did not end.");
        }

        Assert.AreEqual(0, child.ExitCode, output.Result + error.Result);
    }
}
