// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.AgentInterface;

/// <summary>The lint codes of the enhancements have an entry and a page (T40.36.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-907")]
public sealed partial class EnhancementLintCatalogTests
{
    // The severities of the table of section 12.
    private static readonly Dictionary<string, string> s_severities = new(StringComparer.Ordinal)
    {
        ["PSL4001"] = "warning",
        ["PSL4002"] = "warning",
        ["PSL4003"] = "warning",
        ["PSL4004"] = "info",
        ["PSL4005"] = "info",
        ["PSL4010"] = "warning",
        ["PSL4011"] = "info",
        ["PSL4020"] = "warning",
        ["PSL4030"] = "error",
        ["PSL4031"] = "error",
        ["PSL4032"] = "warning",
        ["PSL4033"] = "error",
        ["PSL4034"] = "warning",
        ["PSL4040"] = "info",
        ["PSL4041"] = "info",
        ["PSL4042"] = "warning",
        ["PSL4043"] = "info",
        ["PSL4044"] = "warning",
    };

    public static IEnumerable<string> Codes => s_severities.Keys;

    [GeneratedRegex("^- Suggested operation: `([A-Za-z]+)`", RegexOptions.Multiline)]
    private static partial Regex SuggestedOperation { get; }

    [TestMethod]
    [DynamicData(nameof(Codes))]
    public void EveryCode_HasAnEntryAndASection(string code)
    {
        Assert.IsTrue(CodeCatalog.TryGet(DiagnosticCode.Parse(code, CultureInfo.InvariantCulture), out CodeInfo? info));
        Assert.IsFalse(string.IsNullOrWhiteSpace(info.MessageTemplate) || string.IsNullOrWhiteSpace(info.Remediation));
        string section = Section(code);
        foreach (string part in new[] { "- Name: `" + info.Name + "`", "- Meaning: " + info.MessageTemplate, "- Severity: " + s_severities[code] + "\n", "- Raised by: ", "- Threshold: ", "- Cause: ", "- Example: ", "Remediation: " + info.Remediation })
        {
            Assert.Contains(part, section);
        }
    }

    [TestMethod]
    [DynamicData(nameof(Codes))]
    public void TheSuggestedOperation_Exists(string code)
    {
        string section = Section(code);
        Match match = SuggestedOperation.Match(section);

        Assert.IsTrue(match.Success || section.Contains("- Suggested operation: none", StringComparison.Ordinal));
        Assert.IsTrue(!match.Success || OperationRegistry.Core.TryGetDescriptor(match.Groups[1].Value, out _), match.Value);
    }

    [TestMethod]
    public void TheRules_HaveTheSeveritiesOfTheTable()
    {
        LintRuleDescriptor[] rules = [.. LintRuleRegistry.Core.Rules.Where(static rule => rule.Id.StartsWith("PSL40", StringComparison.Ordinal))];

        Assert.IsNotEmpty(rules);
        foreach (LintRuleDescriptor rule in rules)
        {
            Assert.AreEqual(s_severities[rule.Id], rule.DefaultSeverity.ToString().ToLowerInvariant(), rule.Id);
        }
    }

    [TestMethod]
    public void ThePage_HasNoOtherCode()
    {
        string[] sections = [.. File.ReadAllLines(Page).Where(static line => line.StartsWith("## ", StringComparison.Ordinal)).Select(static line => line[3..])];

        CollectionAssert.AreEqual(s_severities.Keys.ToArray(), sections);
    }

    private static string Page => RepositoryFiles.Path("docs/agents/codes/PSL40xx.md");

    private static string Section(string code)
    {
        string page = File.ReadAllText(Page);
        int start = page.IndexOf("## " + code + "\n", StringComparison.Ordinal);
        Assert.IsGreaterThan(0, start);
        int end = page.IndexOf("\n## ", start, StringComparison.Ordinal);
        return page[start..(end < 0 ? page.Length : end)];
    }
}
