// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Testing;
using PowerSharp.Testing.Harness;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Conformance.Tests;

/// <summary>T36.03.06: golden files of both forms of the difference report.</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-TST-098")]
public sealed class DiffReportWriterTests
{
    private static readonly RoundTripFileResult[] s_results =
    [
        new(
            "team-authored/sample",
            RoundTripOutcome.Failed,
            [
                new("PSH-RT-004", "ppt/slides/slide1.xml", "/p:sld/p:cSld@name", "AttributeValue", "a<b", "c&d", null) { Context = "<p:cSld name=\"a<b\">..." },
                new("PSH-RT-008", "(package)", null, "Save", null, "threw IOException: C:\\Users\\someone\\deck.pptx", null),
                new("PSH-RT-004", "ppt/slides/slide1.xml", "/p:sld/p:clrMapOvr", "MissingElement", "<p:clrMapOvr>...", null, null),
            ],
            [],
            new Dictionary<string, int>(),
            IsTruncated: false,
            SkipReason: null),
        new("team-authored/absent", RoundTripOutcome.Skipped, [], [], new Dictionary<string, int>(), IsTruncated: false, "not in the cache"),
    ];

    [TestMethod]
    public void ToJson_Differences_MatchesTheGoldenFile()
    {
        Snapshot.Match(DiffReportWriter.ToJson("pptx", s_results), extension: ".json");
    }

    [TestMethod]
    public void ToHtml_Differences_MatchesTheGoldenFile()
    {
        Snapshot.Match(DiffReportWriter.ToHtml("pptx", s_results), extension: ".html");
    }

    [TestMethod]
    public void Compare_AttributeDifference_GivesTheElementAsContext()
    {
        XmlDiffResult result = XmlSemanticDiff.Compare("<r><s a=\"1\"/></r>", "<r><s a=\"2\"/></r>");

        Assert.AreEqual("<s a=\"1\"/>", result.Failures.Single().Context);
    }
}
