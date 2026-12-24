// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.AgUi.Tests;

/// <summary>The surfaces of the host as activities (T41.11.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-215")]
[Requirement("FR-AGT-303")]
[Requirement("FR-AGT-304")]
public sealed class A2uiActivityTests
{
    private const string Basic = """["https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json"]""";
    private const string Ask = """{"title":"About you","fields":[{"name":"team","label":"Team","type":"string","required":true},{"name":"size","label":"Size","type":"integer"},{"name":"tone","label":"Tone","type":"enum","values":["Formal","Friendly"]}]}""";

    [TestMethod]
    public async Task Question_ComesAsAnActivity_BeforeTheInterruptThatEverybodyGets()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(Delete());
        AgUiStream stream = await test.StreamAsync(Wants(test.Input("Delete it."), Basic));
        CollectionAssert.AreEqual((string[])["STATE_SNAPSHOT", "MESSAGES_SNAPSHOT", "ACTIVITY_SNAPSHOT", "RUN_FINISHED"], stream.Types[^4..]);
        JsonElement interrupt = Assert.ContainsSingle(stream.Interrupts);
        JsonElement activity = Assert.ContainsSingle(stream.Of("ACTIVITY_SNAPSHOT"));
        Assert.AreEqual("powersharp:a2ui", activity.GetProperty("activityType").GetString());
        Assert.IsTrue(activity.GetProperty("replace").GetBoolean());
        string id = interrupt.GetProperty("id").GetString()!;
        JsonElement content = activity.GetProperty("content");
        Assert.AreEqual(id, content.GetProperty("surfaceId").GetString());
        Assert.AreEqual(id, content.GetProperty("interactionId").GetString());
        Assert.AreEqual(id, content.GetProperty("messages")[0].GetProperty("createSurface").GetProperty("surfaceId").GetString());
        Assert.IsNotEmpty(content.GetProperty("text").GetString()!);
        Assert.IsFalse((await test.MessagesAsync()).Any(message => message.Id == activity.GetProperty("messageId").GetString()), "The message is a new one.");
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("[]")]
    [DataRow("true")]
    [DataRow("""["https://example.com/catalog.json"]""")]
    public async Task WhoDoesNotAskForTheCatalog_GetsNoActivity(string? catalogs)
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(Delete());
        AgUiStream stream = await test.StreamAsync(Wants(test.Input("Delete it."), catalogs));
        Assert.AreEqual("interrupt", stream.Outcome);
        Assert.IsEmpty(stream.Of("ACTIVITY_SNAPSHOT"));
    }

    [TestMethod]
    public async Task Resume_MadeOfAnAction_GoesOn()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(Delete().Respond("Done."));
        AgUiStream asked = await test.StreamAsync(Wants(test.Input("Delete it."), Basic));
        JsonElement surface = asked.Of("ACTIVITY_SNAPSHOT")[0].GetProperty("content").GetProperty("messages")[0].GetProperty("createSurface");

        // What a client does with a button: the bound answer of its context is the payload.
        JsonElement context = surface.GetProperty("components").EnumerateArray().Single(item => item.GetProperty("id").GetString() == "approveButton")
            .GetProperty("action").GetProperty("event").GetProperty("context");
        string path = context.GetProperty("response").GetProperty("@path").GetString()!;
        string payload = surface.GetProperty("dataModel").GetProperty(path[1..]).GetRawText();
        JsonObject resume = await test.ResumeAsync("client-run-2", AgUiTest.Answer(context.GetProperty("interactionId").GetString()!, payload));
        AgUiStream stream = await test.StreamAsync(resume);
        Assert.AreEqual("success", stream.Outcome);
        CollectionAssert.AreEqual((string[])["Two"], await test.TitlesAsync());
    }

    [TestMethod]
    public async Task Form_MayHaveItsValuesAsARendererHasThem_AndOnlyThen()
    {
        const string Values = """{"team":"Sales","size":"4","tone":["v1"]}""";
        await using AgUiTest test = await AgUiTest.CreateAsync(
            new ChatScript()
                .Turn(turn => turn.RespondWithFunctionCalls(AgUiTest.Call("call-1", "ask_user", Ask)))
                .Respond("Done."));
        AgUiStream asked = await test.StreamAsync(Wants(test.Input("Go."), Basic));
        string id = asked.Interrupts[0].GetProperty("id").GetString()!;
        (await test.StreamAsync(await test.ResumeAsync("r", AgUiTest.Answer(id, Values)))).AssertError("PSA4106");
        (await test.StreamAsync(Wants(await test.ResumeAsync("r", AgUiTest.Answer(id, """{"team":"Sales","size":"four"}""")), Basic))).AssertError("PSA4106");
        AgUiStream done = await test.StreamAsync(Wants(await test.ResumeAsync("r", AgUiTest.Answer(id, Values)), Basic));
        Assert.AreEqual("success", done.Outcome);
        string result = done.Of("TOOL_CALL_RESULT")[0].GetProperty("content").GetString()!;
        Assert.IsTrue(JsonElement.DeepEquals(JsonElement.Parse("""{"team":"Sales","size":4,"tone":"Friendly"}"""), JsonElement.Parse(result).GetProperty("answers")), result);
    }

    [TestMethod]
    public async Task Reports_ComeWithWhatTheyReport()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(
            new ChatScript()
                .Turn(turn => turn.RespondWithFunctionCalls(AgUiTest.Call("call-1", "build_from_outline", """{"outline":{"slides":[{"kind":"title","title":"Plan"},{"kind":"bullets","title":""}]}}""")))
                .Turn(turn => turn.RespondWithFunctionCalls(AgUiTest.Call("call-2", "export_presentation", """{"format":"pdf","output":{"target":"plan.pdf"}}""")))
                .Respond("Done."),
            options => options with { Approval = options.Approval with { Mode = ApprovalMode.None, ReviewOutline = false } });
        AgUiStream stream = await test.StreamAsync(Wants(test.Input("Build it."), Basic));
        Assert.AreEqual("success", stream.Outcome, stream.Text);
        JsonElement[] reports = [.. stream.Of("ACTIVITY_SNAPSHOT").Select(item => item.GetProperty("content"))];
        Assert.IsTrue(reports.All(report => report.GetProperty("interactionId").ValueKind == JsonValueKind.Null));
        Assert.IsTrue(reports.All(report => !report.GetProperty("messages").GetRawText().Contains("\"Button\"", StringComparison.Ordinal)));
        string[] texts = [.. reports.Select(report => report.GetProperty("text").GetString()!)];
        Assert.StartsWith("Outline of the deck", texts[0]);
        Assert.Contains("Slide 1: Plan (title)", texts[0]);
        Assert.StartsWith("A file is ready", texts[1]);
        int findings = (await test.StateAsync()).Lint.Counts is { } counts ? counts.Error + counts.Warning + counts.Info : 0;
        Assert.HasCount(findings > 0 ? 3 : 2, texts);
        CollectionAssert.AllItemsAreUnique(stream.Of("ACTIVITY_SNAPSHOT").Select(item => item.GetProperty("messageId").GetString()).ToArray());
    }

    private static ChatScript Delete()
    {
        return new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(AgUiTest.Apply("call-1", """{"op":"deleteSlide","slides":["slide:256"]}""")));
    }

    private static JsonObject Wants(JsonObject input, string? catalogs)
    {
        if (catalogs is not null)
        {
            input["forwardedProps"]!["powersharp"]!["a2ui"] = JsonNode.Parse(catalogs);
        }

        return input;
    }
}
