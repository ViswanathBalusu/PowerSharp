// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.RegularExpressions;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;
using PowerSharp.Vba.Risk;

namespace PowerSharp.Tests.Agent.Schemas;

/// <summary>
/// Every code of the package, PPTX, PPT, security and macro chapters has an entry with a remediation, and a section on its page (T06.11.04, T21.15.05, T22.25.05, T32.14.07, T33.09.03).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-502")]
[Requirement("FR-PPTX-303")]
[Requirement("FR-PPT-505")]
[Requirement("FR-SEC-306")]
[Requirement("FR-VBA-205")]
public sealed partial class CodeCatalogCoverageTests
{
    [GeneratedRegex("\"(PS[AL]?(?:06|21|22|32|33)[0-9]{2})\"")]
    private static partial Regex CodeInSource { get; }

    [TestMethod]
    [DataRow("06")]
    [DataRow("21")]
    [DataRow("22")]
    [DataRow("32")]
    [DataRow("33")]
    public void EveryCode_HasARemediation_AndASectionThatSaysTheSame(string block)
    {
        CodeInfo[] codes = [.. CodeCatalog.All.Where(info => !info.IsRetired && info.Code.Value[^4..^2] == block)];

        Assert.IsNotEmpty(codes);
        foreach (IGrouping<string, CodeInfo> page in codes.GroupBy(static info => info.Code.Value[..^2]))
        {
            string text = File.ReadAllText(RepositoryFiles.Path("docs/agents/codes/" + page.Key + "xx.md"));
            foreach (CodeInfo info in page)
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(info.Remediation), info.Code.Value);
                string section = Section(text, info.Code.Value);
                Assert.Contains("- Name: `" + info.Name + "`", section, info.Code.Value);
                Assert.Contains("- Meaning: " + info.MessageTemplate, section, info.Code.Value);
                Assert.Contains("Remediation: " + info.Remediation, section, info.Code.Value);
            }
        }
    }

    [TestMethod]
    public void EveryCodeOfTheSources_HasAnEntry()
    {
        string[] used =
        [
            .. Directory.EnumerateFiles(RepositoryFiles.Path("src"), "*.cs", SearchOption.AllDirectories)
                .Where(static path => !path.Replace('\\', '/').Contains("/obj/", StringComparison.Ordinal))
                .SelectMany(static path => CodeInSource.Matches(File.ReadAllText(path)))
                .Select(static match => match.Groups[1].Value)
                .Distinct(),
        ];

        Assert.IsNotEmpty(used);
        Assert.IsEmpty(used.Where(static code => !CodeCatalog.TryGet(DiagnosticCode.Parse(code, CultureInfo.InvariantCulture), out _)));
    }

    [TestMethod]
    public void EveryMacroRule_HasASection_AndThePageSaysThatItIsAHeuristic()
    {
        string text = File.ReadAllText(RepositoryFiles.Path("docs/agents/codes/VBAR.md"));

        Assert.Contains("A finding is a heuristic, not a verdict", text);
        foreach (MacroRule rule in MacroRuleTable.Default.Rules)
        {
            string section = Section(text, rule.Id);
            Assert.Contains("- Meaning: " + rule.Explanation, section, rule.Id);
            Assert.Contains("Remediation: ", section, rule.Id);
        }
    }

    private static string Section(string page, string code)
    {
        int start = page.IndexOf("## " + code + "\n", StringComparison.Ordinal);
        Assert.IsGreaterThan(0, start, code);
        int end = page.IndexOf("\n## ", start, StringComparison.Ordinal);
        return page[start..(end < 0 ? page.Length : end)];
    }
}
