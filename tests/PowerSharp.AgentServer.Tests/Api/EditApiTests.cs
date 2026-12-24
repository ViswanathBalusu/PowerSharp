// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text.Json;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests.Api;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-351")]
[Requirement("FR-AGT-352")]
public sealed class EditApiTests
{
    private const string AddSlide = """{"op":"addSlide","layout":{"type":"titleOnly"},"placeholders":{"title":"One"}}""";

    [TestMethod]
    public async Task Operations_UndoRedoAndCheckpoints()
    {
        await using TestServer server = await TestServer.StartAsync();
        string workspace = await server.CreateWorkspaceAsync();
        string path = "/api/v1/workspaces/" + workspace;
        long start = await server.VersionAsync(workspace);
        JsonElement mark = await server.CallAsync(HttpMethod.Post, path + "/checkpoints", $$"""{"name":"Start","ifMatchVersion":{{start}}}""", HttpStatusCode.Created);
        Assert.AreEqual("Start", mark.GetProperty("name").GetString());
        _ = await server.ApplyAsync(workspace, AddSlide);
        _ = await server.ApplyAsync(workspace, AddSlide);
        Assert.AreEqual(2, await SlidesAsync(server, workspace));

        JsonElement undone = await server.CallAsync(HttpMethod.Post, path + "/undo", $$"""{"ifMatchVersion":{{await server.VersionAsync(workspace)}}}""");
        Assert.AreEqual(1, undone.GetProperty("steps").GetInt32());
        Assert.AreEqual(1, await SlidesAsync(server, workspace));
        _ = await server.CallAsync(HttpMethod.Post, path + "/redo", $$"""{"ifMatchVersion":{{undone.GetProperty("versionAfter").GetInt64()}},"steps":1}""");
        Assert.AreEqual(2, await SlidesAsync(server, workspace));
        _ = await server.CallAsync(HttpMethod.Post, path + "/undo", $$"""{"ifMatchVersion":{{await server.VersionAsync(workspace)}},"checkpoint":"Start"}""");
        Assert.AreEqual(0, await SlidesAsync(server, workspace));
    }

    [TestMethod]
    [DataRow("operations", """{"ifMatchVersion":999999,"ops":[{"op":"addSlide","layout":{"type":"titleOnly"},"placeholders":{"title":"One"}}]}""")]
    [DataRow("undo", """{"ifMatchVersion":999999}""")]
    [DataRow("redo", """{"ifMatchVersion":999999}""")]
    [DataRow("checkpoints", """{"ifMatchVersion":999999,"name":"x"}""")]
    public async Task Edit_ForAnotherVersion_IsAConflictAndChangesNothing(string action, string body)
    {
        await using TestServer server = await TestServer.StartAsync();
        string workspace = await server.CreateWorkspaceAsync();
        _ = await server.AddSlideAsync(workspace);
        long version = await server.VersionAsync(workspace);
        using HttpResponseMessage stale = await server.SendAsync(HttpMethod.Post, "/api/v1/workspaces/" + workspace + "/" + action, TestServer.Json(body));
        _ = await TestServer.ProblemAsync(stale, HttpStatusCode.Conflict, "PSA3801");
        Assert.AreEqual(version, await server.VersionAsync(workspace));
    }

    [TestMethod]
    [DataRow("operations", """{"ops":[]}""")]
    [DataRow("operations", """{"ops":[{"op":"addSlide","layout":{"type":"titleOnly"},"placeholders":{"title":"One"}}]}""")]
    [DataRow("undo", """{}""")]
    [DataRow("redo", """{}""")]
    [DataRow("undo", """{"ifMatchVersion":1,"steps":1,"checkpoint":"x"}""")]
    [DataRow("redo", """{"ifMatchVersion":1,"checkpoint":"x"}""")]
    [DataRow("checkpoints", """{"name":"x"}""")]
    [DataRow("undo", """{"ifMatchVersion":"1"}""")]
    public async Task Edit_WithoutAVersionOrOfAnotherForm_IsRefused(string action, string body)
    {
        await using TestServer server = await TestServer.StartAsync();
        string workspace = await server.CreateWorkspaceAsync();
        using HttpResponseMessage refused = await server.SendAsync(HttpMethod.Post, "/api/v1/workspaces/" + workspace + "/" + action, TestServer.Json(body));
        Assert.AreEqual(HttpStatusCode.BadRequest, refused.StatusCode, await refused.Content.ReadAsStringAsync());
    }

    [TestMethod]
    public async Task Operations_Rejected_HaveTheErrorArray()
    {
        await using TestServer server = await TestServer.StartAsync();
        string workspace = await server.CreateWorkspaceAsync();
        long version = await server.VersionAsync(workspace);
        string path = "/api/v1/workspaces/" + workspace + "/operations";

        using HttpResponseMessage target = await server.SendAsync(
            HttpMethod.Post, path, TestServer.Json(TestServer.Envelope(version, """{"op":"setText","target":"slide:9999/shape:2","text":"x"}""")));
        JsonElement problem = await TestServer.ReadAsync(target, HttpStatusCode.UnprocessableEntity);
        JsonElement error = problem.GetProperty("errors")[0];
        Assert.AreEqual(problem.GetProperty("code").GetString(), error.GetProperty("code").GetString());
        Assert.IsFalse(string.IsNullOrEmpty(error.GetProperty("message").GetString()));

        using HttpResponseMessage form = await server.SendAsync(HttpMethod.Post, path, TestServer.Json(TestServer.Envelope(version, """{"op":"setText","target":7}""")));
        JsonElement schema = await TestServer.ReadAsync(form, HttpStatusCode.BadRequest);
        Assert.AreEqual("PSA3805", schema.GetProperty("code").GetString());
        Assert.StartsWith("/ops/0", schema.GetProperty("errors")[0].GetProperty("jsonPointer").GetString()!);
        Assert.AreEqual(version, await server.VersionAsync(workspace));
    }

    private static async Task<int> SlidesAsync(TestServer server, string workspace)
    {
        return (await server.StateAsync(workspace)).GetProperty("slides").GetArrayLength();
    }
}
