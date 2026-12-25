// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.Ai;
using PowerSharp.Ai.TestKit;
using PowerSharp.Ai.Tests;
using PowerSharp.Ai.Tests.Features;
using PowerSharp.Mcp.Client;
using PowerSharp.Mcp.Hosting;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Server;

/// <summary>The model-powered features as tools of the server, on a fake model (FR-AIS-113, T39.04.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-113")]
public sealed class FeatureToolTests
{
    private const string Canary = "sk-canary-0f1e2d3c";
    private const string Elicits = """{"elicitation":{"form":{}}}""";
    private const string Tasks = """{"extensions":{"io.modelcontextprotocol/tasks":{}}}""";
    private const string Both = """{"elicitation":{"form":{}},"extensions":{"io.modelcontextprotocol/tasks":{}}}""";
    private const string Yes = """{"action":"accept","content":{"approve":true}}""";
    private const string No = """{"action":"decline"}""";

    private const string Outline = """
        {"title":"Plan","slides":[
          {"kind":"title","title":"Plan for the shop","subtitle":"Board"},
          {"kind":"bullets","title":"Two goals for spring","bullets":[{"text":"Open the second shop"},{"text":"Train four people"}]}]}
        """;

    private const string NoFixes = """{"fixes":[],"operations":[]}""";
    private const string Prompt = """{"prompt":"A plan for the second shop"}""";

    private static readonly string[] s_names =
    [
        "generate_presentation", "generate_alt_text", "generate_notes", "translate_presentation", "summarize_presentation", "review_presentation", "ask_presentation",
    ];

    [TestMethod]
    public async Task ToolsList_HasTheFeaturesOnlyWithAModel()
    {
        await using var without = TestClient.Create();
        Assert.IsEmpty((await NamesAsync(without)).Intersect(s_names).ToArray());
        foreach (string name in s_names)
        {
            _ = await without.FailAsync(name, "{}", "PSA3903");
        }

        using ScriptedChatClient model = new ChatScript().CreateClient();
        await using TestClient with = Create(model);
        CollectionAssert.IsSubsetOf(s_names, await NamesAsync(with));

        await using TestClient blind = Create(model, options => options with { Model = options.Model! with { AcceptsImages = false } });
        Assert.DoesNotContain("generate_alt_text", await NamesAsync(blind));

        await using TestClient off = Create(model, static options => options with { Tools = new ToolsetOptions { IncludeFeatureTools = false } });
        Assert.IsEmpty((await NamesAsync(off)).Intersect(s_names).ToArray());

        await using TestClient fewer = Create(model, static options => options with { Tools = new ToolsetOptions { Exclude = ["ask_presentation"] } });
        CollectionAssert.AreEquivalent(s_names[..^1], (await NamesAsync(fewer)).Intersect(s_names).ToArray());
    }

    [TestMethod]
    public async Task Descriptions_AreShort_AndTheirExamplesFitTheSchemas()
    {
        using ScriptedChatClient model = new ChatScript().CreateClient();
        await using TestClient client = Create(model);
        foreach (JsonElement tool in (await client.RequestAsync("tools/list")).GetProperty("tools").EnumerateArray().Where(static tool => s_names.Contains(tool.GetProperty("name").GetString())))
        {
            string name = tool.GetProperty("name").GetString()!;
            string description = tool.GetProperty("description").GetString()!;
            Assert.IsLessThanOrEqualTo(400, description.Length, name);
            Schemas.AssertValid(tool.GetProperty("inputSchema"), JsonElement.Parse(description[(description.IndexOf("Example: ", StringComparison.Ordinal) + 9)..]), name);
            Assert.IsTrue(tool.GetProperty("annotations").GetProperty("openWorldHint").GetBoolean(), name);
        }
    }

    [TestMethod]
    public async Task Generate_GivesANewDeckThatWasReviewed()
    {
        using ScriptedChatClient model = new ChatScript().Respond(Outline).Respond(NoFixes).CreateClient();
        await using TestClient client = Create(model);

        JsonElement result = await UseAsync(client, "generate_presentation", """{"prompt":"A plan for the second shop","sources":[{"name":"report","text":"The lease ends in May."}]}""");

        Assert.AreEqual(2, result.GetProperty("slides").GetArrayLength());
        Assert.AreEqual("Two goals for spring", result.GetProperty("slides")[1].GetProperty("title").GetString());
        Assert.IsTrue(result.GetProperty("isComplete").GetBoolean());
        Assert.AreEqual(2, result.GetProperty("usage").GetProperty("calls").GetInt32());
        Assert.AreEqual(2, await SlidesAsync(client, result.GetProperty("deck").GetString()!));
        Assert.Contains("The lease ends in May.", TextOf(model.Requests[0]));
        model.VerifyAllConsumed();
    }

