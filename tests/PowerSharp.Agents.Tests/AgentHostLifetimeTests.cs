// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-AGT-001")]
[Requirement("NFR-AGT-009")]
public sealed class AgentHostLifetimeTests
{
    [TestMethod]
    public async Task Members_ManyCallsAtOnce_KeepEveryPrincipalsWorkApart()
    {
        AgentHostOptions options = TestHost.Options();
        await using var host = new AgentHost(options with { Session = options.Session with { MaxOpenDecks = 2 } });
        Principal[] principals = [.. Enumerable.Range(0, 4).Select(index => new Principal("subject-" + index))];

        await Parallel.ForEachAsync(principals, async (principal, token) =>
        {
            string own = principal.Id;
            string[] ids =
            [
                (await host.Workspaces.CreateAsync(principal, own, token)).Id,
                (await host.Workspaces.CreateAsync(principal, own, token)).Id,
                (await host.Workspaces.CreateAsync(principal, own, token)).Id,
            ];
            for (int i = 0; i < 6; i++)
            {
                await host.AddSlideAsync(principal, ids[i % 3], own);
                _ = await host.Threads.CreateAsync(principal, ids[i % 3], "thread-" + i, token);
                Assert.IsTrue((await host.Workspaces.ListAsync(principal, token)).All(info => info.Title == own));
            }

            foreach (string id in ids)
            {
                CollectionAssert.AreEqual((string[])[own, own], await host.TitlesAsync(principal, id));
                Assert.HasCount(2, await host.Threads.ListAsync(principal, id, token));
            }
        });
    }

    [TestMethod]
    public async Task DisposeAsync_WhileAWorkspaceIsUsed_WaitsAndSaves()
    {
        AgentHostOptions options = TestHost.Options();
        var host = new AgentHost(options);
        string id = (await host.Workspaces.CreateAsync(TestHost.Ann)).Id;
        WorkspaceAccess access = await host.Catalog().AcquireAsync(TestHost.Ann, id, exclusive: true, CancellationToken.None);
        Task<string[]> waiting = host.TitlesAsync(TestHost.Ann, id);

        Task disposal = host.DisposeAsync().AsTask();
        _ = await access.ApplyAsync(TestHost.AddSlide("Late"), OriginScope.User(ChangeChannel.Web), CancellationToken.None);
        Assert.IsFalse(disposal.IsCompleted);
        access.Dispose();
        await disposal;
        await host.DisposeAsync();

        CollectionAssert.AreEqual((string[])["Late"], await TestHost.TitlesAsync((await options.WorkspaceStore.OpenDeckAsync(TestHost.Ann, id, default))!));
        CollectionAssert.AreEqual((string[])["Late"], await waiting, "Who waited before the end still gets its turn.");
        _ = await Assert.ThrowsExactlyAsync<ObjectDisposedException>(async () => await host.Workspaces.CreateAsync(TestHost.Ann));
        _ = await Assert.ThrowsExactlyAsync<ObjectDisposedException>(async () => await host.Threads.ListAsync(TestHost.Ann, id));
        _ = await Assert.ThrowsExactlyAsync<ObjectDisposedException>(async () => await host.Workspaces.GetAsync(TestHost.Ann, id));
    }

    [TestMethod]
    public void PublicAsyncMembers_All_TakeACancellationTokenLast()
    {
        MethodInfo[] methods =
        [
            .. typeof(AgentHost).Assembly.GetExportedTypes()
                .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
                .Where(method => method.Name.EndsWith("Async", StringComparison.Ordinal) && method.Name != nameof(IAsyncDisposable.DisposeAsync)),
        ];

        Assert.IsGreaterThan(20, methods.Length);
        foreach (MethodInfo method in methods)
        {
            Assert.AreEqual(typeof(CancellationToken), method.GetParameters()[^1].ParameterType, method.DeclaringType + "." + method.Name);
        }
    }
}
