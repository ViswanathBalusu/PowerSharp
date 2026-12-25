// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Reflection;
using PowerSharp.Conformance.Pptx;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;

namespace PowerSharp.Conformance.Samples;

/// <summary>
/// The decks that the shape samples write are valid and are not changed by loading and saving (T09.27.03). <c>powersharp-eng run-samples</c> compares what the samples print.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
[Requirement("FR-SHP-183")]
[Requirement("FR-SHP-230")]
public sealed class SampleDeckTests
{
    private static readonly IRoundTripSubject s_pptx = RoundTripSubject.Create(
        "pptx",
        static input => Presentation.Load(input, new LoadOptions { Format = DocumentFormat.Pptx }),
        static (presentation, output) => presentation.Save(output, DocumentFormat.Pptx));

    [TestMethod]
    [DataRow("FlowchartSample", "flowchart.pptx")]
    [DataRow("FreeformSample", "freeform.pptx")]
    public void TheDeckOfAShapeSample_IsValid_AndRoundTrips(string sample, string name)
    {
        SchemaSets schemas = SchemaAssert.RequireSchemas();
        using var folder = new TestTempDirectory();
        Run(sample, folder.Path);
        byte[] deck = File.ReadAllBytes(Path.Combine(folder.Path, name));

        SchemaAssert.Valid(deck, schemas, sample);
        RoundTripFileResult result = new RoundTripHarness(s_pptx, PptxNormalizations.Profile).RunFile(name, deck);
        Assert.AreEqual(RoundTripOutcome.Passed, result.Outcome, string.Join('\n', result.Failures));
    }

    private static void Run(string sample, string argument)
    {
        _ = Assembly.Load(sample).EntryPoint!.Invoke(null, [new[] { argument }]);
    }
}
