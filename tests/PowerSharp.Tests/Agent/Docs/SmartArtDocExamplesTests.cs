// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations.SmartArt;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.Agent.Docs;

/// <summary><c>docs/agents/smartart.md</c> documents every SmartArt operation, and its examples give the result that the page says (T18.30.03, spec 38 FR-AIX-092).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-092")]
public sealed partial class SmartArtDocExamplesTests
{
    private static readonly string s_page = File.ReadAllText(RepositoryFiles.Path("docs/agents/smartart.md")).ReplaceLineEndings("\n");

    [TestMethod]
    public void EveryOperation_HasItsSection()
    {
        string[] operations = [.. OperationRegistry.Core.Operations.Where(static operation => operation.Group == "SmartArt").Select(static operation => operation.Name)];

        CollectionAssert.AreEquivalent(operations, Heading().Matches(s_page).Select(static match => match.Groups[1].Value).Where(static name => char.IsLower(name[0])).ToArray());
    }

    [TestMethod]
    public void EveryExample_GivesTheResultThatThePageSays()
    {
        string[] examples = [.. Example().Matches(s_page).Select(static match => match.Groups[1].Value)];
        Assert.AreEqual(18, examples.Length);
        foreach (string example in examples)
        {
            SmartArtLayout layout = example.Contains("Assistant", StringComparison.Ordinal) || example.Contains("OrgChart", StringComparison.Ordinal)
                ? SmartArtLayout.OrganizationChart
                : SmartArtLayout.BasicBlockList;
            using Presentation deck = SmartArtOps.Deck(layout);
            string json = example.Replace("@slide", SmartArtOps.SlideRef(deck), StringComparison.Ordinal)
                .Replace("@frame", SmartArtOps.FrameRef(deck), StringComparison.Ordinal)
                .Replace("@plan", SmartArtOps.NodeRef(deck, "Plan"), StringComparison.Ordinal)
                .Replace("@scope", SmartArtOps.NodeRef(deck, "Scope"), StringComparison.Ordinal)
                .Replace("@build", SmartArtOps.NodeRef(deck, "Build"), StringComparison.Ordinal);
            string? expected = example.Contains("NodePicture", StringComparison.Ordinal) ? "PSA1815"
                : example.Contains("refreshSmartArtDrawing", StringComparison.Ordinal) || example.Contains("convertSmartArtToShapes", StringComparison.Ordinal) ? "PSA1811"
                : null;

            ApplyResult result = new OperationEngine(OperationRegistry.Core).ApplyJson(deck, "{ \"ops\": [ " + json + " ] }");

            Assert.AreEqual(expected is null ? ApplyStatus.Applied : ApplyStatus.Rejected, result.Status, example + " " + string.Join("; ", result.Errors));
            if (expected is not null)
            {
                Assert.AreEqual(expected, result.Errors.Single().Code, example);
            }
        }
    }

    [GeneratedRegex("^## (\\S+)$", RegexOptions.Multiline)]
    private static partial Regex Heading();

    [GeneratedRegex("^```json\n(.+?)\n```$", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex Example();
}
