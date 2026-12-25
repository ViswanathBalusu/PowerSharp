// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.Agent;

/// <summary>The codes of exports: each has a cause and a remediation, in the embedded catalog and on its page (T27.23.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PDF-489")]
[Requirement("FR-XPS-112")]
[Requirement("FR-SVG-155")]
[Requirement("FR-WEB-347")]
[Requirement("FR-AIX-091")]
public sealed class ExportCodeCatalogTests
{
    private static readonly string[] s_blocks = ["PS27", "PSA27", "PSL27", "PS28", "PSA28", "PSL28", "PS29", "PSA29", "PSL29", "PS30", "PSA30", "PSL30"];

    public static IEnumerable<string> Blocks => s_blocks;

    [TestMethod]
    [DynamicData(nameof(Blocks))]
    public void EveryCode_HasACauseAndARemediation(string block)
    {
        CodeInfo[] codes = [.. CodeCatalog.All.Where(code => code.Code.ToString()[..^2] == block).OrderBy(static code => code.Code.ToString(), StringComparer.Ordinal)];
        Assert.IsNotEmpty(codes);

        string page = File.ReadAllText(RepositoryFiles.Path("docs/agents/codes/" + block + "xx.md"));
        string[] sections = page.Split("\n## ")[1..];
        CollectionAssert.AreEqual(codes.Select(static code => code.Code.ToString()).ToArray(), sections.Select(static section => section[..section.IndexOf('\n', StringComparison.Ordinal)]).ToArray());
        for (int i = 0; i < codes.Length; i++)
        {
            Assert.IsGreaterThanOrEqualTo(40, codes[i].Remediation.Length, codes[i].Code.ToString());
            Assert.Contains("- Name: `" + codes[i].Name + "`\n", sections[i]);
            Assert.Contains("- Meaning: " + codes[i].MessageTemplate + "\n", sections[i]);
            Assert.Contains("\n- Cause: ", sections[i]);
            Assert.Contains("\nRemediation: " + codes[i].Remediation + "\n", sections[i]);
        }
    }
}