    [TestMethod]
    [Requirement("FR-AIS-161")]
    public async Task Generate_ShowsTheOutlineToThePerson_AndBuildsExactlyThatOne()
    {
        // There is no second outline in the script: the answer of the person goes on with the first one.
        using ScriptedChatClient model = new ChatScript().Respond(Outline).Respond(NoFixes).CreateClient();
        await using TestClient client = Create(model, capabilities: Elicits);

        JsonElement question = await client.CallAsync("generate_presentation", Prompt);
        string message = Message(question);
        Assert.Contains("A model wrote this text.", message);
        Assert.Contains("2. Two goals for spring (Open the second shop; Train four people)", message);
        Assert.AreEqual(1, model.Requests.Count);
        Assert.IsEmpty((await client.UseAsync("list_open_presentations")).GetProperty("decks").EnumerateArray().ToArray());

        JsonElement result = await RetryAsync(client, "generate_presentation", Prompt, question, Yes);

        Assert.AreEqual(2, result.GetProperty("structuredContent").GetProperty("slides").GetArrayLength(), result.ToString());
        model.VerifyAllConsumed();
    }

    [TestMethod]
    [Requirement("FR-AIS-161")]
    public async Task Generate_WhenThePersonSaysNo_BuildsNothing_AndTheAnswerCountsOnce()
    {
        using ScriptedChatClient model = new ChatScript().Respond(Outline).CreateClient();
        await using TestClient client = Create(model, capabilities: Elicits);

        JsonElement question = await client.CallAsync("generate_presentation", Prompt);
        JsonElement refused = await RetryAsync(client, "generate_presentation", Prompt, question, No);

        Assert.Contains("PSA3901", TestClient.TextOf(refused));
        Assert.IsEmpty((await client.UseAsync("list_open_presentations")).GetProperty("decks").EnumerateArray().ToArray());
        _ = await client.ErrorAsync("tools/call", Retry("generate_presentation", Prompt, question, Yes), -32602);
        model.VerifyAllConsumed();
    }

    [TestMethod]
    public async Task Generate_InAModelThatFails_SaysNothingOfTheReason()
    {
        using ScriptedChatClient model = new ChatScript().Turn(static turn => turn.Throw(new InvalidOperationException("https://model.invalid?key=" + Canary))).CreateClient();
        var reported = new List<string>();
        await using TestClient client = Create(
            model, options => options with { Tools = new ToolsetOptions { UnexpectedError = (exception, _) => reported.Add(exception.ToString()) } });

        JsonElement error = await client.FailAsync("generate_presentation", Prompt, "PSA3903");

        Assert.DoesNotContain(Canary, error.ToString());
        Assert.IsFalse(string.IsNullOrEmpty(error.GetProperty("correlationId").GetString()));
        Assert.Contains(Canary, string.Concat(reported));
    }

    [TestMethod]
    public async Task Notes_AreWrittenInOneStepThatUndoTakesBack()
    {
        using ScriptedChatClient model = new ChatScript().Respond("""{"notes":"Welcome everybody."}""").CreateClient();
        await using TestClient client = Create(model);
        string deck = await client.BuildAsync();

        JsonElement preview = await UseAsync(client, "generate_notes", """{"overwrite":false}""");

        Assert.AreEqual("applied", preview.GetProperty("status").GetString());
        Assert.AreEqual(1, preview.GetProperty("written").GetArrayLength());
        Assert.AreEqual(1, preview.GetProperty("skipped").GetArrayLength());
        Assert.Contains("Welcome everybody.", (await client.UseAsync("describe_slide", """{"slide":"slide#1","includeNotes":true}""")).ToString());
        _ = await client.UseAsync("undo", "{\"deck\":\"" + deck + "\"}");
        Assert.DoesNotContain("Welcome everybody.", (await client.UseAsync("describe_slide", """{"slide":"slide#1","includeNotes":true}""")).ToString());
        model.VerifyAllConsumed();
    }

    [TestMethod]
    [Requirement("FR-AIS-114")]
    public async Task Notes_OverThoseOfThePerson_AreAskedAbout_WithTheirText()
    {
        using ScriptedChatClient model = new ChatScript().Respond("""{"notes":"First new."}""").Respond("""{"notes":"Second new."}""").CreateClient();
        await using TestClient client = Create(model, capabilities: Elicits);
        _ = await client.BuildAsync();
        const string Arguments = """{"overwrite":true}""";

        JsonElement question = await client.CallAsync("generate_notes", Arguments);
        Assert.Contains("Second new.", Message(question));
        Assert.Contains("Speak slowly.", await NotesAsync(client));

        JsonElement result = await RetryAsync(client, "generate_notes", Arguments, question, Yes);

        Assert.AreEqual("applied", result.GetProperty("structuredContent").GetProperty("status").GetString(), result.ToString());
        Assert.Contains("Second new.", await NotesAsync(client));
        model.VerifyAllConsumed();
    }

