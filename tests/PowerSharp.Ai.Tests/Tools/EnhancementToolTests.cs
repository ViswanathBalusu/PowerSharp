// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface.Enhancements;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Tools;

/// <summary>The tools of the enhancements (spec 40 section 12).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-902")]
[Requirement("FR-ENH-903")]
[Requirement("FR-ENH-904")]
[Requirement("FR-ENH-905")]
public sealed class EnhancementToolTests
{
    private static readonly string[] s_reading = ["diff_decks", "extract_binding_schema", "preview_reflow", "export_deck_as_code", "export_xliff", "export_operation_log", "estimate_rehearsal", "read_provenance", "describe_import_source"];

    private static readonly string[] s_destructive = ["merge_decks", "sanitize_document"];

    private static readonly string[] s_making = ["bind_template", "import_markdown", "pseudo_localize", "import_deck_as_code"];

    private static ToolsetOptions Options(IApprovalHandler? approval = null, ApprovalScope scope = ApprovalScope.Destructive)
    {
        return new ToolsetOptions
        {
            IncludeReportTools = true,
            IncludeEnhancementTools = true,

            // A deck of the default template is 105 kB as code, more than the default budget of a result.
            MaxResultTokens = 100_000,
            Approval = approval,
            ApprovalScope = scope,
            MarkdownImporter = static (markdown, template, splitOn, findDeck, keepDeck, cancellationToken) =>
            {
                var made = Presentation.Create();
                _ = made.Slides.Add(made.Layouts[0]);
                return Task.FromResult(NewDeckResult.Keep(made, "{\"slides\":[],\"errors\":[],\"warnings\":[]}", keepDeck));
            },
            ProvenanceReader = static _ => "{\"deck\":{\"manifest\":false,\"status\":\"none\"},\"imageCount\":0,\"images\":[],\"aiRecords\":[]}",
        };
    }

    [TestMethod]
    public async Task Catalog_EveryNameOfSection12_IsAToolOrAnOperationOfApplyOperations()
    {
        using TestSession test = await TestSession.CreateAsync(Options());
        HashSet<string> tools = [.. test.Tools.Select(static tool => tool.Name)];
        HashSet<string> operations = [.. OperationRegistry.Core.Operations.Select(static operation => operation.Name)];

        // The table of section 12 is internal to PowerSharp.
        var entries = (System.Collections.IEnumerable)typeof(OperationRegistry).Assembly.GetType("PowerSharp.AgentInterface.Enhancements.EnhancementCatalog")!.GetProperty("Entries")!.GetValue(null)!;
        string[] missing = [.. entries.Cast<object>().Select(static entry => (string)entry.GetType().GetProperty("Name")!.GetValue(entry)!).Where(name => !operations.Contains(name) && !tools.Contains(SnakeCase(name)))];

        // importMarkdown, mergeDecks and importDeckAsCode are tools, and the check brand and security tools have their own names.
        CollectionAssert.AreEquivalent((string[])["addProvenance"], missing, "addProvenance has no operation yet (T40.24).");
    }

    [TestMethod]
    public async Task EnhancementTools_AreNotOfferedByDefault()
    {
        using TestSession test = await TestSession.CreateAsync();
        CollectionAssert.DoesNotContain(test.Tools.Select(static tool => tool.Name).ToArray(), "diff_decks");
    }

    [TestMethod]
    public async Task EnhancementTools_AnnotationsAndSchemas_FollowTheSpecification()
    {
        using TestSession test = await TestSession.CreateAsync(Options());
        foreach (string name in s_reading)
        {
            Assert.IsTrue(test.Tool(name).Annotations is { ReadOnly: true, Idempotent: true, Destructive: false, OpenWorld: false }, name);
        }

        foreach (string name in s_destructive)
        {
            Assert.IsTrue(test.Tool(name).Annotations is { ReadOnly: false, Destructive: true }, name);
            Assert.IsTrue(test.Tool(name).JsonSchema.GetProperty("properties").TryGetProperty("dryRun", out _), name);
        }

        foreach (string name in s_making)
        {
            Assert.IsTrue(test.Tool(name).Annotations is { ReadOnly: false, Destructive: false }, name);
        }

        foreach (string name in s_reading.Concat(s_destructive).Concat(s_making))
        {
            Assert.AreEqual("object", test.Tool(name).JsonSchema.GetProperty("type").GetString(), name);
            Assert.IsFalse(test.Tool(name).JsonSchema.GetProperty("additionalProperties").GetBoolean(), name);
            Assert.IsNotNull(test.Tool(name).ReturnJsonSchema, name);
        }
    }

