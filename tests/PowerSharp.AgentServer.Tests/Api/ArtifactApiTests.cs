// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text.Json;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests.Api;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-351")]
[Requirement("FR-AGT-357")]
public sealed class ArtifactApiTests
{
    [TestMethod]
    [DataRow("markdown", "deck.md", "text/markdown")]
    [DataRow("svg", "deck.svg", "image/svg+xml")]
    [DataRow("html", "deck.html", "text/html")]
    public async Task Export_IsADownloadWhateverItIs(string format, string name, string mediaType)
    {
        await using TestServer server = await TestServer.StartAsync();
        string id = await server.CreateWorkspaceAsync();
        string workspace = "/api/v1/workspaces/" + id;
        _ = await server.AddSlideAsync(id);
        using HttpResponseMessage exported = await server.SendAsync(
            HttpMethod.Post, workspace + "/exports", TestServer.Json("{\"format\":\"" + format + "\",\"output\":{\"target\":\"" + name + "\"}" + (format == "svg" ? ",\"slides\":\"1\"" : string.Empty) + "}"));
        JsonElement artifact = (await TestServer.ReadAsync(exported, HttpStatusCode.Created)).GetProperty("artifact");
        string address = exported.Headers.Location!.OriginalString;
        Assert.AreEqual(workspace + "/artifacts/" + artifact.GetProperty("id").GetString(), address);

        JsonElement listed = (await server.CallAsync(HttpMethod.Get, workspace + "/artifacts")).GetProperty("artifacts").EnumerateArray().Single();
        Assert.AreEqual(artifact.GetRawText(), listed.GetRawText());
        using HttpResponseMessage file = await server.SendAsync(HttpMethod.Get, address);
        Assert.AreEqual(HttpStatusCode.OK, file.StatusCode);
        Assert.AreEqual("attachment", file.Content.Headers.ContentDisposition?.DispositionType);
        Assert.AreEqual(mediaType, file.Content.Headers.ContentType?.MediaType);
        Assert.IsTrue(file.Headers.CacheControl is { Private: true, NoStore: true });
        Assert.Contains("sandbox", file.Headers.GetValues("Content-Security-Policy").Single());
        Assert.AreEqual(artifact.GetProperty("size").GetInt64(), (await file.Content.ReadAsByteArrayAsync()).LongLength);
    }

    [TestMethod]
    [DataRow("""{"format":"nothing","output":{"target":"deck.x"}}""")]
    [DataRow("""{"format":"markdown","output":{"target":"../deck.md"}}""")]
    [DataRow("""{"format":"markdown","output":{"target":"/etc/deck.md"}}""")]
    [DataRow("""{"format":"markdown"}""")]
    [DataRow("""{"format":"markdown","output":{"target":"https://example.com/deck.md"}}""")]
    public async Task Export_ThatCannotBe_IsAProblemAndLeavesNoFile(string body)
    {
        await using TestServer server = await TestServer.StartAsync();
        string workspace = "/api/v1/workspaces/" + await server.CreateWorkspaceAsync();
        using HttpResponseMessage refused = await server.SendAsync(HttpMethod.Post, workspace + "/exports", TestServer.Json(body));
        Assert.IsTrue(refused.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity, refused.StatusCode + await refused.Content.ReadAsStringAsync());
        Assert.AreEqual("application/problem+json", refused.Content.Headers.ContentType?.MediaType);
        Assert.AreEqual(0, (await server.CallAsync(HttpMethod.Get, workspace + "/artifacts")).GetProperty("artifacts").GetArrayLength());
    }
}
