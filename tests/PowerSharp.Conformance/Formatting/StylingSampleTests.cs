// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Reflection;
using PowerSharp.Conformance.Pptx;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;

namespace PowerSharp.Conformance.Formatting;

/// <summary>The formatting sample writes a deck that is valid and that loading and saving do not change, and a picture (T10.25.03). <c>powersharp-eng run-samples</c> compares what it prints.</summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
[Requirement("FR-FMT-410")]
public sealed class StylingSampleTests
{
    private static readonly IRoundTripSubject s_pptx = RoundTripSubject.Create(
        "pptx",
        static input => Presentation.Load(input, new LoadOptions { Format = DocumentFormat.Pptx }),
        static (presentation, output) => presentation.Save(output, DocumentFormat.Pptx));

    [TestMethod]
    public void TheDeckOfTheSample_RoundTrips()
    {
        using TestTempDirectory folder = RunSample();

        RoundTripFileResult result = new RoundTripHarness(s_pptx, PptxNormalizations.Profile).RunFile("styling.pptx", File.ReadAllBytes(Path.Combine(folder.Path, "styling.pptx")));

        Assert.AreEqual(RoundTripOutcome.Passed, result.Outcome, string.Join('\n', result.Failures));
        Assert.IsGreaterThan(10_000L, new FileInfo(Path.Combine(folder.Path, "styling.png")).Length);
    }

    [TestMethod]
    public void TheDeckOfTheSample_IsValid()
    {
        SchemaSets schemas = SchemaAssert.RequireSchemas();
        using TestTempDirectory folder = RunSample();

        SchemaAssert.Valid(File.ReadAllBytes(Path.Combine(folder.Path, "styling.pptx")), schemas, "StylingSample");
    }

    private static TestTempDirectory RunSample()
    {
        var folder = new TestTempDirectory();
        _ = Assembly.Load("StylingSample").EntryPoint!.Invoke(null, [new[] { folder.Path }]);
        return folder;
    }
}