    [TestMethod]
    public async Task EveryEnhancementTool_CalledByAModel_AnswersByItsSchema()
    {
        using TestSession test = await TestSession.CreateAsync(Options());
        await test.Session.UseAsync(
            test.Deck,
            open =>
            {
                _ = open.Presentation.Slides[2].Shapes.Shapes.OfType<PowerSharp.Shapes.AutoShape>().First().TextBody!.Paragraphs[0].AppendRun(" {{ name }}");
                return true;
            },
            CancellationToken.None);
        DeckHandle other = (await test.Session.BuildAsync(PowerSharp.AgentInterface.Builder.DeckOutline.FromJson(TestSession.Outline))).Deck!.Value;
        DeckHandle logged = await test.Session.CreateAsync("Logged", new CreateOptions { EnableOperationLog = true });
        string one = test.Deck.ToString();
        string slide = await test.SlideAsync(0);

        (string Name, string Arguments)[] calls =
        [
            ("diff_decks", $$"""{"before":"{{one}}","after":"{{other}}"}"""),
            ("merge_decks", $$"""{"base":"{{one}}","ours":"{{one}}","theirs":"{{other}}"}"""),
            ("extract_binding_schema", $$"""{"deck":"{{one}}"}"""),
            ("bind_template", $$$"""{"deck":"{{{one}}}","data":{"name":"Contoso"},"asNewDeck":true}"""),
            ("bind_template", $$$"""{"deck":"{{{one}}}","data":{"name":"Contoso"}}"""),
            ("import_markdown", """{"markdown":"# Plan"}"""),
            ("pseudo_localize", $$"""{"deck":"{{one}}"}"""),
            ("preview_reflow", $$"""{"deck":"{{one}}","size":"screen4x3","mode":"fit","slides":["{{slide}}"]}"""),
            ("export_deck_as_code", $$"""{"deck":"{{one}}"}"""),
            ("export_xliff", $$"""{"deck":"{{one}}","language":"de-DE"}"""),
            ("export_operation_log", $$"""{"deck":"{{logged}}"}"""),
            ("estimate_rehearsal", $$"""{"deck":"{{one}}","wordsPerMinute":120}"""),
            ("read_provenance", $$"""{"deck":"{{one}}"}"""),
            ("sanitize_document", $$"""{"deck":"{{one}}","categories":["speakerNotes"]}"""),
            ("describe_import_source", """{"source":{"dataUri":"data:text/csv,Region%2CSales%0ANorth%2C12"}}"""),
        ];
        var script = new FunctionCallScript();
        foreach ((string name, string arguments) in calls)
        {
            _ = script.Call(name, JsonElement.Parse(arguments).EnumerateObject().ToDictionary(static member => member.Name, static member => (object?)member.Value));
        }

        using ScriptedChatClient client = script.Finish("Done.").CreateClient();
        FunctionCallLoopResult result = await FunctionCallLoop.RunAsync(
            client, [new ChatMessage(ChatRole.User, "Check the deck.")], new ChatOptions { Tools = [.. test.Tools] }, maxRequests: calls.Length + 1);
        client.VerifyAllConsumed();

        FunctionResultContent[] results = [.. result.Messages.SelectMany(static message => message.Contents).OfType<FunctionResultContent>()];
        Assert.HasCount(calls.Length, results);
        for (int i = 0; i < calls.Length; i++)
        {
            string text = results[i].Result as string ?? ((AIContent[])results[i].Result!).OfType<TextContent>().Single().Text;
            var json = JsonElement.Parse(text);
            Assert.IsFalse(json.TryGetProperty("error", out _), calls[i].Name + ": " + text);
            Schemas.AssertValid(test.Tool(calls[i].Name).ReturnJsonSchema!.Value, json, calls[i].Name);
        }
    }

    [TestMethod]
    public async Task ExportDeckAsCode_ThenImport_MakesANewDeckWithTheSameSlides()
    {
        using TestSession test = await TestSession.CreateAsync(Options());
        JsonElement document = await test.CallAsync("export_deck_as_code");

        JsonElement made = await test.CallAsync("import_deck_as_code", "{\"document\":" + document.GetRawText() + "}");

        Assert.AreEqual(3, made.GetProperty("created").GetArrayLength());
        Assert.HasCount(2, test.Session.GetDecks());
    }

    [TestMethod]
    public async Task NewDeckTools_DryRun_KeepNoDeckAndChangeNothing()
    {
        using TestSession test = await TestSession.CreateAsync(Options());
        long version = await test.VersionAsync();

        JsonElement bound = await test.CallAsync("bind_template", "{\"data\":{},\"asNewDeck\":true,\"dryRun\":true}");
        JsonElement longer = await test.CallAsync("pseudo_localize", "{\"dryRun\":true}");
        JsonElement imported = await test.CallAsync("import_markdown", "{\"markdown\":\"# Plan\",\"dryRun\":true}");

        foreach (JsonElement result in (JsonElement[])[bound, longer, imported])
        {
            Assert.IsTrue(result.GetProperty("isDryRun").GetBoolean(), result.ToString());
            Assert.IsFalse(result.TryGetProperty("deck", out _), result.ToString());
        }

        Assert.HasCount(1, test.Session.GetDecks());
        Assert.AreEqual(version, await test.VersionAsync());
    }

    [TestMethod]
    public async Task PseudoLocalize_LeavesTheDeckAsItIs()
    {
        using TestSession test = await TestSession.CreateAsync(Options());
        long version = await test.VersionAsync();

        JsonElement made = await test.CallAsync("pseudo_localize");

        Assert.AreNotEqual(test.Deck.ToString(), made.GetProperty("deck").GetString());
        Assert.AreEqual(version, await test.VersionAsync());
    }

