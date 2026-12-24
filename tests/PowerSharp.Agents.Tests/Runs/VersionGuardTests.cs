// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.Extensions.AI;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Runs;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-096")]
[Requirement("FR-AGT-101")]
public sealed class VersionGuardTests
{
    [TestMethod]
    [DataRow("")]
    [DataRow("\"ifMatchVersion\":999999,")]
    public async Task Write_AfterAPersonChangedTheDeck_IsRejectedUntilTheModelReadsAgain(string member)
    {
        RunTest? test = null;
        await using RunTest owner = test = await RunTest.CreateAsync(
            new ChatScript()
                .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Call("a", "describe_presentation")))
                .Turn(turn => turn.Respond(_ => Edit(test!, "Of a person", Write("b", member))))
                .Turn(turn => turn.Expect(request => Assert.Contains("PSA3801", RunTest.ResultOf(request, "b"))).RespondWithFunctionCalls(RunTest.Apply("c", RunTest.SetTitle("slide:256", "Of the agent"))))
                .Turn(turn => turn
                    .Expect(request => Assert.Contains("PSA3801", RunTest.ResultOf(request, "c"), "That an error named the version does not mean that the model has seen the deck."))
                    .RespondWithFunctionCalls(RunTest.Call("d", "describe_presentation")))
                .Turn(turn => turn
                    .Expect(request => Assert.Contains("Of a person", RunTest.ResultOf(request, "d")))
                    .RespondWithFunctionCalls(RunTest.Apply("e", RunTest.SetTitle("slide:256", "Of the agent")), RunTest.Apply("f", RunTest.SetTitle("slide:257", "Next"))))
                .Respond("Done."));
        List<AgentEvent> events = await test.RunAsync();

        RunTest.AssertCompleted(events);
        test.Model.VerifyAllConsumed();
        CollectionAssert.AreEqual((string[])["Of the agent", "Next"], await test.TitlesAsync());
        CollectionAssert.AreEqual(
            (bool[])[false, true, true, false, false, false], events.OfType<ToolCallResult>().Select(item => item.IsError).ToArray());
        Assert.HasCount(2, (await test.StateAsync()).Run!.Versions, "The change of the person is not one of the run.");
    }

    [TestMethod]
    public async Task Write_WithoutARead_UsesTheVersionOfTheContext()
    {
        RunTest? test = null;
        await using RunTest owner = test = await RunTest.CreateAsync(
            new ChatScript()
                .Turn(turn => turn.Respond(_ => Edit(test!, "Of a person", RunTest.Apply("a", RunTest.SetTitle("slide:256", "Of the agent")))))
                .Respond("Done."));
        List<AgentEvent> events = await test.RunAsync();
        RunTest.AssertCompleted(events);
        Assert.Contains("PSA3801", events.OfType<ToolCallResult>().Single().Result);
        Assert.AreEqual("Of a person", (await test.TitlesAsync())[0]);
    }

    [TestMethod]
    public async Task DryRun_DoesNotCountAsSeen()
    {
        RunTest? test = null;
        await using RunTest owner = test = await RunTest.CreateAsync(
            new ChatScript()
                .Turn(turn => turn.RespondWithFunctionCalls(
                    RunTest.Call("a", "apply_operations", "{\"dryRun\":true,\"ops\":[" + RunTest.SetTitle("slide:256", "Try") + "]}"),
                    RunTest.Apply("b", RunTest.SetTitle("slide:256", "Real"))))
                .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Call("c", "undo", """{"dryRun":true}"""), RunTest.Apply("d", RunTest.SetTitle("slide:257", "Real"))))
                .Respond("Done."));
        List<AgentEvent> events = await test.RunAsync();
        RunTest.AssertCompleted(events);
        Assert.IsFalse(events.OfType<ToolCallResult>().Any(item => item.IsError), string.Concat(events.OfType<ToolCallResult>().Select(item => item.Result)));
        CollectionAssert.AreEqual((string[])["Real", "Real"], await test.TitlesAsync());
    }

    [TestMethod]
    public void Save_ThatChangesTheVersion_KeepsWhatTheModelSaw()
    {
        var observed = new ObservedVersion();
        observed.Observe(5);
        observed.OnSaved(5, 6);
        Assert.AreEqual(6L, observed.Value);
        observed.OnSaved(7, 8);
        Assert.AreEqual(6L, observed.Value, "The deck had a change before the save that the model has not seen.");
        observed.Observe(4);
        Assert.AreEqual(6L, observed.Value);
    }

    private static ChatResponse Edit(RunTest test, string title, FunctionCallContent call)
    {
        // The person is quicker than the model.
        test.UserEditAsync("slide:256", title).GetAwaiter().GetResult();
        return new ChatResponse(new ChatMessage(ChatRole.Assistant, [call]));
    }

    private static FunctionCallContent Write(string id, string member)
    {
        return RunTest.Call(id, "apply_operations", "{" + member + "\"ops\":[" + RunTest.SetTitle("slide:256", "Of the agent") + "]}");
    }
}
