// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface.Enhancements;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.Agent;

/// <summary>The codes of the enhancements have an entry and a page (T40.36.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-907")]
public sealed partial class EnhancementCodeCatalogTests
{
    private static readonly string[] s_codes =
    [
        .. Enumerable.Range(4001, 13).Select(static number => "PSA" + number.ToString(CultureInfo.InvariantCulture)),
        "PS4001",
        .. Enumerable.Range(4020, 5).Select(static number => "PS" + number.ToString(CultureInfo.InvariantCulture)),
    ];

    [GeneratedRegex("\"(PSA?40[0-9]{2})\"")]
    private static partial Regex CodeInSource { get; }

    [TestMethod]
    public void EveryCode_HasAnEntryAndASectionWithCauseExampleAndRemediation()
    {
        foreach (string code in s_codes)
        {
            Assert.IsTrue(CodeCatalog.TryGet(DiagnosticCode.Parse(code, CultureInfo.InvariantCulture), out CodeInfo? info), code);
            Assert.IsFalse(string.IsNullOrWhiteSpace(info.MessageTemplate) || string.IsNullOrWhiteSpace(info.Remediation), code);
            string page = File.ReadAllText(RepositoryFiles.Path("docs/agents/codes/" + code[..^2] + "xx.md"));
            int start = page.IndexOf("## " + code + "\n", StringComparison.Ordinal);
            Assert.IsGreaterThan(0, start, code);
            int end = page.IndexOf("\n## ", start, StringComparison.Ordinal);
            string section = page[start..(end < 0 ? page.Length : end)];
            foreach (string part in new[] { "- Name: `" + info.Name + "`", "- Meaning: " + info.MessageTemplate, "- Cause: ", "- Example: ", "Remediation: " + info.Remediation })
            {
                Assert.Contains(part, section, code);
            }
        }
    }

    [TestMethod]
    public void EveryCodeOfTheSources_AndOfTheTable_IsKnown()
    {
        string[] used =
        [
            .. Directory.EnumerateFiles(RepositoryFiles.Path("src"), "*.cs", SearchOption.AllDirectories)
                .Where(static path => !path.Replace('\\', '/').Contains("/obj/", StringComparison.Ordinal))
                .SelectMany(static path => CodeInSource.Matches(File.ReadAllText(path)))
                .Select(static match => match.Groups[1].Value),
            .. EnhancementCatalog.Entries.SelectMany(static entry => entry.ErrorCodes).Where(static code => code.StartsWith("PSA40", StringComparison.Ordinal)),
        ];

        Assert.IsNotEmpty(used);
        Assert.IsEmpty(used.Distinct().Except(s_codes));
    }
}
