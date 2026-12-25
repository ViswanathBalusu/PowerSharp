// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;
using static PowerSharp.Tests.Agent.Operations.Tables.TableOps;

namespace PowerSharp.Tests.Agent.Operations.Tables;

/// <summary><c>docs/agents/operations/tables.md</c> documents every table operation, error code and lint rule, and its examples apply (spec 38, FR-AIX-092).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-092")]
public sealed partial class TableOperationDocsTests
{
    private static readonly string s_page = File.ReadAllText(RepositoryFiles.Path("docs/agents/operations/tables.md")).ReplaceLineEndings("\n");

    [TestMethod]
    public void EveryOperationCodeAndRule_HasItsText()
    {
        string[] operations = [.. OperationRegistry.Core.Operations.Where(static operation => operation.Group == "Tables").Select(static operation => operation.Name)];

        CollectionAssert.AreEquivalent(operations, Heading().Matches(s_page).Select(static match => match.Groups[1].Value).Where(static name => char.IsLower(name[0])).ToArray());
        for (int code = 1301; code <= 1312; code++)
        {
            StringAssert.Contains(s_page, FormattableString.Invariant($"| `PSA{code}` |"));
        }

        for (int rule = 1301; rule <= 1308; rule++)
        {
            StringAssert.Contains(s_page, FormattableString.Invariant($"| `PSL{rule}` |"));
        }
    }

    [TestMethod]
    public void EveryExample_Applies()
    {
        string[] examples = [.. Example().Matches(s_page).Select(static match => match.Groups[1].Value)];
        Assert.AreEqual(13, examples.Length);
        foreach (string example in examples)
        {
            (Presentation deck, Table table) = Deck(3, 3);
            string json = example.Replace("@table", Ref(table), StringComparison.Ordinal)
                .Replace("@cell", Ref(table[1, 1]), StringComparison.Ordinal)
                .Replace("@slide", Ref(deck.Slides[0]), StringComparison.Ordinal);

            ApplyResult result = new OperationEngine(OperationRegistry.Core).ApplyJson(deck, "{ \"ops\": [ " + json + " ] }");

            Assert.AreEqual(ApplyStatus.Applied, result.Status, example + " " + string.Join("; ", result.Errors));
            deck.Dispose();
        }
    }

    [GeneratedRegex("^## (\\S+)$", RegexOptions.Multiline)]
    private static partial Regex Heading();

    [GeneratedRegex("^```json\n(.+?)\n```$", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex Example();
}
