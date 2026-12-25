// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;

namespace PowerSharp.Samples.Tests;

/// <summary>The files of the three chart samples are valid against the schemas (T16.30.03). What the samples print is checked by the samples job.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-437")]
public sealed class ChartSampleTests
{
    [TestMethod]
    [DataRow("CreateCharts")]
    [DataRow("EditChartData")]
    [DataRow("AgentChartBatch")]
    public void SavedFile_IsValid(string sample)
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory("powersharp-chart-sample-");
        try
        {
            string path = Path.Combine(folder.FullName, "deck.pptx");
            MethodInfo main = Assembly.Load(sample).EntryPoint!;
            _ = main.Invoke(null, [new[] { path }]);

            // The extended chart parts are written as PowerPoint writes them, which the printed schema has in another form (spec 16, sections 5.11 and 5.12).
            SchemaAssert.Valid(PrintedChartSchema.Convert(File.ReadAllBytes(path)), message: sample);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
