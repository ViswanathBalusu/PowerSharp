// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using PowerSharp.Agents.Tests.State;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Runs;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-074")]
[Requirement("FR-AGT-051")]
public sealed class StateBeforeResultTests
{
    [TestMethod]
    public async Task Result_NamesNoVersionThatTheStateDoesNotHave()
    {
        await using RunTest test = await RunTest.CreateAsync(
            new ChatScript()
                .Turn(turn => turn.RespondWithFunctionCalls(
                    RunTest.Apply("a", RunTest.SetTitle("slide:256", "A")),
                    RunTest.Call("b", "describe_presentation"),
                    RunTest.Apply("c", RunTest.SetTitle("slide:257", "C"))))
                .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Call("d", "undo")))
                .Respond("Done."));
        List<AgentEvent> events = await test.RunAsync();
        RunTest.AssertCompleted(events);

        byte[] state = [];
        int results = 0;
        foreach (AgentEvent item in events)
        {
            switch (item)
            {
                case StateSnapshot snapshot:
                    state = Encoding.UTF8.GetBytes(snapshot.State.ToJson());
                    break;
                case StateDelta delta:
                    state = JsonPatch.Apply(state, delta.Patch.Utf8Json);
                    break;
                case ToolCallResult result:
                    Assert.IsFalse(result.IsError, result.Result);
                    using (var json = JsonDocument.Parse(result.Result))
                    using (var document = JsonDocument.Parse(state))
                    {
                        long version = json.RootElement.TryGetProperty("versionAfter", out JsonElement after) ? after.GetInt64() : json.RootElement.GetProperty("version").GetInt64();
                        Assert.AreEqual(version, document.RootElement.GetProperty("workspace").GetProperty("version").GetInt64());
                        results++;
                    }

                    break;
                default:
                    break;
            }
        }

        Assert.AreEqual(4, results);
        Assert.AreEqual((await test.StateAsync()).ToJson(), Encoding.UTF8.GetString(state), "The events of the run lead to the state of the workspace.");
    }

    [TestMethod]
    public async Task Change_OfARun_HasItsOriginForEverybody()
    {
        await using RunTest test = await RunTest.CreateAsync(
            new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", RunTest.SetTitle("slide:256", "New")))).Respond("Done."));
        await using IAsyncEnumerator<WorkspaceEvent> watcher = test.Host.WatchAsync(TestHost.Ann, test.Workspace).GetAsyncEnumerator();
        _ = await watcher.NextAsync<WorkspaceReset>();
        List<AgentEvent> events = await test.RunAsync(channel: ChangeChannel.AgUi);
        RunTest.AssertCompleted(events);

        DeckChange? change = null;
        while (change is null)
        {
            change = (await watcher.NextAsync<WorkspaceUpdate>()).Change;
        }

        Assert.AreEqual(new ChangeOrigin(ChangeOriginKind.Agent, ChangeChannel.AgUi, events[0].RunId, TestHost.Ann), change.Origin);
        CollectionAssert.AreEqual((long[])[change.VersionAfter], (await test.StateAsync()).Run!.Versions.ToArray());
    }
}
