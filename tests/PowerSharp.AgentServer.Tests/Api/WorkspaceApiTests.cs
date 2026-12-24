// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text.Json;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests.Api;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-351")]
[Requirement("SR-AGT-030")]
[Requirement("SR-AGT-031")]
public sealed class WorkspaceApiTests
{
    private const string Workspaces = "/api/v1/workspaces";
    private const string Pptx = "application/vnd.openxmlformats-officedocument.presentationml.presentation";

    [TestMethod]
    public async Task Workspace_CreateListRenameDelete()
    {
        await using TestServer server = await TestServer.StartAsync();
        using HttpResponseMessage created = await server.SendAsync(HttpMethod.Post, Workspaces, TestServer.Json("""{"title":"Plan"}"""));
        JsonElement workspace = await TestServer.ReadAsync(created, HttpStatusCode.Created);
        string id = workspace.GetProperty("id").GetString()!;
        Assert.AreEqual(Workspaces + "/" + id, created.Headers.Location?.OriginalString);
        Assert.AreEqual("2026-01-01T00:00:00Z", workspace.GetProperty("createdAt").GetString());

        JsonElement list = await server.CallAsync(HttpMethod.Get, Workspaces);
        Assert.AreEqual("Plan", list.GetProperty("workspaces").EnumerateArray().Single().GetProperty("title").GetString());
        Assert.AreEqual("Other", (await server.CallAsync(HttpMethod.Patch, Workspaces + "/" + id, """{"title":"Other"}""")).GetProperty("title").GetString());
        Assert.AreEqual("Other", (await server.CallAsync(HttpMethod.Get, Workspaces + "/" + id)).GetProperty("title").GetString());
        using HttpResponseMessage deleted = await server.SendAsync(HttpMethod.Delete, Workspaces + "/" + id);
        Assert.AreEqual(HttpStatusCode.NoContent, deleted.StatusCode);
        using HttpResponseMessage gone = await server.SendAsync(HttpMethod.Get, Workspaces + "/" + id);
        _ = await TestServer.ProblemAsync(gone, HttpStatusCode.NotFound, "PSA4101");
    }

    [TestMethod]
    public async Task Deck_DownloadedAndUploaded_IsTheSameDeck()
    {
        await using TestServer server = await TestServer.StartAsync();
        string id = await server.CreateWorkspaceAsync("Größe / Plan");
        _ = await server.AddSlideAsync(id, "Uploaded");
        using HttpResponseMessage deck = await server.SendAsync(HttpMethod.Get, Workspaces + "/" + id + "/deck");
        Assert.AreEqual(Pptx, deck.Content.Headers.ContentType?.MediaType);
        Assert.AreEqual("attachment", deck.Content.Headers.ContentDisposition?.DispositionType);
        Assert.AreEqual("Größe / Plan.pptx", deck.Content.Headers.ContentDisposition?.FileNameStar);
        Assert.IsTrue(deck.Headers.CacheControl!.NoStore);
        byte[] bytes = await deck.Content.ReadAsByteArrayAsync();
        Assert.AreEqual(bytes.Length, deck.Content.Headers.ContentLength);

        using HttpResponseMessage created = await server.SendAsync(HttpMethod.Post, Workspaces, TestServer.File(bytes, "Quarter.pptx", Pptx));
        JsonElement copy = await TestServer.ReadAsync(created, HttpStatusCode.Created);
        Assert.Contains("Quarter", copy.GetProperty("title").GetString()!);
        Assert.Contains("Uploaded", (await server.StateAsync(copy.GetProperty("id").GetString()!)).GetRawText());

        using HttpResponseMessage none = await server.SendAsync(HttpMethod.Post, Workspaces, TestServer.File([1, 2, 3], "x.pptx"));
        _ = await TestServer.ProblemAsync(none, HttpStatusCode.UnsupportedMediaType, "PSA4112");
    }

