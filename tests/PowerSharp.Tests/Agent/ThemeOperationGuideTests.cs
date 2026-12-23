// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent;

/// <summary>The examples of docs/agents/theme-operations.md are valid against the published schemas (T08.14.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-204")]
public sealed class ThemeOperationGuideTests
{
    private static readonly string[] s_operations =
    [
        "applyTheme", "applyDesign", "applyColorVariant", "renameTheme", "setThemeColors", "setThemeFonts", "setThemeFormatStyle", "setColorMap",
        "setThemeOverride", "clearThemeOverride", "setShapeStyle", "convertColorsToTheme",
    ];

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void EveryOperation_HasARequestAndAResultThatTheSchemasAccept()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "PowerSharp.slnx")))
        {
            root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("The repository root was not found.");
        }

        string page = File.ReadAllText(Path.Combine(root, "docs", "agents", "theme-operations.md")).ReplaceLineEndings("\n");
        Assert.IsTrue(AgentSchemas.TryGetText("apply-result", out string? resultSchema));
        var results = JsonSchemaValidator.Create(JsonElement.Parse(resultSchema));
        var requested = new List<string>();
        int answered = 0;
        foreach (Match block in Regex.Matches(page, "```json\n(.*?)\n```", RegexOptions.Singleline, TimeSpan.FromSeconds(1)))
        {
            var value = JsonElement.Parse(block.Groups[1].Value);
            if (!value.TryGetProperty("ops", out JsonElement ops))
            {
                Assert.AreEqual(string.Empty, string.Join("; ", results.Validate(value).Violations));
                answered++;
                continue;
            }

            foreach (JsonElement op in ops.EnumerateArray())
            {
                string name = op.GetProperty("op").GetString()!;
                Assert.IsTrue(OperationRegistry.Core.TryGetDescriptor(name, out OperationDescriptor? descriptor), name);
                Assert.AreEqual(string.Empty, string.Join("; ", JsonSchemaValidator.Create(descriptor.GetSchema()).Validate(op).Violations), name);
                requested.Add(name);
            }
        }

        CollectionAssert.AreEquivalent(s_operations, requested);
        Assert.AreEqual(s_operations.Length, answered);
    }
}
