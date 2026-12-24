// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Reflection;
using PowerSharp.Testing;

namespace PowerSharp.Samples.Tests;

/// <summary>The samples that draw charts write their files (T17.30.02). <c>powersharp-eng run-samples</c> compares what they print.</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("FR-CHR-150")]
[Requirement("FR-CHR-160")]
public sealed class ChartRenderingSampleTests
{
    [TestMethod]
    [DataRow("RenderChart", "slide.png", 1000)]
    [DataRow("ActualLayout", "layout.txt", 200)]
    [DataRow("ChartSnapshot", "chart.png", 1000)]
    [DataRow("ChartSnapshot", "chart.emf", 1000)]
    [DataRow("ChartSnapshot", "chart.svg", 1000)]
    public void File_IsWritten(string sample, string file, int atLeast)
    {
        using var folder = new TestTempDirectory();
        _ = Assembly.Load(sample).EntryPoint!.Invoke(null, [new[] { folder.Path }]);

        Assert.IsGreaterThan((long)atLeast, new FileInfo(Path.Combine(folder.Path, file)).Length);
    }
}
