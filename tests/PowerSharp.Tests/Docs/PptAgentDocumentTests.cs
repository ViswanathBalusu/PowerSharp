// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formats.Conversion;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.Docs;

/// <summary>What <c>docs/ai/formats-ppt.md</c> says about PowerPoint 97 to 2003 in previewConversion, the save options and the lint rules holds (T22.29.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-505")]
public sealed partial class PptAgentDocumentTests
{
    [TestMethod]
    public void EveryRequestOfThePage_GivesAReport()
    {
        string[] requests = [.. Examples().Where(static text => text.Contains("\"op\"", StringComparison.Ordinal))];

        Assert.HasCount(2, requests);
        foreach (string text in requests)
        {
            using var deck = Presentation.Create();
            RequestReadResult request = RequestReader.Read("{\"ops\":[" + text + "]}", OperationRegistry.Core);
            Assert.IsEmpty(request.Errors, text);

            ApplyResult result = deck.Apply(request.Request!.Operations);

            Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join('\n', result.Errors));
            var report = ConversionReport.FromJson(result.Operations[0].Data!.Value.GetRawText());
            Assert.AreEqual(((PreviewConversionOperation)request.Request.Operations[0]).Format, report.TargetFormat.ToString(), ignoreCase: true);
        }
    }

    [TestMethod]
    public void TheReportOfThePage_IsOneThatTheLibraryWrites()
    {
        string text = Examples().Single(static example => example.Contains("\"losses\"", StringComparison.Ordinal));

        using var given = JsonDocument.Parse(text);
        using var written = JsonDocument.Parse(ConversionReport.FromJson(text).ToJson());

        Assert.IsTrue(JsonElement.DeepEquals(given.RootElement, written.RootElement), written.RootElement.GetRawText());
    }

    [TestMethod]
    public void EveryOptionOfTheSchema_AndEveryRule_IsNamed()
    {
        string page = Page();
        string[] names =
        [
            .. typeof(PreviewConversionOptions).GetProperties().Select(static property => JsonNamingPolicy.CamelCase.ConvertName(property.Name)),
            .. PreviewConversionOperations.FormatNames, .. PreviewConversionOperations.PolicyNames,
            .. PptTargetLintRules.All.Select(static rule => rule.Descriptor.Id),
            .. PptTargetLintRules.All.SelectMany(static rule => rule.Descriptor.Thresholds).Select(static threshold => threshold.Name),
        ];

        string[] missing = [.. names.Where(name => !page.Contains("`" + name + "`", StringComparison.Ordinal))];

        Assert.IsEmpty(missing, string.Join(' ', missing));
    }

    private static string[] Examples()
    {
        return [.. Example().Matches(Page()).Select(static match => match.Groups[1].Value)];
    }

    private static string Page()
    {
        return File.ReadAllText(RepositoryFiles.Path("docs/ai/formats-ppt.md"));
    }

    [GeneratedRegex("```json\r?\n(.*?)\r?\n```", RegexOptions.CultureInvariant)]
    private static partial Regex Example();
}
