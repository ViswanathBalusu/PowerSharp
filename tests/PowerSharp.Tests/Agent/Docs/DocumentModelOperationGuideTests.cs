// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.Agent.Docs;

/// <summary>
/// <c>docs/agents/document-model-operations.md</c> has a request and a result for every operation of spec 07 section 12.3 (T07.27.03): each request is valid against the published schema of
/// its operation, and gives the result that the page shows on the deck that the page describes.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-402")]
[Requirement("FR-AIX-092")]
public sealed partial class DocumentModelOperationGuideTests
{
    private static readonly string s_page = File.ReadAllText(RepositoryFiles.Path("docs/agents/document-model-operations.md")).ReplaceLineEndings("\n");
    private static readonly ApplyOptions s_options = ApplyOptions.Default with { Lint = false, ReturnDiff = false };

    [TestMethod]
    public void EveryOperationOfTheSpec_HasASection()
    {
        string spec = File.ReadAllText(RepositoryFiles.Path("docs/spec/07-document-model.md")).ReplaceLineEndings("\n");
        int start = spec.IndexOf("### 12.3 Operations", StringComparison.Ordinal);
        string table = spec[start..spec.IndexOf("### 12.4", start, StringComparison.Ordinal)];
        string[] operations = [.. SpecRow().Matches(table).SelectMany(static row => Name().Matches(row.Groups[1].Value)).Select(static name => name.Groups[1].Value)];

        Assert.HasCount(44, operations);
        CollectionAssert.AreEquivalent(operations, Examples().Select(static example => example.Heading).ToArray());
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void EveryRequest_IsValidAgainstThePublishedSchema()
    {
        foreach ((string heading, string request, _) in Examples())
        {
            AssertValid(heading, JsonElement.Parse(request));
        }

        foreach (JsonElement operation in JsonElement.Parse(Block("setup")).GetProperty("ops").EnumerateArray())
        {
            AssertValid(operation.GetProperty("op").GetString()!, operation);
        }
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void EveryExample_GivesTheResultThatThePageShows()
    {
        var results = JsonSchemaValidator.Create(JsonElement.Parse(File.ReadAllText(RepositoryFiles.Path("schemas/agent/apply-result.schema.json"))));
        using var other = Presentation.Create();
        Applied(other, "{ \"ops\": [ " + OtherDeck().Match(s_page).Groups[1].Value + " ] }", s_options);
        ApplyOptions options = s_options with { SourceDecks = new Dictionary<string, Presentation> { ["other"] = other } };

        var differences = new List<string>();
        foreach ((string heading, string request, string expected) in Examples())
        {
            JsonElement result = Run(request);
            string actual = result.GetProperty("operations")[0].GetRawText();
            if (actual != expected)
            {
                differences.Add(heading + "\t" + actual);
            }

            if (heading == "setFirstSlideNumber" && result.GetRawText() != Block("response"))
            {
                differences.Add("response\t" + result.GetRawText());
            }
        }

        Assert.IsEmpty(differences, "The page shows other results than these:\n" + string.Join('\n', differences));

        JsonElement Run(string request)
        {
            using var deck = Presentation.Create();
            Applied(deck, Block("setup"), options);
            var result = JsonElement.Parse(Applied(deck, "{ \"ops\": [ " + request + " ] }", options).ToJson(OperationRegistry.Core));
            Assert.AreEqual(string.Empty, string.Join("; ", results.Validate(result).Violations), request);
            return Compact(result);
        }
    }

    private static ApplyResult Applied(Presentation deck, string json, ApplyOptions options)
    {
        IReadOnlyList<DeckOperation> operations = RequestReader.Read(json, OperationRegistry.Core, null).Request?.Operations ?? throw new AssertFailedException("The request cannot be read: " + json);
        ApplyResult result = new OperationEngine(OperationRegistry.Core).Apply(deck, operations, options);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, json + " " + string.Join("; ", result.Errors.Select(static error => error.Code + " " + error.JsonPointer + " " + error.Message)));
        return result;
    }

    private static void AssertValid(string name, JsonElement operation)
    {
        Assert.AreEqual(name, operation.GetProperty("op").GetString());
        string schema = File.ReadAllText(RepositoryFiles.Path("schemas/agent/operations/" + name + ".schema.json"));
        Assert.AreEqual(string.Empty, string.Join("; ", JsonSchemaValidator.Create(JsonElement.Parse(schema)).Validate(operation).Violations), name);
    }

    private static List<(string Heading, string Request, string Result)> Examples()
    {
        return [.. Example().Matches(s_page).Select(static match => (match.Groups[1].Value, match.Groups[2].Value, match.Groups[3].Value))];
    }

    private static string Block(string kind)
    {
        string mark = "\n```json " + kind + "\n";
        int start = s_page.IndexOf(mark, StringComparison.Ordinal) + mark.Length;
        return s_page[start..s_page.IndexOf("\n```", start, StringComparison.Ordinal)];
    }

    // The page has the results on one line, with characters outside ASCII as they are.
    private static JsonElement Compact(JsonElement value)
    {
        return JsonElement.Parse(JsonSerializer.Serialize(value, s_compact));
    }

    private static readonly JsonSerializerOptions s_compact = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    [GeneratedRegex("^### (\\S+)\n\n[^\n]+\n\n```json\n([^\n]+)\n```\n\nResult:\n\n```json result\n([^\n]+)\n```$", RegexOptions.Multiline)]
    private static partial Regex Example();

    [GeneratedRegex("it has one slide, made with `([^`]+)`")]
    private static partial Regex OtherDeck();

    [GeneratedRegex("^\\| ([^|]+) \\|", RegexOptions.Multiline)]
    private static partial Regex SpecRow();

    [GeneratedRegex("`([a-z]\\w+)`")]
    private static partial Regex Name();
}
