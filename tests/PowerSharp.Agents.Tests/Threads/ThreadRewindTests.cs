// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.Extensions.AI;
using PowerSharp.Agents.TestKit;
using PowerSharp.Agents.Tests.Runs;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Threads;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-206")]
public sealed class ThreadRewindTests
{
    [TestMethod]
    public async Task Rewind_TakesMessagesFromTheModelAndNothingElse()
    {
        await using RunTest test = await RunTest.CreateAsync(new ChatScript()
            .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", RunTest.SetTitle("slide:256", "New"))))
            .Respond("First answer.")
            .Respond("Second answer."));
        RunTest.AssertCompleted(await test.RunAsync("First"));
        IReadOnlyList<ThreadMessage> before = await test.MessagesAsync();
        AgentThread thread = await test.Host.Threads.RewindAsync(TestHost.Ann, test.Workspace, test.Thread, new ThreadPosition(before[0].Id));
        CollectionAssert.AreEqual(before.Select(message => message.Id).ToArray(), thread.Messages.Select(message => message.Id).ToArray());
        Assert.IsFalse(thread.Messages[0].IsDetached);
        Assert.IsTrue(thread.Messages.Skip(1).All(message => message.IsDetached));
        Assert.AreEqual("New", (await test.TitlesAsync())[0], "The deck stays.");

        RunTest.AssertCompleted(await test.RunAsync("Second"));
        Assert.DoesNotContain("First answer.", string.Join('\n', test.Model.Requests[^1].Messages.Select(message => message.Text)));
        Assert.IsEmpty(test.Model.Requests[^1].Messages.SelectMany(message => message.Contents).OfType<FunctionCallContent>());
    }

    [TestMethod]
    public async Task Rewind_ToTheBeginning_AndToNowhere()
    {
        await using RunTest test = await RunTest.CreateAsync(new ChatScript().Respond("Answer."));
        RunTest.AssertCompleted(await test.RunAsync());
        AgentHostException exception = await Assert.ThrowsAsync<AgentHostException>(async () =>
            await test.Host.Threads.RewindAsync(TestHost.Ann, test.Workspace, test.Thread, new ThreadPosition("no-such-message")));
        Assert.AreEqual("PSA4110", exception.Code.ToString());
        Assert.IsTrue((await test.MessagesAsync()).All(message => !message.IsDetached));

        AgentThread thread = await test.Host.Threads.RewindAsync(TestHost.Ann, test.Workspace, test.Thread, ThreadPosition.Beginning);
        Assert.IsTrue(thread.Messages.All(message => message.IsDetached));
        exception = await Assert.ThrowsAsync<AgentHostException>(async () =>
            await test.Host.Threads.RewindAsync(TestHost.Ann, test.Workspace, test.Thread, new ThreadPosition(thread.Messages[0].Id)));
        Assert.AreEqual("PSA4110", exception.Code.ToString(), "What is detached is no place to go back to.");
    }

    [TestMethod]
    public async Task Rewind_WhileARunWaits_IsRefused()
    {
        await using RunTest test = await RunTest.CreateAsync(new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(
            RunTest.Call("a", "ask_user", """{"title":"Which?","options":[{"id":"a","label":"A"},{"id":"b","label":"B"}]}"""))));
        _ = await test.RunAsync();
        AgentHostException exception = await Assert.ThrowsAsync<AgentHostException>(async () =>
            await test.Host.Threads.RewindAsync(TestHost.Ann, test.Workspace, test.Thread, ThreadPosition.Beginning));
        Assert.AreEqual("PSA4103", exception.Code.ToString());
    }

    [TestMethod]
    [Requirement("FR-AGT-020")]
    public async Task Workspace_OfAThread_IsFoundByItsOwnerOnly()
    {
        await using RunTest test = await RunTest.CreateAsync(new ChatScript());
        Assert.AreEqual(test.Workspace, await test.Host.Threads.FindWorkspaceAsync(TestHost.Ann, test.Thread));
        Assert.IsNull(await test.Host.Threads.FindWorkspaceAsync(TestHost.Bob, test.Thread));
        Assert.IsNull(await test.Host.Threads.FindWorkspaceAsync(TestHost.Ann, "no-such-thread"));
        await test.Host.Workspaces.DeleteAsync(TestHost.Ann, test.Workspace);
        Assert.IsNull(await test.Host.Threads.FindWorkspaceAsync(TestHost.Ann, test.Thread));
    }
}