    [TestMethod]
    public async Task DiffDecks_WithPictures_ReturnsOnePerChangedSlide()
    {
        using TestSession test = await TestSession.CreateAsync(Options());
        DeckHandle other = (await test.Session.BuildAsync(PowerSharp.AgentInterface.Builder.DeckOutline.FromJson(TestSession.Outline.Replace("Grow in the North", "Grow in the South", StringComparison.Ordinal)))).Deck!.Value;

        object? result = await test.InvokeAsync("diff_decks", $$"""{"before":"{{test.Deck}}","after":"{{other}}","includeVisual":true}""");

        var contents = (AIContent[])result!;
        var report = JsonElement.Parse(contents.OfType<TextContent>().Single().Text);
        Assert.AreEqual(contents.OfType<DataContent>().Count(), report.GetProperty("pictures").GetInt32());
        Assert.IsGreaterThan(0, report.GetProperty("pictures").GetInt32());
        Assert.IsFalse(report.GetProperty("morePictures").GetBoolean());
    }

    [TestMethod]
    public async Task DiffDecks_DeckNotOpen_IsPsa4010AtItsPlace()
    {
        using TestSession test = await TestSession.CreateAsync(Options());

        JsonElement error = await test.ErrorAsync("diff_decks", $$"""{"before":"{{test.Deck}}","after":"deck-00000000000000000000000000000000"}""", "PSA4010");

        Assert.AreEqual("/after", error.GetProperty("jsonPointer").GetString());
    }

    [TestMethod]
    public async Task SanitizeDocument_UnknownCategory_IsPsa4005AndChangesNothing()
    {
        using TestSession test = await TestSession.CreateAsync(Options());
        long version = await test.VersionAsync();

        JsonElement result = await test.CallAsync("sanitize_document", "{\"categories\":[\"everything\"]}");

        Assert.AreEqual("PSA4005", result.GetProperty("errors")[0].GetProperty("code").GetString());
        Assert.AreEqual(version, await test.VersionAsync());
    }

    [TestMethod]
    public async Task SanitizeDocument_PersonalData_IsNotShownAgain()
    {
        using TestSession test = await TestSession.CreateAsync(Options());
        await test.Session.UseAsync(
            test.Deck,
            open => open.Presentation.Slides[2].Shapes.Shapes.OfType<PowerSharp.Shapes.AutoShape>().First().TextBody!.Paragraphs[0].AppendRun(" jane@example.com"),
            CancellationToken.None);

        JsonElement result = await test.CallAsync("sanitize_document", "{\"categories\":[\"piiRedaction\"]}");

        Assert.AreEqual("applied", result.GetProperty("status").GetString(), result.ToString());
        Assert.DoesNotContain("jane@example.com", result.ToString());
    }

    [TestMethod]
    public async Task DestructiveTools_Refused_ChangeNothingAndMakeNoDeck()
    {
        var refuse = new Refuse();
        using TestSession test = await TestSession.CreateAsync(Options(refuse));
        long version = await test.VersionAsync();
        string one = test.Deck.ToString();

        _ = await test.ErrorAsync("sanitize_document", "{\"categories\":[\"speakerNotes\"]}", ToolError.ApprovalRefused);
        _ = await test.ErrorAsync("merge_decks", $$"""{"base":"{{one}}","ours":"{{one}}","theirs":"{{one}}"}""", ToolError.ApprovalRefused);

        Assert.AreEqual(2, refuse.Asked);
        Assert.HasCount(1, test.Session.GetDecks());
        Assert.AreEqual(version, await test.VersionAsync());
    }

    [TestMethod]
    public async Task NewDeckTools_EveryChangeNeedsApproval_AreAsked()
    {
        var refuse = new Refuse();
        using TestSession test = await TestSession.CreateAsync(Options(refuse, ApprovalScope.EveryChange));

        _ = await test.ErrorAsync("bind_template", "{\"data\":{},\"asNewDeck\":true}", ToolError.ApprovalRefused);
        _ = await test.ErrorAsync("pseudo_localize", "{}", ToolError.ApprovalRefused);
        _ = await test.ErrorAsync("import_markdown", "{\"markdown\":\"# A\"}", ToolError.ApprovalRefused);
        _ = await test.ErrorAsync("import_deck_as_code", "{\"document\":{}}", ToolError.ApprovalRefused);

        Assert.AreEqual(4, refuse.Asked);
        Assert.HasCount(1, test.Session.GetDecks());
    }

    private static string SnakeCase(string name)
    {
        return name switch
        {
            "checkBrandKit" => "check_brand_kit",
            "scanSecurity" => "scan_security",
            _ => JsonNamingPolicy.SnakeCaseLower.ConvertName(name),
        };
    }

    private sealed class Refuse : IApprovalHandler
    {
        public int Asked { get; private set; }

        public ValueTask<ApprovalDecision> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken)
        {
            Asked++;
            return ValueTask.FromResult(ApprovalDecision.Refuse());
        }
    }
}
