// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Agents.TestKit;
using PowerSharp.Agents.Tests.Runs;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Surfaces;

/// <summary>What a renderer sends becomes an answer like every other one, or nothing (T41.11.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-303")]
[Requirement("FR-AGT-142")]
[Requirement("TR-AGT-007")]
public sealed class SurfaceActionConverterTests
{
    [TestMethod]
    [DataRow("approval", "approveButton", """{"approved":true}""")]
    [DataRow("approval", "declineButton", """{"approved":false,"comment":"Keep it"}""")]
    [DataRow("outlineReview", "approveButton", """{"approved":true}""")]
    [DataRow("choice", "choicesButton", """{"choice":"b"}""")]
    [DataRow("choice", "cancelButton", null)]
    [DataRow("input", "cancelButton", null)]
    public void Button_GivesTheAnswerOfTheSchema(string kind, string button, string? expected)
    {
        Interaction question = SurfaceSamples.Question(kind);
        Dictionary<string, JsonNode?>? values = kind is "approval" ? new() { ["comment"] = "Keep it" } : null;
        JsonObject action = SurfaceSamples.Press(A2uiSurface.OfInteraction(question), button, values, item: 1);
        InteractionResponse response = Convert(action, question);
        Assert.AreEqual(question.Id, response.InteractionId);
        Assert.AreEqual(expected is null ? InteractionStatus.Cancelled : InteractionStatus.Resolved, response.Status);
        Assert.AreEqual(expected, response.Payload?.GetRawText());
        AssertFits(question, response);
    }

    [TestMethod]
    public void Form_GivesNumbersAndValues()
    {
        Interaction question = SurfaceSamples.Question("input");
        var values = new Dictionary<string, JsonNode?>
        {
            ["field0"] = "Sales",
            ["field1"] = " 12 ",
            ["field2"] = "1.50",
            ["field3"] = true,
            ["field4"] = new JsonArray("v1"),
            ["field5"] = string.Empty,
        };
        InteractionResponse response = Convert(SurfaceSamples.Press(A2uiSurface.OfInteraction(question), "sendButton", values), question);
        AssertFits(question, response);
        Assert.IsTrue(JsonElement.DeepEquals(JsonElement.Parse("""{"team":"Sales","size":12,"budget":1.50,"isPublic":true,"tone":"Friendly"}"""), response.Payload!.Value), response.Payload.Value.GetRawText());
    }

    [TestMethod]
    [DataRow("field1", "twelve")]
    [DataRow("field1", "1.5")]
    [DataRow("field2", "1,5")]
    [DataRow("field2", "NaN")]
    [DataRow("field4", "v9")]
    [DataRow("field4", "Formal")]
    public void Form_WithWhatDoesNotFit_IsLeftForTheHostToRefuse(string input, string value)
    {
        Interaction question = SurfaceSamples.Question("input");
        var values = new Dictionary<string, JsonNode?> { ["field0"] = "Sales", ["field4"] = new JsonArray("v0") };
        values[input] = input == "field4" ? new JsonArray(value) : value;
        InteractionResponse response = Convert(SurfaceSamples.Press(A2uiSurface.OfInteraction(question), "sendButton", values), question);
        Assert.IsFalse(JsonSchemaValidator.Create(question.ResponseSchema).Validate(response.Payload!.Value).IsValid, response.Payload.Value.GetRawText());
    }

    [TestMethod]
    public void Form_ThatNobodyFilledIn_HasNoAnswer()
    {
        Interaction question = SurfaceSamples.Question("input");
        InteractionResponse response = Convert(SurfaceSamples.Press(A2uiSurface.OfInteraction(question), "sendButton"), question);
        Assert.AreEqual("""{"isPublic":false}""", response.Payload!.Value.GetRawText());
        Assert.IsFalse(JsonSchemaValidator.Create(question.ResponseSchema).Validate(response.Payload.Value).IsValid);
    }

    [TestMethod]
    [DataRow("version", "\"0.9\"")]
    [DataRow("extra", "1")]
    [DataRow("action", "[]")]
    [DataRow("action/name", "\"powersharp.approveAll\"")]
    [DataRow("action/name", "\"POWERSHARP.RESOLVE\"")]
    [DataRow("action/name", "7")]
    [DataRow("action/surfaceId", "\"int_other\"")]
    [DataRow("action/sourceComponentId", null)]
    [DataRow("action/timestamp", "\"yesterday\"")]
    [DataRow("action/principal", "\"somebody\"")]
    [DataRow("action/context", "null")]
    [DataRow("action/context/interactionId", null)]
    [DataRow("action/context/interactionId", "\"int_other\"")]
    [DataRow("action/context/response", null)]
    [DataRow("action/context/editedArgs", "{}")]
    [DataRow("action/context/approved", "true")]
    public void MalformedOrForgedAction_IsRefused(string member, string? value)
    {
        Interaction question = SurfaceSamples.Question("approval");
        JsonObject message = SurfaceSamples.Press(A2uiSurface.OfInteraction(question), "approveButton");
        string[] path = member.Split('/');
        JsonObject owner = path[..^1].Aggregate(message, (node, name) => node[name]!.AsObject());
        _ = owner.Remove(path[^1]);
        if (value is not null)
        {
            owner[path[^1]] = JsonNode.Parse(value);
        }

        AssertCode("PSA4106", () => Convert(message, question));
    }

