// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.CorpusGen;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Tools;

/// <summary>T39.22.03: the results of the read tools on the M and L decks of the corpus stay within the default budget (FR-AIS-102).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-102")]
public sealed class ResultSizeCorpusTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(600_000)]
    [DataRow(SizeClass.M)]
    [DataRow(SizeClass.L)]
    public async Task ReadTools_CorpusDeck_StayWithinTheDefaultBudget(SizeClass size)
    {
        // The size of the results is measured, not the time: checking the L deck takes most of the default minute when the computer is busy.
        using var session = new PresentationSession(new PresentationSessionOptions { Limits = ResourceLimits.Untrusted with { MaxDuration = TimeSpan.FromMinutes(5) } });
        using var file = new MemoryStream(CorpusGenerator.Generate(size));
        _ = await session.OpenAsync(file);
        var options = new ToolsetOptions { Session = session };
        PowerSharpToolFunction[] tools = [.. PowerSharpTools.Create(options).Cast<PowerSharpToolFunction>()];
        foreach ((string name, string arguments) in ((string, string)[])[
            ("describe_presentation", "{}"), ("describe_presentation", "{\"detail\":\"full\"}"), ("describe_slide", "{\"slide\":\"slide#1\",\"detail\":\"full\"}"),
            ("describe_template", "{}"), ("find_text", "{\"query\":\"e\"}"), ("lint_presentation", "{}"), ("get_schema", "{}"), ("get_schema", "{\"name\":\"deck-operation\"}")])
        {
            var values = new AIFunctionArguments();
            foreach (JsonProperty property in JsonElement.Parse(arguments).EnumerateObject())
            {
                values[property.Name] = property.Value;
            }

            string text = (string)(await tools.First(tool => tool.Name == name).InvokeAsync(values))!;
            int tokens = options.Tokens.Count(text);
            TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{size} {name} {arguments}: {tokens} of {options.MaxResultTokens} tokens"));
            Assert.IsFalse(JsonElement.Parse(text).TryGetProperty("error", out JsonElement error), name + " " + arguments + ": " + error);
            Assert.IsLessThanOrEqualTo(options.MaxResultTokens, tokens, name + " " + arguments);
        }
    }
}