    [TestMethod]
    [Requirement("FR-AIS-114")]
    public async Task Notes_AfterTheDeckChanged_AreNotWritten()
    {
        using ScriptedChatClient model = new ChatScript().Respond("""{"notes":"First new."}""").Respond("""{"notes":"Second new."}""").CreateClient();
        await using TestClient client = Create(model, capabilities: Elicits);
        _ = await client.BuildAsync();
        const string Arguments = """{"overwrite":true}""";

        JsonElement question = await client.CallAsync("generate_notes", Arguments);
        _ = await client.UseAsync("apply_operations", """{"ops":[{"op":"setNotes","slide":"slide#2","text":"Mine."}]}""");
        JsonElement result = await RetryAsync(client, "generate_notes", Arguments, question, Yes);

        Assert.Contains("PSA3801", TestClient.TextOf(result));
        Assert.Contains("Mine.", await NotesAsync(client));
    }

    [TestMethod]
    public async Task Notes_OnTrial_ChangeNothingAndAskNobody()
    {
        using ScriptedChatClient model = new ChatScript().Respond("""{"notes":"First new."}""").Respond("""{"notes":"Second new."}""").CreateClient();
        await using TestClient client = Create(model, capabilities: Elicits);
        _ = await client.BuildAsync();

        JsonElement result = await UseAsync(client, "generate_notes", """{"overwrite":true,"dryRun":true}""");

        Assert.AreEqual(2, result.GetProperty("written").GetArrayLength());
        Assert.Contains("Speak slowly.", await NotesAsync(client));
    }

    [TestMethod]
    public async Task AltText_IsWrittenForAPicture()
    {
        using ScriptedChatClient model = new ChatScript().Respond("""{"altText":"A bar chart that grows.","decorative":false,"confidence":0.9}""").CreateClient();
        await using TestClient client = Create(model);
        _ = await client.BuildAsync();
        _ = await client.UseAsync(
            "apply_operations",
            """{"ops":[{"op":"addChart","slide":"slide#1","type":"clusteredColumn","bounds":{"x":"1in","y":"1in","width":"4in","height":"3in"},"data":{"categories":["A","B"],"series":[{"name":"S","values":[1,2]}]}}]}""");

        JsonElement result = await UseAsync(client, "generate_alt_text");

        Assert.AreEqual(1, result.GetProperty("described").GetArrayLength(), result.ToString());
        Assert.Contains("A bar chart that grows.", (await client.UseAsync("describe_slide", """{"slide":"slide#1","detail":"full"}""")).ToString());
    }

    [TestMethod]
    public async Task Translate_MakesANewDeck_AndLeavesTheOriginal()
    {
        using ScriptedChatClient model = FakeModel.Translator(static text => "DE " + text);
        await using TestClient client = Create(model);
        string deck = await client.BuildAsync();

        JsonElement result = await UseAsync(client, "translate_presentation", "{\"deck\":\"" + deck + "\",\"language\":\"de-DE\"}");

        string translated = result.GetProperty("deck").GetString()!;
        Assert.AreNotEqual(deck, translated);
        Assert.IsTrue(result.GetProperty("isComplete").GetBoolean());
        Assert.Contains("DE Goals", (await client.UseAsync("describe_slide", "{\"deck\":\"" + translated + "\",\"slide\":\"slide#2\"}")).ToString());
        Assert.DoesNotContain("DE Goals", (await client.UseAsync("describe_slide", "{\"deck\":\"" + deck + "\",\"slide\":\"slide#2\"}")).ToString());
    }

    [TestMethod]
    [Requirement("FR-AIS-114")]
    public async Task Translate_InPlace_AsksFirst()
    {
        using ScriptedChatClient model = FakeModel.Translator(static text => "DE " + text);
        await using TestClient client = Create(model, capabilities: Elicits);
        _ = await client.BuildAsync();
        const string Arguments = """{"language":"de-DE","inPlace":true}""";

        JsonElement question = await client.CallAsync("translate_presentation", Arguments);
        Assert.Contains("de-DE", Message(question));
        JsonElement result = await RetryAsync(client, "translate_presentation", Arguments, question, Yes);

        Assert.AreEqual("applied", result.GetProperty("structuredContent").GetProperty("status").GetString(), result.ToString());
        Assert.Contains("DE Goals", (await client.UseAsync("describe_slide", """{"slide":"slide#2"}""")).ToString());
        model.VerifyAllConsumed();
    }