    [TestMethod]
    public void CancelWithAnAnswer_AndUnknownQuestions_AreRefused()
    {
        Interaction question = SurfaceSamples.Question("choice");
        JsonObject message = SurfaceSamples.Press(A2uiSurface.OfInteraction(question), "cancelButton");
        AssertCode("PSA4104", () => A2uiSurface.ReadAction(SurfaceSamples.ToElement(message), []));
        AssertCode("PSA4104", () => Convert(message, question with { Id = "int_other" }));
        message["action"]!["context"]!["response"] = new JsonObject { ["choice"] = "a" };
        AssertCode("PSA4106", () => Convert(message, question));
        AssertCode("PSA4106", () => A2uiSurface.ReadAction(JsonElement.Parse("[]"), [question]));
        AssertCode("PSA4106", () => A2uiSurface.ReadAction(
            JsonElement.Parse("""{"version":"1.0","action":{"name":"powersharp.cancel","name":"powersharp.resolve","surfaceId":"int_0123456789"}}"""), [question]));
    }

    [TestMethod]
    public async Task Answer_IsCheckedByTheHostLikeEveryOther()
    {
        await using RunTest test = await RunTest.CreateAsync(
            new ChatScript()
                .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", """{"op":"deleteSlide","slides":["slide:256"]}""")))
                .Respond("Done."));
        List<AgentEvent> events = await test.RunAsync();
        Interaction question = ((RunFinished)events[^1]).Interactions.Single();
        JsonObject message = SurfaceSamples.Press(A2uiSurface.OfInteraction(question), "approveButton");

        // Another shape of the answer is refused, and so is another person, and the question stays.
        JsonObject forged = message.DeepClone().AsObject();
        forged["action"]!["context"]!["response"] = new JsonObject { ["approved"] = true, ["editedArgs"] = new JsonObject() };
        await AssertCodeAsync("PSA4106", () => ResumeAsync(test, TestHost.Ann, Convert(forged, question)));
        _ = await Assert.ThrowsExactlyAsync<AgentHostException>(() => ResumeAsync(test, TestHost.Bob, Convert(message, question)));
        CollectionAssert.AreEqual((string[])["One", "Two"], await test.TitlesAsync());

        await ResumeAsync(test, TestHost.Ann, Convert(message, question));
        CollectionAssert.AreEqual((string[])["Two"], await test.TitlesAsync());

        // Once answered, the action is worth nothing: the question is not open any more, for the converter or for the host.
        Assert.IsEmpty(test.Host.GetRuns(TestHost.Ann).SelectMany(run => run.Interactions));
        JsonObject changed = message.DeepClone().AsObject();
        changed["action"]!["context"]!["response"] = new JsonObject { ["approved"] = false };
        await AssertCodeAsync("PSA4104", () => ResumeAsync(test, TestHost.Ann, Convert(changed, question)));
    }

    [TestMethod]
    public async Task Answer_AfterItsTime_IsRefused()
    {
        await using RunTest test = await RunTest.CreateAsync(
            new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", """{"op":"deleteSlide","slides":["slide:256"]}"""))));
        List<AgentEvent> events = await test.RunAsync();
        Interaction question = ((RunFinished)events[^1]).Interactions.Single();
        InteractionResponse answer = Convert(SurfaceSamples.Press(A2uiSurface.OfInteraction(question), "approveButton"), question);
        test.Kit.Clock.Advance(question.ExpiresAt - test.Kit.Clock.GetUtcNow() + TimeSpan.FromSeconds(1));
        AgentHostException refused = await Assert.ThrowsExactlyAsync<AgentHostException>(() => ResumeAsync(test, TestHost.Ann, answer));
        Assert.Contains(refused.Code.ToString(), (string[])["PSA4104", "PSA4105"]);
        CollectionAssert.AreEqual((string[])["One", "Two"], await test.TitlesAsync());
    }

    private static InteractionResponse Convert(JsonObject message, Interaction question)
    {
        return A2uiSurface.ReadAction(SurfaceSamples.ToElement(message), [question]);
    }

    private static async Task ResumeAsync(RunTest test, Principal principal, InteractionResponse response)
    {
        string run = test.Host.GetRuns(TestHost.Ann).Single().Id;
        await foreach (AgentEvent item in test.Host.ResumeRunAsync(new ResumeRequest(principal, run, [response])))
        {
            Assert.IsNotInstanceOfType<RunFailed>(item);
        }
    }

    private static void AssertFits(Interaction question, InteractionResponse response)
    {
        if (response.Payload is { } payload)
        {
            Assert.IsTrue(JsonSchemaValidator.Create(question.ResponseSchema).Validate(payload).IsValid, payload.GetRawText());
        }
    }

    private static void AssertCode(string code, Action action)
    {
        Assert.AreEqual(code, Assert.ThrowsExactly<AgentHostException>(action).Code.ToString());
    }

    private static async Task AssertCodeAsync(string code, Func<Task> action)
    {
        Assert.AreEqual(code, (await Assert.ThrowsExactlyAsync<AgentHostException>(action)).Code.ToString());
    }
}
