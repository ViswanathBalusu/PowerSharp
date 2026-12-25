// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Server;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-090")]
[Requirement("FR-AIS-112")]
public sealed class ResourceHandlerTests
{
    [TestMethod]
    public async Task Templates_List_AreThoseOfTheSpecification()
    {
        await using var client = TestClient.Create();
        JsonElement templates = (await client.RequestAsync("resources/templates/list")).GetProperty("resourceTemplates");
        CollectionAssert.AreEqual(
            (string?[])["powersharp://decks/{handle}/view{?detail}", "powersharp://decks/{handle}/slides/{slideId}/image", "powersharp://schemas/{name}", "powersharp://exports/{id}", "powersharp://decks/{handle}/code"],
            templates.EnumerateArray().Select(static item => item.GetProperty("uriTemplate").GetString()).ToArray());
    }

    [TestMethod]
    public async Task Read_ViewImageAndSchema_GiveTheirContent()
    {
        await using var client = TestClient.Create();
        string deck = await client.BuildAsync();

        JsonElement view = await ReadAsync(client, "powersharp://decks/" + deck + "/view");
        Assert.AreEqual("application/json", view.GetProperty("mimeType").GetString());
        var json = JsonElement.Parse(view.GetProperty("text").GetString()!);
        JsonElement slides = json.GetProperty("deck").GetProperty("slides");
        Assert.AreEqual(2, slides.GetArrayLength());
        Assert.Contains("Grow in the North", json.ToString());

        JsonElement outline = await ReadAsync(client, "powersharp://decks/" + deck + "/view?detail=outline");
        Assert.DoesNotContain("Grow in the North", outline.GetProperty("text").GetString()!);

        string id = slides[1].GetProperty("ref").GetString()!["slide:".Length..];
        string uri = "powersharp://decks/" + deck + "/slides/" + id + "/image";
        JsonElement image = await ReadAsync(client, uri);
        Assert.AreEqual(uri, image.GetProperty("uri").GetString());
        Assert.AreEqual("image/png", image.GetProperty("mimeType").GetString());
        CollectionAssert.AreEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, image.GetProperty("blob").GetBytesFromBase64()[..4]);

        JsonElement schema = await ReadAsync(client, "powersharp://schemas/operations/setText");
        Assert.AreEqual("application/schema+json", schema.GetProperty("mimeType").GetString());
        Assert.AreEqual(JsonValueKind.Object, JsonElement.Parse(schema.GetProperty("text").GetString()!).ValueKind);
    }

    [TestMethod]
    public async Task List_NamesDecksAndSchemas()
    {
        await using var client = TestClient.Create();
        string deck = (await client.UseAsync("create_presentation", """{"name":"Budget"}""")).GetProperty("deck").GetString()!;
        var resources = new List<JsonElement>();
        string? cursor = null;
        do
        {
            JsonElement page = await client.RequestAsync("resources/list", cursor is null ? string.Empty : "\"cursor\":\"" + cursor + "\"");
            resources.AddRange(page.GetProperty("resources").EnumerateArray());
            cursor = page.TryGetProperty("nextCursor", out JsonElement next) ? next.GetString() : null;
        }
        while (cursor is not null);
        Assert.AreEqual("powersharp://decks/" + deck + "/view", resources[0].GetProperty("uri").GetString());
        Assert.AreEqual("Budget", resources[0].GetProperty("title").GetString());
        HashSet<string?> uris = [.. resources.Select(static item => item.GetProperty("uri").GetString())];
        Assert.HasCount(resources.Count, uris);
        Assert.Contains("powersharp://schemas/deck-view", uris);
    }

    [TestMethod]
    [DataRow("powersharp://schemas/../deck-view")]
    [DataRow("powersharp://schemas/")]
    [DataRow("powersharp://decks/deck-00000000000000000000000000000000/view")]
    [DataRow("powersharp://decks/{deck}/view?detail=everything")]
    [DataRow("powersharp://decks/{deck}/view?detail=")]
    [DataRow("powersharp://decks/{deck}/view/")]
    [DataRow("powersharp://decks/{deck}/slides/4000000000/image")]
    [DataRow("powersharp://decks/{deck}/slides/0256/image")]
    [DataRow("powersharp://decks/{deck}/slides/99999999999999/image")]
    [DataRow("powersharp://decks/{deck}/slides//image")]
    [DataRow("powersharp://decks/{deck}/slides/image")]
    [DataRow("file:///etc/passwd")]
    [DataRow("")]
    public async Task Read_UnknownResource_IsInvalidParamsWithTheUri(string uri)
    {
        await using var client = TestClient.Create();
        string asked = uri.Contains("{deck}", StringComparison.Ordinal) ? uri.Replace("{deck}", await client.BuildAsync(), StringComparison.Ordinal) : uri;
        JsonElement error = await client.ErrorAsync("resources/read", "\"uri\":\"" + asked + "\"", -32602);
        Assert.AreEqual(asked, error.GetProperty("data").GetProperty("uri").GetString());
    }

    [TestMethod]
    [Requirement("FR-AIS-112")]
    [Requirement("FR-ENH-024")]
    public async Task DeckAsCode_ThatIsTooLargeForAResult_IsInTheResourceOfItsLink()
    {
        await using var client = TestClient.Create();
        string deck = await client.BuildAsync();
        JsonElement failed = await client.CallAsync("export_deck_as_code", "{\"deck\":\"" + deck + "\"}");
        Assert.IsTrue(failed.GetProperty("isError").GetBoolean(), failed.ToString());
        JsonElement link = failed.GetProperty("content").EnumerateArray().Single(static part => part.GetProperty("type").GetString() == "resource_link");
        Assert.AreEqual("powersharp://decks/" + deck + "/code", link.GetProperty("uri").GetString());

        string document = (await ReadAsync(client, link.GetProperty("uri").GetString()!)).GetProperty("text").GetString()!;

        JsonElement made = await client.UseAsync("import_deck_as_code", "{\"document\":" + JsonSerializer.Serialize(JsonElement.Parse(document)) + "}");
        Assert.AreEqual(2, made.GetProperty("created").GetArrayLength());
        _ = await client.ErrorAsync("resources/read", "\"uri\":\"powersharp://decks/deck-00000000000000000000000000000000/code\"", -32602);
    }

    private static async Task<JsonElement> ReadAsync(TestClient client, string uri)
    {
        return (await client.RequestAsync("resources/read", "\"uri\":\"" + uri + "\"")).GetProperty("contents").EnumerateArray().Single();
    }
}
