// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formats.Conversion;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.Docs;

/// <summary>What <c>docs/ai/formats-odf.md</c> says about the OpenDocument formats in previewConversion holds (T23.26.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class OdfAgentDocumentTests
{
    [TestMethod]
    [Requirement("FR-ODP-501")]
    public void EveryRequestOfThePage_GivesAReport()
    {
        string[] requests = [.. Example().Matches(Page()).Select(static match => match.Groups[1].Value).Where(static text => text.Contains("\"op\"", StringComparison.Ordinal))];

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
        string text = Example().Matches(Page()).Select(static match => match.Groups[1].Value).Single(static example => example.Contains("\"losses\"", StringComparison.Ordinal));

        using var given = JsonDocument.Parse(text);
        using var written = JsonDocument.Parse(ConversionReport.FromJson(text).ToJson());

        Assert.IsTrue(JsonElement.DeepEquals(given.RootElement, written.RootElement), written.RootElement.GetRawText());
    }

    [TestMethod]
    [Requirement("FR-ODP-502")]
    public void EveryOptionOfTheSchema_IsNamedWithItsValues()
    {
        string page = Page();
        string[] names =
        [
            .. typeof(OdpSaveOptionsJson).GetProperties().Concat(typeof(OdfEncryptionOptionsJson).GetProperties()).Select(static property => JsonNamingPolicy.CamelCase.ConvertName(property.Name)),
            .. OdpSaveOptionsJson.VersionNames, .. OdpSaveOptionsJson.ExtensionNames, .. OdpSaveOptionsJson.TableStyleNames, .. OdpSaveOptionsJson.PolicyNames, .. PreviewConversionOperations.FormatNames,
        ];

        string[] missing = [.. names.Where(name => !page.Contains("`" + name + "`", StringComparison.Ordinal))];

        Assert.IsEmpty(missing, string.Join(' ', missing));
    }

    private static string Page()
    {
        return File.ReadAllText(RepositoryFiles.Path("docs/ai/formats-odf.md"));
    }

    [GeneratedRegex("```json\r?\n(.*?)\r?\n```", RegexOptions.CultureInvariant)]
    private static partial Regex Example();
}
