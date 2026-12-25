// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Views;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.Agent.Operations.Animation;

/// <summary><c>docs/agents/operations/animation.md</c> documents every animation and transition operation, error code and lint rule; its examples apply, and what it calls refused is refused (T20.30.04, FR-AIX-092).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-092")]
public sealed partial class AnimationOperationDocsTests
{
    private static readonly string s_page = File.ReadAllText(RepositoryFiles.Path("docs/agents/operations/animation.md")).ReplaceLineEndings("\n");

    public static IEnumerable<object?[]> Examples()
    {
        return Example().Matches(s_page).Select(static match => (object?[])[Heading().Matches(s_page[..match.Index])[^1].Groups[1].Value, match.Groups[1].Success ? match.Groups[1].Value : null, match.Groups[2].Value]);
    }

    [TestMethod]
    public void EveryOperationCodeAndRule_HasItsText()
    {
        string[] operations = [.. OperationRegistry.Core.Operations.Where(static operation => operation.Group == "Animation" || operation.Name.Contains("Transition", StringComparison.Ordinal)).Select(static operation => operation.Name)];

        CollectionAssert.AreEquivalent(operations, Heading().Matches(s_page).Select(static match => match.Groups[1].Value).Where(static name => char.IsLower(name[0])).ToArray());
        CollectionAssert.IsSubsetOf(operations, Examples().Where(static example => example[1] is null).Select(static example => example[0]).ToArray());
        foreach (string code in Enumerable.Range(2001, 17).Select(static code => FormattableString.Invariant($"PSA{code}")).Concat(Enumerable.Range(2001, 14).Select(static rule => FormattableString.Invariant($"PSL{rule}"))))
        {
            StringAssert.Contains(s_page, "| `" + code + "` |");
        }
    }

    [TestMethod]
    [DynamicData(nameof(Examples))]
    public void Example_DoesWhatThePageSays(string operation, string? refusedWith, string json)
    {
        using var deck = new AnimationViewDeck();
        StringAssert.StartsWith(json, "{ \"op\": \"" + operation + "\"");
        string request = json.Replace("@effect", "@S/timing/main/effect:0", StringComparison.Ordinal).Replace("@slide", "@S", StringComparison.Ordinal).Replace("@title", "@1", StringComparison.Ordinal)
            .Replace("@picture", "@2", StringComparison.Ordinal).Replace("@button", "@3", StringComparison.Ordinal);

        if (refusedWith is null)
        {
            _ = AnimationOps.Applied(deck, request);
        }
        else
        {
            CollectionAssert.AreEqual(new[] { refusedWith }, AnimationOps.Refused(deck, request));
        }
    }

    [GeneratedRegex("^## (\\S+)", RegexOptions.Multiline)]
    private static partial Regex Heading();

    [GeneratedRegex("^```json(?: refused (PSA\\d+))?\n(.+?)\n```$", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex Example();
}
