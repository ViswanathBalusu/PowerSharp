// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.Mcp.Hosting;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Server;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-221")]
public sealed class SubscriptionTests
{
    private const string DeleteLast = """{"ops":[{"op":"deleteSlide","slides":["slide#2"]}]}""";

    [TestMethod]
    public async Task Listen_AcknowledgesFirstAndTagsEveryUpdate()
    {
        await using var client = TestClient.Create();
        string deck = await client.BuildAsync();
        string view = "powersharp://decks/" + deck + "/view";
        string image = "powersharp://decks/" + deck + "/slides/256/image";
        int id = await client.SendAsync(
            "subscriptions/listen",
            "\"notifications\":{\"resourceSubscriptions\":[\"" + view + "\",\"" + image + "\",\"" + view + "\",\"powersharp://schemas/deck-view\",\"powersharp://decks/deck-00000000000000000000000000000000/view\"]}");

        JsonElement first = await client.ReadAsync(static message => message.TryGetProperty("method", out _));
        Assert.AreEqual("notifications/subscriptions/acknowledged", first.GetProperty("method").GetString());
        JsonElement accepted = first.GetProperty("params").GetProperty("notifications");
        CollectionAssert.AreEqual(new[] { view, image }, accepted.GetProperty("resourceSubscriptions").EnumerateArray().Select(static item => item.GetString()).ToArray());
        Assert.IsFalse(accepted.TryGetProperty("toolsListChanged", out _), "Only what was asked for is acknowledged.");
        AssertTagged(first, id);

        _ = await client.UseAsync("apply_operations", DeleteLast);
        _ = await client.UseAsync("undo");
        for (int commit = 0; commit < 2; commit++)
        {
            foreach (string uri in new[] { view, image })
            {
                JsonElement update = await client.NotificationAsync("notifications/resources/updated");
                Assert.AreEqual(uri, update.GetProperty("params").GetProperty("uri").GetString());
                AssertTagged(update, id);
            }
        }

        // Reading changes nothing.
        _ = await client.UseAsync("describe_presentation");
        Assert.IsEmpty(await client.NotificationsSoFarAsync());
    }

    [TestMethod]
    public async Task Listen_Lists_TellOfOpenedDecksAndChangedTools()
    {
        using var server = new PowerSharpMcpServer();
        await using var client = new TestClient(server, owns: false);
        int id = await client.SendAsync("subscriptions/listen", "\"notifications\":{\"toolsListChanged\":true,\"promptsListChanged\":true,\"resourcesListChanged\":true}");
        JsonElement accepted = (await client.NotificationAsync("notifications/subscriptions/acknowledged")).GetProperty("params").GetProperty("notifications");
        Assert.IsTrue(accepted.GetProperty("toolsListChanged").GetBoolean());
        Assert.IsTrue(accepted.GetProperty("promptsListChanged").GetBoolean());
        Assert.IsTrue(accepted.GetProperty("resourcesListChanged").GetBoolean());

        _ = await client.BuildAsync();
        AssertTagged(await client.NotificationAsync("notifications/resources/list_changed"), id);
        server.Application.NotifyListChanged(McpChangeKind.Tools);
        AssertTagged(await client.NotificationAsync("notifications/tools/list_changed"), id);
        server.Application.NotifyListChanged(McpChangeKind.Prompts);
        AssertTagged(await client.NotificationAsync("notifications/prompts/list_changed"), id);
    }

    [TestMethod]
    public async Task Listen_DeckOfAnotherPrincipal_IsNotAcceptedAndNotReported()
    {
        using var server = new PowerSharpMcpServer();
        await using var owner = new TestClient(server, owns: false, "owner");
        await using var other = new TestClient(server, owns: false, "other");
        string view = "powersharp://decks/" + await owner.BuildAsync() + "/view";
        _ = await other.SendAsync("subscriptions/listen", "\"notifications\":{\"resourcesListChanged\":true,\"resourceSubscriptions\":[\"" + view + "\"]}");
        JsonElement acknowledged = await other.NotificationAsync("notifications/subscriptions/acknowledged");
        Assert.IsFalse(acknowledged.GetProperty("params").GetProperty("notifications").TryGetProperty("resourceSubscriptions", out _));

        _ = await owner.UseAsync("apply_operations", DeleteLast);
        _ = await owner.UseAsync("create_presentation");
        Assert.IsEmpty(await other.NotificationsSoFarAsync());
    }

    [TestMethod]
    public async Task Listen_Cancelled_EndsTheNotifications()
    {
        await using var client = TestClient.Create();
        string view = "powersharp://decks/" + await client.BuildAsync() + "/view";
        int id = await client.SendAsync("subscriptions/listen", "\"notifications\":{\"resourceSubscriptions\":[\"" + view + "\"]}");
        _ = await client.NotificationAsync("notifications/subscriptions/acknowledged");
        await client.WriteAsync("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/cancelled\",\"params\":{\"requestId\":" + id.ToString(CultureInfo.InvariantCulture) + "}}");

        // The cancellation is handled beside the calls, so the end comes soon but not at once.
        for (int attempt = 0; attempt < 50; attempt++)
        {
            _ = await client.UseAsync("apply_operations", DeleteLast);
            _ = await client.UseAsync("undo");
            if ((await client.NotificationsSoFarAsync()).Length == 0)
            {
                return;
            }

            await Task.Delay(20);
        }

        Assert.Fail("The notifications go on.");
    }

    private static void AssertTagged(JsonElement notification, int id)
    {
        JsonElement tag = notification.GetProperty("params").GetProperty("_meta").GetProperty("io.modelcontextprotocol/subscriptionId");
        Assert.AreEqual(JsonValueKind.Number, tag.ValueKind, "The ID has the type of the request.");
        Assert.AreEqual(id, tag.GetInt32());
    }
}
