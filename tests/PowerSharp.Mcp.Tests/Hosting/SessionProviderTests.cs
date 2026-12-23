// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Ai;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Hosting;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-108")]
public sealed class SessionProviderTests
{
    [TestMethod]
    public async Task Provider_OfTheHost_ServesADeckThatWasOpenedOutsideMcp()
    {
        using var session = new PresentationSession();
        DeckHandle deck = await TestClient.BuildAsync(session);
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions { Sessions = new Provider(session) });

        JsonElement listed = (await client.UseAsync("list_open_presentations")).GetProperty("decks");
        Assert.AreEqual(deck.ToString(), listed[0].GetProperty("deck").GetString());
        string uri = "powersharp://decks/" + deck + "/view";
        JsonElement resources = (await client.RequestAsync("resources/list")).GetProperty("resources");
        Assert.IsTrue(resources.EnumerateArray().Any(item => item.GetProperty("uri").ValueEquals(uri)));

        // A change through MCP is one of the session of the host.
        var commits = new List<SessionCommit>();
        using (session.Subscribe(commits.Add))
        {
            _ = await client.UseAsync("apply_operations", """{"ops":[{"op":"deleteSlide","slides":["slide#2"]}]}""");
        }

        Assert.HasCount(1, commits);
        Assert.AreEqual(1, await session.ReadAsync(deck, static presentation => presentation.Slides.Count));

        // And a change of the host is reported through MCP.
        _ = await client.SendAsync("subscriptions/listen", "\"notifications\":{\"resourceSubscriptions\":[\"" + uri + "\"]}");
        _ = await client.NotificationAsync("notifications/subscriptions/acknowledged");
        _ = await session.UndoAsync(deck);
        JsonElement update = await client.NotificationAsync("notifications/resources/updated");
        Assert.AreEqual(uri, update.GetProperty("params").GetProperty("uri").GetString());
    }

    [TestMethod]
    public async Task Provider_OfTheHost_KeepsItsSessionWhenTheServerEnds()
    {
        using var session = new PresentationSession();
        DeckHandle deck = await TestClient.BuildAsync(session);
        await using (var client = TestClient.Create(new PowerSharpMcpServerOptions { Sessions = new Provider(session) }))
        {
            _ = await client.RequestAsync("tools/list");
        }

        Assert.IsTrue(session.Contains(deck));
    }

    [TestMethod]
    public async Task DefaultProvider_TwoPrincipals_DoNotSeeEachOther()
    {
        using var server = new PowerSharpMcpServer();
        await using var first = new TestClient(server, owns: false, "first");
        await using var second = new TestClient(server, owns: false, "second");
        await using var firstAgain = new TestClient(server, owns: false, "first");
        string deck = await first.BuildAsync();

        Assert.AreEqual(0, (await second.UseAsync("list_open_presentations")).GetProperty("decks").GetArrayLength());
        _ = await second.FailAsync("describe_presentation", "{\"deck\":\"" + deck + "\"}", "PSA4010");
        _ = await second.FailAsync("close_presentation", "{\"deck\":\"" + deck + "\"}", "PSA4010");
        _ = await second.ErrorAsync("resources/read", "\"uri\":\"powersharp://decks/" + deck + "/view\"", -32602);
        Assert.AreEqual(1, (await firstAgain.UseAsync("list_open_presentations")).GetProperty("decks").GetArrayLength());
    }

    private sealed class Provider(PresentationSession session) : IPresentationSessionProvider
    {
        public ValueTask<PresentationSession> GetSessionAsync(string principal, CancellationToken cancellationToken)
        {
            Assert.AreEqual(PowerSharpMcpServer.LocalPrincipal, principal);
            return ValueTask.FromResult(session);
        }
    }
}
