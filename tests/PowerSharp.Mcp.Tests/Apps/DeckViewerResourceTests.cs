// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using PowerSharp.Mcp.Apps;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Apps;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-230")]
[Requirement("FR-AIS-232")]
public sealed class DeckViewerResourceTests
{
    [TestMethod]
    public async Task Discovery_NamesTheExtensionWithItsMediaType()
    {
        await using var client = TestClient.Create();
        JsonElement extension = (await client.RequestAsync("server/discover")).GetProperty("capabilities").GetProperty("extensions").GetProperty("io.modelcontextprotocol/ui");
        Assert.AreEqual("text/html;profile=mcp-app", extension.GetProperty("mimeTypes").EnumerateArray().Single().GetString());
    }

    [TestMethod]
    public async Task List_HasTheViewerAfterTheDecks_WithAPolicyWithoutDomains()
    {
        await using var client = TestClient.Create();
        _ = await client.BuildAsync();
        JsonElement viewer = (await client.RequestAsync("resources/list")).GetProperty("resources")[1];
        Assert.AreEqual("ui://powersharp/deck-viewer", viewer.GetProperty("uri").GetString());
        Assert.AreEqual("text/html;profile=mcp-app", viewer.GetProperty("mimeType").GetString());
        Assert.Contains(DeckViewerResource.BuildVersion, viewer.GetProperty("description").GetString()!);
        AssertNeedsNothing(viewer);
    }

    [TestMethod]
    public async Task Read_GivesTheCommittedFileByteForByte()
    {
        await using var client = TestClient.Create();
        JsonElement result = await client.RequestAsync("resources/read", "\"uri\":\"ui://powersharp/deck-viewer\"");
        JsonElement content = result.GetProperty("contents").EnumerateArray().Single();
        Assert.AreEqual("ui://powersharp/deck-viewer", content.GetProperty("uri").GetString());
        Assert.AreEqual("text/html;profile=mcp-app", content.GetProperty("mimeType").GetString());
        AssertNeedsNothing(content);

        // The same for everybody, and it changes only with the version of the server.
        Assert.AreEqual("public", result.GetProperty("cacheScope").GetString());
        byte[] committed = await File.ReadAllBytesAsync(Path.Join(RepositoryRoot(), "src", "PowerSharp.Mcp", "Apps", "deck-viewer.html"));
        CollectionAssert.AreEqual(committed, Encoding.UTF8.GetBytes(content.GetProperty("text").GetString()!));
    }

    [TestMethod]
    public void BuildVersion_IsThatOfTheComment()
    {
        Assert.MatchesRegex("^[0-9]+\\.[0-9]+\\.[0-9]+\\+[0-9a-f]{12}$", DeckViewerResource.BuildVersion);
        Assert.AreEqual("1.2.3+abc", DeckViewerResource.VersionOf("<!doctype html>\n<!--\n  Build version: 1.2.3+abc\n-->\n"));
        _ = Assert.ThrowsExactly<InvalidDataException>(static () => DeckViewerResource.VersionOf("<!-- x --> Build version: 1\n"));
        _ = Assert.ThrowsExactly<InvalidDataException>(static () => DeckViewerResource.VersionOf("<html>"));
    }

    [TestMethod]
    [DataRow("ui://powersharp/deck-viewer/")]
    [DataRow("ui://powersharp/")]
    [DataRow("ui://powersharp/deck-viewer?x")]
    public async Task Read_AnotherAddress_IsUnknown(string uri)
    {
        await using var client = TestClient.Create();
        _ = await client.ErrorAsync("resources/read", "\"uri\":\"" + uri + "\"", -32602);
    }

    private static void AssertNeedsNothing(JsonElement item)
    {
        JsonElement ui = item.GetProperty("_meta").GetProperty("ui");
        Assert.IsFalse(ui.TryGetProperty("permissions", out _));
        foreach (string kind in new[] { "connectDomains", "resourceDomains", "frameDomains", "baseUriDomains" })
        {
            Assert.AreEqual(0, ui.GetProperty("csp").GetProperty(kind).GetArrayLength(), kind);
        }
    }

    private static string RepositoryRoot()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Join(folder.FullName, "PowerSharp.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException("The repository was not found.");
    }
}
