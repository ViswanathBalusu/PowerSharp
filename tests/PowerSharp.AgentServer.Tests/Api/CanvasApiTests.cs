// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Net;
using System.Text.Json;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests.Api;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-351")]
[Requirement("FR-AGT-357")]
public sealed class CanvasApiTests
{
    [TestMethod]
    public async Task Image_IsImmutableOnlyWhenTheAddressNamesTheRevAndTheLoadedDeck()
    {
        await using TestServer server = await TestServer.StartAsync();
        string workspace = await server.CreateWorkspaceAsync();
        string slide = await server.AddSlideAsync(workspace);
        string path = $"/api/v1/workspaces/{workspace}/slides/{slide}/image?width=320&height=180";
        (string rev, string deck) = await IdentityAsync(server, workspace);

        using HttpResponseMessage exact = await server.SendAsync(HttpMethod.Get, path + "&rev=" + rev + "&deck=" + deck);
        Assert.AreEqual("image/png", exact.Content.Headers.ContentType?.MediaType);
        Assert.AreEqual(rev, exact.Headers.GetValues("X-Slide-Rev").Single());
        Assert.IsTrue(exact.Headers.CacheControl!.Private);
        Assert.Contains("immutable", exact.Headers.CacheControl.ToString());
        Assert.Contains("Authorization", exact.Headers.Vary);
        foreach (string query in new[] { string.Empty, "&rev=" + rev, "&deck=" + deck, "&rev=" + rev + "&deck=other", "&rev=999999&deck=" + deck })
        {
            using HttpResponseMessage other = await server.SendAsync(HttpMethod.Get, path + query);
            Assert.AreEqual(HttpStatusCode.OK, other.StatusCode);
            Assert.IsTrue(other.Headers.CacheControl!.Private);
            Assert.IsTrue(other.Headers.CacheControl.NoCache, query);
            Assert.DoesNotContain("immutable", other.Headers.CacheControl.ToString());
        }
    }

    [TestMethod]
    public async Task Image_OfADeckThatIsLoadedAgain_HasAnotherAddress()
    {
        using var root = new TestTempDirectory();
        string workspace, slide, address;
        await using (TestServer first = await TestServer.StartAsync(dataRoot: root.GetPath("data")))
        {
            workspace = await first.CreateWorkspaceAsync();
            slide = await first.AddSlideAsync(workspace);
            (string rev, string deck) = await IdentityAsync(first, workspace);
            address = $"/api/v1/workspaces/{workspace}/slides/{slide}/image?rev={rev}&deck={deck}";
        }

        await using TestServer second = await TestServer.StartAsync(dataRoot: root.GetPath("data"));
        second.Clock.Advance(TimeSpan.FromSeconds(1));
        using HttpResponseMessage again = await second.SendAsync(HttpMethod.Get, address);
        Assert.IsTrue(again.Headers.CacheControl!.NoCache, "The address names a deck that is not in memory any more.");
    }

    [TestMethod]
    public async Task Formats_AndScopes_AreTheListedOnes()
    {
        await using TestServer server = await TestServer.StartAsync();
        string workspace = await server.CreateWorkspaceAsync();
        string slide = "/api/v1/workspaces/" + workspace + "/slides/" + await server.AddSlideAsync(workspace);
        using HttpResponseMessage jpeg = await server.SendAsync(HttpMethod.Get, slide + "/image?format=jpeg");
        Assert.AreEqual("image/jpeg", jpeg.Content.Headers.ContentType?.MediaType);
        JsonElement map = await server.CallAsync(HttpMethod.Get, slide + "/hitmap?scope=all&width=320&height=180");
        Assert.AreEqual(320, map.GetProperty("width").GetInt32());
        foreach (string wrong in new[] { "/image?format=svg", "/image?width=-1", "/image?width=x", "/image?width=1&width=2", "/image?width=99999999999", "/image?width=0", "/image?rev=x", "/hitmap?scope=x", "/hitmap?rev=1" })
        {
            using HttpResponseMessage refused = await server.SendAsync(HttpMethod.Get, slide + wrong);
            Assert.AreEqual(HttpStatusCode.BadRequest, refused.StatusCode, wrong);
        }

        using HttpResponseMessage huge = await server.SendAsync(HttpMethod.Get, slide + "/image?width=60000&height=60000");
        byte[] png = await huge.Content.ReadAsByteArrayAsync();
        Assert.AreEqual(HttpStatusCode.OK, huge.StatusCode);
        long pixels = (long)BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)) * BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20));
        Assert.IsLessThanOrEqualTo(server.Host.Options.Limits.MaxCanvasPixels, pixels, "The host makes the picture as large as its limit and no larger.");
        using HttpResponseMessage unknown = await server.SendAsync(HttpMethod.Get, "/api/v1/workspaces/" + workspace + "/slides/4000/image");
        _ = await TestServer.ProblemAsync(unknown, HttpStatusCode.NotFound, "PSA3803");
    }

    private static async Task<(string Rev, string Deck)> IdentityAsync(TestServer server, string workspace)
    {
        JsonElement state = await server.StateAsync(workspace);
        return (state.GetProperty("slides")[0].GetProperty("rev").GetRawText(), state.GetProperty("workspace").GetProperty("etag").GetString()!.Split('-')[0]);
    }
}
