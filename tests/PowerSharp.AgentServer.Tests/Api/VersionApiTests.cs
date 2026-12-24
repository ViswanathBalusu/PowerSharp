// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text.Json;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests.Api;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-030")]
[Requirement("FR-AGT-169")]
[Requirement("FR-AGT-170")]
[Requirement("FR-AGT-171")]
public sealed class VersionApiTests
{
    [TestMethod]
    public async Task Snapshots_ListAndRestore()
    {
        await using TestServer server = await TestServer.StartAsync();
        string workspace = await server.CreateWorkspaceAsync();
        string path = "/api/v1/workspaces/" + workspace;
        _ = await server.AddSlideAsync(workspace, "One");
        long old = await server.VersionAsync(workspace);
        _ = await server.CallAsync(HttpMethod.Post, path + "/checkpoints", $$"""{"name":"Ready","ifMatchVersion":{{old}}}""", HttpStatusCode.Created);
        _ = await server.AddSlideAsync(workspace, "Two");

        JsonElement snapshot = (await server.CallAsync(HttpMethod.Get, path + "/snapshots")).GetProperty("snapshots").EnumerateArray().Single();
        Assert.AreEqual((1, "checkpoint", "Ready", 1), (
            snapshot.GetProperty("number").GetInt32(),
            snapshot.GetProperty("reason").GetString(),
            snapshot.GetProperty("name").GetString(),
            snapshot.GetProperty("slideCount").GetInt32()));

        string restore = path + "/snapshots/1/restore";
        using (HttpResponseMessage stale = await server.SendAsync(HttpMethod.Post, restore, TestServer.Json($$"""{"ifMatchVersion":{{old}}}""")))
        {
            _ = await TestServer.ProblemAsync(stale, HttpStatusCode.Conflict, "PSA3801");
        }

        foreach ((string address, string body) in new[] { (restore, "{}"), (path + "/snapshots/2/restore", "{\"ifMatchVersion\":" + await server.VersionAsync(workspace) + "}"), (path + "/snapshots/x/restore", "{}") })
        {
            using HttpResponseMessage refused = await server.SendAsync(HttpMethod.Post, address, TestServer.Json(body));
            Assert.AreEqual(HttpStatusCode.BadRequest, refused.StatusCode, address);
        }

        long version = await server.VersionAsync(workspace);
        JsonElement result = await server.CallAsync(HttpMethod.Post, restore, $$"""{"ifMatchVersion":{{version}}}""");
        Assert.AreEqual((version, 1), (result.GetProperty("versionBefore").GetInt64(), result.GetProperty("steps").GetInt32()));
        JsonElement changes = await server.CallAsync(HttpMethod.Get, path + "/changes");
        JsonElement newest = changes.GetProperty("changes")[0];
        Assert.AreEqual((3, "restored", 1, "Restored snapshot 1."), (
            changes.GetProperty("total").GetInt32(),
            newest.GetProperty("kinds")[0].GetString(),
            newest.GetProperty("snapshot").GetInt32(),
            newest.GetProperty("summary").GetString()));
        Assert.AreEqual("user", newest.GetProperty("origin").GetProperty("kind").GetString());
        Assert.AreEqual("web", newest.GetProperty("origin").GetProperty("channel").GetString());
        Assert.AreEqual(1, newest.GetProperty("undoSteps").GetInt32());
    }

    [TestMethod]
    public async Task ViewLintAndDiff_AnswerForASlide()
    {
        await using TestServer server = await TestServer.StartAsync();
        string workspace = await server.CreateWorkspaceAsync();
        string path = "/api/v1/workspaces/" + workspace;
        string slide = await server.AddSlideAsync(workspace, "One");
        long before = await server.VersionAsync(workspace);
        _ = await server.ApplyAsync(workspace, "{\"op\":\"setText\",\"target\":\"slide:" + slide + "/shape:2\",\"text\":\"Uno\"}");

        JsonElement view = await server.CallAsync(HttpMethod.Get, path + "/slides/" + slide + "/view?detail=layout");
        Assert.AreEqual("slide:" + slide, view.GetProperty("deck").GetProperty("slides")[0].GetProperty("ref").GetString());

        JsonElement diff = await server.CallAsync(HttpMethod.Get, path + "/slides/" + slide + "/diff?fromVersion=" + before + "&width=320&height=320");
        Assert.IsFalse(diff.GetProperty("isSame").GetBoolean());
        foreach (string name in new[] { "before", "after" })
        {
            JsonElement image = diff.GetProperty(name);
            Assert.AreEqual(("image/png", 320), (image.GetProperty("mediaType").GetString(), image.GetProperty("width").GetInt32()));
            CollectionAssert.AreEqual((byte[])[0x89, (byte)'P', (byte)'N', (byte)'G'], image.GetProperty("data").GetBytesFromBase64()[..4]);
        }

        JsonElement lint = await server.CallAsync(HttpMethod.Get, path + "/lint?severity=error&slide=" + slide + "&limit=5");
        Assert.AreEqual(await server.VersionAsync(workspace), lint.GetProperty("deckVersion").GetInt64());
        Assert.AreEqual(lint.GetProperty("total").GetInt32(), lint.GetProperty("counts").GetProperty("error").GetInt32());

        foreach (string query in new[]
        {
            "/slides/" + slide + "/view?detail=all", "/slides/" + slide + "/view?token=x", "/slides/" + slide + "/diff", "/slides/" + slide + "/diff?fromVersion=1&snapshot=1",
            "/slides/" + slide + "/diff?fromVersion=999", "/lint?severity=bad", "/lint?slide=first", "/lint?limit=0", "/changes?limit=9999", "/changes?offset=-1",
        })
        {
            using HttpResponseMessage refused = await server.SendAsync(HttpMethod.Get, path + query);
            Assert.AreEqual(HttpStatusCode.BadRequest, refused.StatusCode, query);
        }
    }
}