    [TestMethod]
    public async Task ReadingFeatures_AnswerWithRefs_AndChangeNothing()
    {
        using ScriptedChatClient model = new ChatScript()
            .Respond("""{"statements":[{"text":"The shop grows.","refs":["slide:257"]}]}""")
            .Respond("""{"findings":[]}""")
            .Respond("""{"found":true,"statements":[{"text":"In the North.","refs":["slide:257"]}]}""")
            .CreateClient();
        await using TestClient client = Create(model);
        string deck = await client.BuildAsync();
        long before = await VersionAsync(client);

        JsonElement summary = await UseAsync(client, "summarize_presentation");
        JsonElement review = await UseAsync(client, "review_presentation");
        JsonElement answer = await UseAsync(client, "ask_presentation", """{"question":"Where do we grow?"}""");

        Assert.AreEqual("The shop grows.", summary.GetProperty("statements")[0].GetProperty("text").GetString());
        Assert.AreEqual(JsonValueKind.Array, review.GetProperty("findings").ValueKind);
        Assert.IsTrue(answer.GetProperty("found").GetBoolean());
        Assert.AreEqual("slide:257", answer.GetProperty("statements")[0].GetProperty("refs")[0].GetString()!);
        Assert.AreEqual(deck, answer.GetProperty("deck").GetString());
        Assert.AreEqual(before, await VersionAsync(client));
        model.VerifyAllConsumed();
    }

    [TestMethod]
    [Requirement("FR-AIS-118")]
    public async Task LongTools_RunAsTasks_AndOnesThatWillAskDoNot()
    {
        using ScriptedChatClient model = new ChatScript().Respond(Outline).Respond(NoFixes).Respond(Outline).Respond(NoFixes).CreateClient();
        await using TestClient client = Create(model, capabilities: Tasks);
        JsonElement started = await client.CallAsync("generate_presentation", Prompt);
        Assert.AreEqual("task", started.GetProperty("resultType").GetString(), started.ToString());
        JsonElement done = await WaitAsync(client, started);
        Assert.AreEqual(2, done.GetProperty("result").GetProperty("structuredContent").GetProperty("slides").GetArrayLength(), done.ToString());

        // A task cannot ask. So the question comes first, and what is long after it is a task again.
        await using TestClient asking = Create(model, capabilities: Both);
        JsonElement question = await asking.CallAsync("generate_presentation", Prompt);
        Assert.AreEqual("input_required", question.GetProperty("resultType").GetString(), question.ToString());
        JsonElement later = await RetryAsync(asking, "generate_presentation", Prompt, question, Yes);
        Assert.AreEqual("task", later.GetProperty("resultType").GetString(), later.ToString());
        Assert.AreEqual("completed", (await WaitAsync(asking, later)).GetProperty("status").GetString());
        model.VerifyAllConsumed();
    }

    [TestMethod]
    public void EveryFeature_CanBeATask()
    {
        using ScriptedChatClient model = new ChatScript().CreateClient();
        var handler = new PowerSharp.Mcp.Server.ToolHandler(
            new ToolsetOptions(),
            new PowerSharp.Mcp.Sandbox.SandboxProvider([], null, false),
            new PowerSharp.Mcp.Sandbox.SessionLimits(TimeSpan.FromMinutes(1), TimeProvider.System),
            null,
            new RequestStateProtector(TimeProvider.System),
            new ProposalStore(TimeProvider.System),
            new ModelSource(new McpModelOptions { Client = model }, PowerSharp.Mcp.Server.FeatureTools.All));
        foreach (string name in s_names)
        {
            Assert.IsTrue(handler.RunsAsTask(name, new McpCaller("p", "2026-07-28"), new Dictionary<string, JsonElement>()), name);
        }
    }

    [TestMethod]
    [Requirement("FR-AIS-153")]
    public async Task Redactor_KeepsAnAddressFromTheModel_AndTheDeckHasIt()
    {
        using ScriptedChatClient model = new ChatScript().Respond("""{"found":false,"statements":[]}""").CreateClient();
        await using TestClient client = Create(model, static options => options with { Model = options.Model! with { Redactor = new PatternRedactor() } });
        _ = await client.BuildAsync();
        _ = await client.UseAsync("apply_operations", """{"ops":[{"op":"setNotes","slide":"slide#2","text":"Goals: ask canary@example.com."}]}""");

        _ = await UseAsync(client, "ask_presentation", """{"question":"What are the goals of canary@example.com?"}""");

        Assert.DoesNotContain("canary@example.com", TextOf(model.Requests.Single()));
        Assert.Contains("canary@example.com", await NotesAsync(client));
    }

