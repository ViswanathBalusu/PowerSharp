// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.AgUi.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-207")]
public sealed class StateEventTests
{
    [TestMethod]
    public async Task Snapshot_IsSecondAndTheDeltasLeadToTheStateOfTheHost()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript()
            .Turn(turn => turn.RespondWithFunctionCalls(AgUiTest.Apply("a", AgUiTest.SetTitle("slide:256", "New"))))
            .Respond("Done."));
        AgUiStream stream = await test.StreamAsync(test.Input("Change it."));
        Assert.AreEqual("STATE_SNAPSHOT", stream.Types[1]);
        Assert.IsNotEmpty(stream.Of("STATE_DELTA"));
        AssertSame(JsonElement.Parse((await test.StateAsync()).ToJson()), stream.State!.Value);
        Assert.IsFalse(stream.State.Value.TryGetProperty("client", out _));
    }

    [TestMethod]
    public async Task Client_IsCheckedAndStaysInTheStateOfTheStream()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript()
            .Turn(turn => turn.RespondWithFunctionCalls(AgUiTest.Apply("a", AgUiTest.SetTitle("slide:257", "New"))))
            .Respond("Done."));
        JsonObject input = test.Input("Change it.");
        input["state"] = JsonNode.Parse("""{"workspace":{"version":99},"forged":true,"client":{"currentSlide":"slide:257","selection":["slide:257/shape:2"],"forged":1}}""");
        AgUiStream stream = await test.StreamAsync(input);
        JsonElement client = stream.State!.Value.GetProperty("client");
        Assert.AreEqual("slide:257", client.GetProperty("currentSlide").GetString());
        Assert.AreEqual("slide:257/shape:2", client.GetProperty("selection")[0].GetString());
        Assert.DoesNotContain("forged", stream.Text);
        Assert.AreNotEqual(99, stream.State.Value.GetProperty("workspace").GetProperty("version").GetInt32());
        AssertSame(JsonElement.Parse((await test.StateAsync()).ToJson()), Without(stream.State.Value, "client"));
    }

    [TestMethod]
    public async Task ChangeOfAPerson_DuringTheStream_IsADelta()
    {
        AgUiTest? test = null;
        ChatScript script = new ChatScript().Turn(turn => turn.Respond(_ =>
        {
            long version = test!.StateAsync().GetAwaiter().GetResult().Workspace.Version;
            ApplyRequest request = AgUiTest.Operations(AgUiTest.SetTitle("slide:256", "By a person"));
            UserEditResult edit = test.Host.ApplyUserEditAsync(new UserEdit(
                AgUiTest.Ann, test.Workspace, new(request.Operations, request.Options with { IfMatchVersion = version }), ChangeChannel.Web)).AsTask().GetAwaiter().GetResult();
            Assert.IsNull(edit.ErrorCode);
            return new Microsoft.Extensions.AI.ChatResponse(new Microsoft.Extensions.AI.ChatMessage(Microsoft.Extensions.AI.ChatRole.Assistant, "Hello."));
        }));
        await using (test = await AgUiTest.CreateAsync(script))
        {
            AgUiStream stream = await test.StreamAsync(test.Input("Hi"));
            Assert.IsEmpty(test.Kit.Failures, string.Join('\n', test.Kit.Failures));
            Assert.Contains("By a person", string.Concat(stream.Of("STATE_DELTA").Select(item => item.GetRawText())));
            Assert.AreEqual("By a person", stream.State!.Value.GetProperty("slides")[0].GetProperty("title").GetString());
        }
    }

    // The host counts on after the last event of a run, so its number and its times are not compared.
    private static void AssertSame(JsonElement expected, JsonElement actual)
    {
        Assert.IsTrue(JsonElement.DeepEquals(Without(expected, "seq"), Without(actual, "seq")), expected.GetRawText() + "\n" + actual.GetRawText());
    }

    private static JsonElement Without(JsonElement value, string name)
    {
        JsonObject copy = JsonNode.Parse(value.GetRawText())!.AsObject();
        _ = copy.Remove(name);
        return JsonElement.Parse(copy.ToJsonString());
    }
}
