// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Client;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-128")]
public sealed class RequestStateTests
{
    private const string Delete = """{"ops":[{"op":"deleteSlide","slides":["slide#2"]}]}""";
    private const string Yes = """{"action":"accept","content":{"approve":true}}""";

    [TestMethod]
    public async Task State_ForgedOrCut_IsRefused()
    {
        await using TestClient client = ElicitationTests.Asking();
        _ = await client.BuildAsync();
        string state = (await client.CallAsync("apply_operations", Delete)).GetProperty("requestState").GetString()!;
        int point = state.IndexOf('.', StringComparison.Ordinal);
        foreach (string bad in new[]
        {
            string.Empty, ".", "a.b", state[..point], state[..^4], state[4..], state + "AAAA",
            (state[0] == 'A' ? "B" : "A") + state[1..],
            state[..(point + 1)] + new string('A', state.Length - point - 1),
            new string('A', 100_000) + ".A",
        })
        {
            JsonElement answer = await client.ResponseAsync(await client.SendAsync("tools/call", ElicitationTests.Retry("apply_operations", Delete, bad, "approval", Yes)));
            Assert.IsTrue(answer.TryGetProperty("error", out JsonElement error) && error.GetProperty("code").GetInt32() == -32602, bad[..Math.Min(bad.Length, 20)] + "|" + answer);
        }

        Assert.AreEqual(2, await ElicitationTests.SlidesAsync(client));
    }

    [TestMethod]
    public async Task State_OfAnotherServer_IsRefused()
    {
        await using TestClient first = ElicitationTests.Asking();
        await using TestClient second = ElicitationTests.Asking();
        _ = await first.BuildAsync();
        _ = await second.BuildAsync();
        string own = (await first.CallAsync("apply_operations", Delete)).GetProperty("requestState").GetString()!;
        _ = await second.ErrorAsync("tools/call", ElicitationTests.Retry("apply_operations", Delete, own, "approval", Yes), -32602);
    }

    [TestMethod]
    public async Task State_ForOtherArgumentsOrAnotherTool_IsRefused()
    {
        await using TestClient client = ElicitationTests.Asking();
        _ = await client.BuildAsync();
        string state = (await client.CallAsync("apply_operations", Delete)).GetProperty("requestState").GetString()!;
        string other = Delete.Replace("slide#2", "slide#1", StringComparison.Ordinal);
        _ = await client.ErrorAsync("tools/call", ElicitationTests.Retry("apply_operations", other, state, "approval", Yes), -32602);
        _ = await client.ErrorAsync("tools/call", ElicitationTests.Retry("undo", "{}", state, "approval", Yes), -32602);
        Assert.AreEqual(2, await ElicitationTests.SlidesAsync(client));

        // White space and the order of the members do not make other arguments.
        JsonElement done = await client.RequestAsync("tools/call", ElicitationTests.Retry("apply_operations", """{ "ops": [ { "slides": ["slide#2"], "op": "deleteSlide" } ] }""", state, "approval", Yes));
        Assert.IsFalse(done.TryGetProperty("isError", out _), done.ToString());
    }

    [TestMethod]
    public async Task State_OfAnotherPrincipal_IsRefused()
    {
        using var server = new PowerSharpMcpServer();
        await using var ann = new TestClient(server, owns: false, "ann") { Capabilities = """{"elicitation":{}}""" };
        await using var bob = new TestClient(server, owns: false, "bob") { Capabilities = """{"elicitation":{}}""" };
        _ = await ann.BuildAsync();
        _ = await bob.BuildAsync();
        string state = (await ann.CallAsync("apply_operations", Delete)).GetProperty("requestState").GetString()!;
        _ = await bob.ErrorAsync("tools/call", ElicitationTests.Retry("apply_operations", Delete, state, "approval", Yes), -32602);
        Assert.AreEqual(2, await ElicitationTests.SlidesAsync(bob));
    }

    [TestMethod]
    public async Task State_AfterTenMinutes_IsRefused()
    {
        var clock = new TestClock();
        await using TestClient client = ElicitationTests.Asking(new PowerSharpMcpServerOptions { TimeProvider = clock });
        _ = await client.BuildAsync();
        string first = (await client.CallAsync("apply_operations", Delete)).GetProperty("requestState").GetString()!;
        clock.Advance(TimeSpan.FromMinutes(10));
        _ = await client.ErrorAsync("tools/call", ElicitationTests.Retry("apply_operations", Delete, first, "approval", Yes), -32602);

        string second = (await client.CallAsync("apply_operations", Delete)).GetProperty("requestState").GetString()!;
        clock.Advance(TimeSpan.FromMinutes(10) - TimeSpan.FromMilliseconds(1));
        _ = await client.RequestAsync("tools/call", ElicitationTests.Retry("apply_operations", Delete, second, "approval", Yes));
        Assert.AreEqual(1, await ElicitationTests.SlidesAsync(client));
    }

    [TestMethod]
    public async Task State_Replayed_CountsOnce()
    {
        // Saving leaves the version of the deck as it is, so only the memory of the server tells the second use from the first.
        using var folder = new TestFolder();
        await File.WriteAllTextAsync(folder.File("old.pptx"), "old");
        await using TestClient client = ElicitationTests.Asking(new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path] });
        _ = await client.BuildAsync();
        const string Save = """{"path":"old.pptx","overwrite":true}""";
        string state = (await client.CallAsync("save_presentation", Save)).GetProperty("requestState").GetString()!;
        string retry = ElicitationTests.Retry("save_presentation", Save, state, "approval", Yes);
        _ = await client.RequestAsync("tools/call", retry);
        await File.WriteAllTextAsync(folder.File("old.pptx"), "new");
        _ = await client.ErrorAsync("tools/call", retry, -32602);
        Assert.AreEqual("new", await File.ReadAllTextAsync(folder.File("old.pptx")));
    }

    [TestMethod]
    public async Task Deck_ThatChangedAfterTheQuestion_IsStale()
    {
        using var server = new PowerSharpMcpServer();
        await using var client = new TestClient(server, owns: false) { Capabilities = """{"elicitation":{}}""" };
        await using var other = new TestClient(server, owns: false);
        _ = await client.BuildAsync();
        string state = (await client.CallAsync("apply_operations", Delete)).GetProperty("requestState").GetString()!;
        _ = await other.UseAsync("apply_operations", """{"ops":[{"op":"deleteSlide","slides":["slide#1"]}]}""");
        JsonElement result = await client.RequestAsync("tools/call", ElicitationTests.Retry("apply_operations", Delete, state, "approval", Yes));
        Assert.Contains("PSA3801", TestClient.TextOf(result));
        Assert.AreEqual(1, await ElicitationTests.SlidesAsync(client));
    }
}