    [TestMethod]
    public async Task Templates_AreReadFromTheirDirectoryAndNamedById()
    {
        using var root = new TestTempDirectory();
        byte[] deck;
        await using (TestServer first = await TestServer.StartAsync())
        {
            string made = await first.CreateWorkspaceAsync();
            _ = await first.AddSlideAsync(made, "From the template");
            using HttpResponseMessage download = await first.SendAsync(HttpMethod.Get, Workspaces + "/" + made + "/deck");
            deck = await download.Content.ReadAsByteArrayAsync();
        }

        _ = root.WriteAllBytes("templates/quarter-review.pptx", deck);
        _ = root.WriteAllBytes("templates/~$quarter-review.pptx", [1]);
        _ = root.WriteAllText("templates/notes.txt", "none");
        await using TestServer server = await TestServer.StartAsync(configure: options => options with { Templates = root.GetPath("templates") });
        JsonElement template = (await server.CallAsync(HttpMethod.Get, "/api/v1/templates")).GetProperty("templates").EnumerateArray().Single();
        Assert.AreEqual("quarter-review", template.GetProperty("id").GetString());
        Assert.AreEqual("quarter review", template.GetProperty("name").GetString());

        JsonElement created = await server.CallAsync(HttpMethod.Post, Workspaces, """{"templateId":"quarter-review"}""", HttpStatusCode.Created);
        Assert.Contains("From the template", (await server.StateAsync(created.GetProperty("id").GetString()!)).GetRawText());
        foreach (string id in new[] { "notes", "../templates/quarter-review", "quarter-review.pptx" })
        {
            using HttpResponseMessage refused = await server.SendAsync(HttpMethod.Post, Workspaces, TestServer.Json("{\"templateId\":\"" + id + "\"}"));
            string problem = (await TestServer.ProblemAsync(refused, HttpStatusCode.BadRequest, "PSA4110")).GetRawText();
            Assert.DoesNotContain(root.Path, problem);
        }
    }

    [TestMethod]
    [DataRow("space in name.pptx")]
    [DataRow("same.potx")]
    public async Task Templates_WithNamesThatAreNoIds_AreAnErrorAtTheStart(string name)
    {
        using var root = new TestTempDirectory();
        _ = root.WriteAllBytes("templates/same.pptx", [1]);
        _ = root.WriteAllBytes("templates/" + name, [1]);
        ServerConfigurationException exception = await Assert.ThrowsExactlyAsync<ServerConfigurationException>(
            () => TestServer.StartAsync(configure: options => options with { Templates = root.GetPath("templates") }));
        Assert.DoesNotContain(root.Path, exception.Message);
    }

    [TestMethod]
    [DataRow("""{"title":7}""")]
    [DataRow("""{"titel":"x"}""")]
    [DataRow("""{"title":"a","title":"b"}""")]
    [DataRow("""{"title":"   "}""")]
    [DataRow("""null""")]
    [DataRow("""[]""")]
    [DataRow("""{""")]
    public async Task Body_OfAnotherForm_IsRefused(string body)
    {
        await using TestServer server = await TestServer.StartAsync();
        string id = await server.CreateWorkspaceAsync();
        using HttpResponseMessage refused = await server.SendAsync(HttpMethod.Patch, Workspaces + "/" + id, TestServer.Json(body));
        _ = await TestServer.ProblemAsync(refused, HttpStatusCode.BadRequest, "PSA4110");
        using HttpResponseMessage form = await server.SendAsync(HttpMethod.Patch, Workspaces + "/" + id, new StringContent("""{"title":"x"}"""));
        Assert.AreEqual(HttpStatusCode.UnsupportedMediaType, form.StatusCode);
        Assert.AreEqual("Plan", (await server.CallAsync(HttpMethod.Get, Workspaces + "/" + id)).GetProperty("title").GetString());
    }

    [TestMethod]
    public async Task Query_WithANameThatIsNotTaken_IsRefused()
    {
        await using TestServer server = await TestServer.StartAsync();
        using HttpResponseMessage refused = await server.SendAsync(HttpMethod.Get, Workspaces + "?title=CANARY");
        Assert.DoesNotContain("CANARY", (await TestServer.ProblemAsync(refused, HttpStatusCode.BadRequest)).GetRawText());
    }
}
