// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Threads;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-024")]
[Requirement("FR-AGT-505")]
public sealed class ThreadCatalogTests
{
    [TestMethod]
    [DataRow("")]
    [DataRow("a b")]
    [DataRow("a/b")]
    [DataRow("a\\b")]
    [DataRow("\u00e4")]
    [DataRow("a\0")]
    public async Task CreateAsync_IdWithOtherCharacters_IsRefused(string id)
    {
        await using var host = new AgentHost(TestHost.Options());
        string workspace = (await host.Workspaces.CreateAsync(TestHost.Ann)).Id;

        Assert.AreEqual("/threadId", (await TestHost.FailsAsync("PSA4110", async () => await host.Threads.CreateAsync(TestHost.Ann, workspace, id))).RequestPointer);
        _ = await TestHost.FailsAsync("PSA4110", async () => await host.Threads.CreateAsync(TestHost.Ann, workspace, new string('x', 129)));
        _ = await TestHost.FailsAsync("PSA4101", async () => await host.Threads.GetAsync(TestHost.Ann, workspace, id));
        Assert.IsEmpty(await host.Threads.ListAsync(TestHost.Ann, workspace));
        Assert.AreEqual("..", (await host.Threads.CreateAsync(TestHost.Ann, workspace, "..")).Id);
        Assert.HasCount(128, (await host.Threads.CreateAsync(TestHost.Ann, workspace, new string('x', 128))).Id);
    }

    [TestMethod]
    public async Task CreateAsync_SameIdUnderTwoPrincipals_AreTwoThreads()
    {
        await using var host = new AgentHost(TestHost.Options());
        string ann = (await host.Workspaces.CreateAsync(TestHost.Ann)).Id;
        string other = (await host.Workspaces.CreateAsync(TestHost.Ann)).Id;
        string bob = (await host.Workspaces.CreateAsync(TestHost.Bob)).Id;
        _ = await host.Threads.CreateAsync(TestHost.Ann, ann, "thread");
        _ = await host.Threads.CreateAsync(TestHost.Bob, bob, "thread");
        _ = await host.ThreadsOf().AppendAsync(TestHost.Ann, ann, "thread", (id, now) => [new UserMessage(id(), now, null, "Secret", [])], CancellationToken.None);

        Assert.HasCount(1, (await host.Threads.GetAsync(TestHost.Ann, ann, "thread")).Messages);
        Assert.IsEmpty((await host.Threads.GetAsync(TestHost.Bob, bob, "thread")).Messages);
        _ = await TestHost.FailsAsync("PSA4110", async () => await host.Threads.CreateAsync(TestHost.Ann, ann, "thread"));
        _ = await TestHost.FailsAsync("PSA4110", async () => await host.Threads.CreateAsync(TestHost.Ann, other, "thread"));
        _ = await TestHost.FailsAsync("PSA4101", async () => await host.Threads.GetAsync(TestHost.Ann, other, "thread"));
    }

    [TestMethod]
    public async Task DeleteAsync_ThreadOfAnotherOrNone_IsNotFound()
    {
        await using var host = new AgentHost(TestHost.Options());
        string workspace = (await host.Workspaces.CreateAsync(TestHost.Ann)).Id;
        string other = (await host.Workspaces.CreateAsync(TestHost.Ann)).Id;
        _ = await host.Threads.CreateAsync(TestHost.Ann, workspace, "thread");

        _ = await TestHost.FailsAsync("PSA4101", async () => await host.Threads.DeleteAsync(TestHost.Bob, workspace, "thread"));
        _ = await TestHost.FailsAsync("PSA4101", async () => await host.Threads.DeleteAsync(TestHost.Ann, other, "thread"));
        _ = await TestHost.FailsAsync("PSA4101", async () => await host.Threads.DeleteAsync(TestHost.Ann, workspace, "../thread"));
        Assert.HasCount(1, await host.Threads.ListAsync(TestHost.Ann, workspace));
        await host.Threads.DeleteAsync(TestHost.Ann, workspace, "thread");
        Assert.IsEmpty(await host.Threads.ListAsync(TestHost.Ann, workspace));
        _ = await TestHost.FailsAsync("PSA4101", async () => await host.Threads.DeleteAsync(TestHost.Ann, workspace, "thread"));
    }