    [TestMethod]
    public void Proposals_AreOfOnePrincipal_CountOnce_AndEnd()
    {
        var clock = new TestClock();
        var store = new ProposalStore(clock);
        object proposal = new();
        string id = store.Keep("a", proposal);

        Assert.IsNull(store.Take("b", id));
        Assert.AreSame(proposal, store.Take("a", id));
        Assert.IsNull(store.Take("a", id));

        string old = store.Keep("a", proposal);
        clock.Advance(RequestStateProtector.Lifetime);
        Assert.IsNull(store.Take("a", old));

        for (int i = 0; i < ProposalStore.MaxAll * 2; i++)
        {
            _ = store.Keep("p" + (i % 100), proposal);
        }

        Assert.AreEqual(ProposalStore.MaxAll, store.Count);
        string first = store.Keep("q", proposal);
        for (int i = 0; i < ProposalStore.MaxPerPrincipal; i++)
        {
            _ = store.Keep("q", proposal);
        }

        Assert.IsNull(store.Take("q", first));
    }

    private static TestClient Create(IChatClient model, Func<PowerSharpMcpServerOptions, PowerSharpMcpServerOptions>? change = null, string capabilities = "{}")
    {
        var options = new PowerSharpMcpServerOptions { Model = new McpModelOptions { Client = model } };
        return new TestClient(new PowerSharpMcpServer(change is null ? options : change(options))) { Capabilities = capabilities };
    }

    private static async Task<JsonElement> UseAsync(TestClient client, string tool, string arguments = "{}")
    {
        JsonElement result = await client.UseAsync(tool, arguments);
        JsonElement definition = (await client.RequestAsync("tools/list")).GetProperty("tools").EnumerateArray().Single(item => item.GetProperty("name").ValueEquals(tool));
        Schemas.AssertValid(definition.GetProperty("outputSchema"), result, tool);
        Assert.IsGreaterThan(0, result.GetProperty("usage").GetProperty("calls").GetInt32());
        return result;
    }

    private static async Task<string[]> NamesAsync(TestClient client)
    {
        return [.. (await client.RequestAsync("tools/list")).GetProperty("tools").EnumerateArray().Select(static tool => tool.GetProperty("name").GetString()!)];
    }

    private static async Task<int> SlidesAsync(TestClient client, string deck)
    {
        return (await client.UseAsync("describe_presentation", "{\"deck\":\"" + deck + "\"}")).GetProperty("deck").GetProperty("slides").GetArrayLength();
    }

    private static async Task<long> VersionAsync(TestClient client)
    {
        return (await client.UseAsync("list_open_presentations")).GetProperty("decks")[0].GetProperty("version").GetInt64();
    }

    private static async Task<string> NotesAsync(TestClient client)
    {
        return (await client.UseAsync("describe_slide", """{"slide":"slide#2","includeNotes":true}""")).ToString();
    }

    private static string Message(JsonElement question)
    {
        Assert.AreEqual("input_required", question.GetProperty("resultType").GetString(), question.ToString());
        return question.GetProperty("inputRequests").GetProperty("approval").GetProperty("params").GetProperty("message").GetString()!;
    }

    private static string Retry(string tool, string arguments, JsonElement question, string answer)
    {
        return "\"name\":\"" + tool + "\",\"arguments\":" + arguments + ",\"requestState\":" + question.GetProperty("requestState").GetRawText() + ",\"inputResponses\":{\"approval\":" + answer + "}";
    }

    private static Task<JsonElement> RetryAsync(TestClient client, string tool, string arguments, JsonElement question, string answer)
    {
        return client.RequestAsync("tools/call", Retry(tool, arguments, question, answer));
    }

    private static async Task<JsonElement> WaitAsync(TestClient client, JsonElement started)
    {
        string id = started.GetProperty("taskId").GetString()!;
        for (int i = 0; i < 600; i++)
        {
            JsonElement task = await client.RequestAsync("tasks/get", "\"taskId\":\"" + id + "\"");
            if (!task.GetProperty("status").ValueEquals("working"))
            {
                return task;
            }

            await Task.Delay(50);
        }

        throw new TimeoutException("The task did not end.");
    }

    private static string TextOf(RecordedChatRequest request)
    {
        return string.Join('\n', request.Messages.Select(static message => message.Text));
    }
}
