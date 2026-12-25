// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.Extensions.AI;
using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Runs;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-515")]
public sealed class RunUndoGuardTests
{
    [TestMethod]
    public async Task Undo_OwnBatches_TakesThemBack()
    {
        // Without questions: whether a person is asked about more than one batch is the matter of the policy.
        await using RunTest test = await RunTest.CreateAsync(new AgentTestHost(
            new ChatScript()
                .Turn(turn => turn.RespondWithFunctionCalls(
                    RunTest.Apply("a", RunTest.SetTitle("slide:256", "A")),
                    RunTest.Apply("b", RunTest.SetTitle("slide:257", "B")),
                    RunTest.Apply("c", RunTest.SetTitle("slide:257", "C")),
                    RunTest.Call("d", "undo"),
                    RunTest.Call("e", "undo", """{"steps":2}""")))
                .Respond("Done."),
            options => options with { Approval = new ApprovalPolicy { Mode = ApprovalMode.None } }));
        List<AgentEvent> events = await test.RunAsync();
        RunTest.AssertCompleted(events);
        Assert.IsFalse(events.OfType<ToolCallResult>().Any(item => item.IsError), string.Concat(events.OfType<ToolCallResult>().Select(item => item.Result)));
        CollectionAssert.AreEqual((string[])["One", "Two"], await test.TitlesAsync());
    }

    [TestMethod]
    [DataRow(1, false)]
    [DataRow(2, true)]
    public async Task Undo_ReachesBehindTheRun_IsRefusedAsAWhole(int steps, bool isRefused)
    {
        // The batch before belongs to an earlier run.
        await using RunTest test = await RunTest.CreateAsync(
            new ChatScript()
                .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", RunTest.SetTitle("slide:256", "Earlier"))))
                .Respond("Done.")
                .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("b", RunTest.SetTitle("slide:257", "Now")), RunTest.Call("c", "undo", "{\"steps\":" + (steps == 1 ? "1" : "2") + "}")))
                .Respond("Done."));
        RunTest.AssertCompleted(await test.RunAsync());
        List<AgentEvent> events = await test.RunAsync();
        RunTest.AssertCompleted(events);
        ToolCallResult result = events.OfType<ToolCallResult>().Last();
        Assert.AreEqual(isRefused, result.IsError);
        CollectionAssert.AreEqual((string[])["Earlier", isRefused ? "Now" : "Two"], await test.TitlesAsync());
        if (isRefused)
        {
            Assert.Contains("PSA3801", result.Result);
        }
    }

    [TestMethod]
    public async Task Undo_NothingOfItsOwn_IsRefused()
    {
        await using RunTest test = await RunTest.CreateAsync(
            new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(RunTest.Call("a", "describe_presentation"), RunTest.Call("b", "undo"))).Respond("Done."));
        await test.UserEditAsync("slide:256", "Of a person");
        List<AgentEvent> events = await test.RunAsync();
        RunTest.AssertCompleted(events);
        Assert.Contains("PSA3801", events.OfType<ToolCallResult>().Last().Result);
        Assert.AreEqual("Of a person", (await test.TitlesAsync())[0]);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Undo_AfterAPersonsEdit_IsRefusedAlsoWhenTheEditIsUndone(bool isTakenBack)
    {
        RunTest? test = null;
        await using RunTest owner = test = await RunTest.CreateAsync(
            new ChatScript()
                .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", RunTest.SetTitle("slide:256", "Of the agent"))))
                .Turn(turn => turn.Respond(_ =>
                {
                    test!.UserEditAsync("slide:257", "Of a person").GetAwaiter().GetResult();
                    if (isTakenBack)
                    {
                        UndoAsync(test).GetAwaiter().GetResult();
                    }

                    return new ChatResponse(new ChatMessage(ChatRole.Assistant, [RunTest.Call("b", "undo"), RunTest.Call("c", "describe_presentation"), RunTest.Call("d", "undo")]));
                }))
                .Respond("Done."));
        List<AgentEvent> events = await test.RunAsync();
        RunTest.AssertCompleted(events);
        ToolCallResult[] results = [.. events.OfType<ToolCallResult>()];
        Assert.Contains("PSA3801", results[1].Result);
        Assert.Contains("PSA3801", results[3].Result, "Reading the deck does not make the change of the person one of the run.");
        CollectionAssert.AreEqual((string[])["Of the agent", isTakenBack ? "Two" : "Of a person"], await test.TitlesAsync());

        static async Task UndoAsync(RunTest test)
        {
            using WorkspaceAccess access = await test.Host.Catalog().AcquireAsync(TestHost.Ann, test.Workspace, exclusive: true, CancellationToken.None);
            Assert.IsNotNull(await access.UndoAsync(OriginScope.User(ChangeChannel.Web), CancellationToken.None));
        }
    }
}