    [TestMethod]
    public async Task CreateAsync_ConcurrentCallsWithOneId_MakeOneThread()
    {
        await using var host = new AgentHost(TestHost.Options());
        string[] workspaces = [(await host.Workspaces.CreateAsync(TestHost.Ann)).Id, (await host.Workspaces.CreateAsync(TestHost.Ann)).Id];
        int created = 0;

        await Parallel.ForAsync(0, 16, async (index, token) =>
        {
            try
            {
                _ = await host.Threads.CreateAsync(TestHost.Ann, workspaces[index % 2], "thread", token);
                _ = Interlocked.Increment(ref created);
            }
            catch (AgentHostException exception) when (exception.Code.ToString() == "PSA4110")
            {
            }
        });

        Assert.AreEqual(1, created);
    }

    [TestMethod]
    public async Task Bounds_Reached_FailAndDropNothing()
    {
        AgentHostOptions options = TestHost.Options() with { Limits = new AgentHostLimits { MaxThreadsPerWorkspace = 2, MaxMessagesPerThread = 3 } };
        await using var host = new AgentHost(options);
        string workspace = (await host.Workspaces.CreateAsync(TestHost.Ann)).Id;
        string first = (await host.Threads.CreateAsync(TestHost.Ann, workspace)).Id;
        _ = await host.Threads.CreateAsync(TestHost.Ann, workspace);
        _ = await host.ThreadsOf().AppendAsync(TestHost.Ann, workspace, first, (id, now) => [User(id(), now), User(id(), now)], CancellationToken.None);

        _ = await TestHost.FailsAsync("PSA4110", async () => await host.Threads.CreateAsync(TestHost.Ann, workspace));
        _ = await TestHost.FailsAsync(
            "PSA4110",
            async () => await host.ThreadsOf().AppendAsync(TestHost.Ann, workspace, first, (id, now) => [User(id(), now), User(id(), now)], CancellationToken.None));

        Assert.HasCount(2, await host.Threads.ListAsync(TestHost.Ann, workspace));
        Assert.HasCount(2, (await host.Threads.GetAsync(TestHost.Ann, workspace, first)).Messages);
        _ = await host.ThreadsOf().AppendAsync(TestHost.Ann, workspace, first, (id, now) => [User(id(), now)], CancellationToken.None);
    }

    [TestMethod]
    public async Task AppendAsync_EachKind_KeepsOrderAndIds()
    {
        var clock = new TestClock();
        await using var host = new AgentHost(TestHost.Options(clock));
        string workspace = (await host.Workspaces.CreateAsync(TestHost.Ann)).Id;
        ThreadInfo thread = await host.Threads.CreateAsync(TestHost.Ann, workspace);
        clock.Advance(TimeSpan.FromSeconds(3));

        AgentThread changed = await host.ThreadsOf().AppendAsync(
            TestHost.Ann,
            workspace,
            thread.Id,
            (id, now) =>
            [
                new UserMessage("client-1", now, "r", "Add a slide", ["u"]),
                new AssistantMessage(id(), now, "r", string.Empty, [new ThreadToolCall("call", "apply_operations", "{}")]),
                new ToolResultMessage(id(), now, "r", "call", "{}"),
                new InteractionMessage(id(), now, "r", "i", InteractionKind.Approval, "Delete?", InteractionStatus.Resolved, """{"approved":true}"""),
            ],
            CancellationToken.None);

        AgentThread read = await host.Threads.GetAsync(TestHost.Ann, workspace, thread.Id);
        CollectionAssert.AreEqual(changed.Messages.ToArray(), read.Messages.ToArray());
        CollectionAssert.AreEqual(
            (Type[])[typeof(UserMessage), typeof(AssistantMessage), typeof(ToolResultMessage), typeof(InteractionMessage)], read.Messages.Select(message => message.GetType()).ToArray());
        CollectionAssert.AllItemsAreUnique(read.Messages.Select(message => message.Id).ToArray());
        Assert.AreEqual(thread with { UpdatedAt = clock.GetUtcNow(), MessageCount = 4 }, read.Info);
        foreach (string id in (string[])["client-1", "a b", ""])
        {
            _ = await TestHost.FailsAsync(
                "PSA4110", async () => await host.ThreadsOf().AppendAsync(TestHost.Ann, workspace, thread.Id, (_, now) => [User(id, now)], CancellationToken.None));
        }
    }

    private static UserMessage User(string id, DateTimeOffset now)
    {
        return new UserMessage(id, now, null, "Text", []);
    }
}
