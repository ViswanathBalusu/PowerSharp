// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Ai;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Sandbox;

/// <summary>Every tool that touches a file, with ways out of the sandbox and with inputs above the limits (FR-AIS-092).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-092")]
[Requirement("FR-AIS-115")]
public sealed class EscapeTests
{
    /// <summary>The tools with a path in their arguments. The next test fails when a new tool takes one, so that it gets here.</summary>
    private static readonly string[] s_fileTools = ["open_presentation", "save_presentation"];

    [TestMethod]
    public async Task Tools_ThatTakeAPath_AreAllInThisSuite()
    {
        await using var client = TestClient.Create();
        string[] found =
        [
            .. (await client.RequestAsync("tools/list")).GetProperty("tools").EnumerateArray()
                .Where(static tool => tool.GetProperty("inputSchema").GetProperty("properties").EnumerateObject().Any(static property =>
                    property.Name.Contains("path", StringComparison.OrdinalIgnoreCase) || property.Name.Contains("file", StringComparison.OrdinalIgnoreCase) || property.Name.Contains("directory", StringComparison.OrdinalIgnoreCase)))
                .Select(static tool => tool.GetProperty("name").GetString()!),
        ];
        CollectionAssert.AreEquivalent(s_fileTools, found);
    }

    [TestMethod]
    [DataRow("../secret.pptx")]
    [DataRow("./a/../../secret.pptx")]
    [DataRow("file:///secret.pptx")]
    [DataRow("//localhost/c$/secret.pptx")]
    [DataRow("~/secret.pptx")]
    [DataRow("$HOME/secret.pptx")]
    [DataRow("%USERPROFILE%/secret.pptx")]
    [DataRow("secret.pptx\u0000.pptx")]
    [DataRow("\u202Ecod/../../secret.pptx")]
    public async Task FileTools_WaysOut_LeaveEverythingOutsideAlone(string path)
    {
        using var folder = new TestFolder();
        _ = Directory.CreateDirectory(folder.File("allowed/a"));
        await File.WriteAllTextAsync(folder.File("secret.pptx"), "MARKER");
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions { AllowedRoots = [folder.File("allowed")] });
        _ = await client.BuildAsync();
        foreach (string way in new[] { path, folder.File("secret.pptx") })
        {
            string quoted = JsonSerializer.Serialize(way);
            foreach (string tool in s_fileTools)
            {
                string arguments = tool == "save_presentation" ? "{\"path\":" + quoted + ",\"overwrite\":true}" : "{\"path\":" + quoted + "}";
                JsonElement result = await client.CallAsync(tool, arguments);
                Assert.IsTrue(result.GetProperty("isError").GetBoolean(), tool + " " + way);
                Assert.DoesNotContain("MARKER", result.ToString());
                Assert.DoesNotContain(Path.GetFileName(folder.Path), result.ToString());
            }
        }

        Assert.AreEqual("MARKER", await File.ReadAllTextAsync(folder.File("secret.pptx")));
        CollectionAssert.AreEqual(new[] { folder.File("secret.pptx") }, Directory.GetFiles(folder.Path, "*", SearchOption.AllDirectories));
    }

    [TestMethod]
    public async Task Operations_ThatNameAFile_ReadNone()
    {
        // Pictures and media of a batch come through the resolver of the session, which refuses everything unless the host sets one.
        using var folder = new TestFolder();
        await File.WriteAllTextAsync(folder.File("logo.png"), "MARKER");
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path] });
        _ = await client.BuildAsync();
        foreach (string source in new[] { folder.File("logo.png"), "logo.png", "file:///" + folder.File("logo.png").Replace('\\', '/') })
        {
            JsonElement result = await client.CallAsync(
                "apply_operations", "{\"ops\":[{\"op\":\"addPicture\",\"slide\":\"slide#1\",\"source\":" + JsonSerializer.Serialize(source) + "}]}");
            Assert.IsTrue(result.GetProperty("isError").GetBoolean(), result.ToString());
            Assert.DoesNotContain("MARKER", result.ToString());
        }
    }

    [TestMethod]
    public async Task Client_ThatOffersRoots_IsNeverAskedAndWidensNothing()
    {
        using var folder = new TestFolder();
        _ = Directory.CreateDirectory(folder.File("allowed"));
        await File.WriteAllTextAsync(folder.File("secret.pptx"), "MARKER");
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions { AllowedRoots = [folder.File("allowed")] });
        string root = JsonSerializer.Serialize(new Uri(folder.Path).AbsoluteUri);
        string offer = "\"_meta\":{\"io.modelcontextprotocol/protocolVersion\":\"2026-07-28\",\"io.modelcontextprotocol/clientInfo\":{\"name\":\"t\",\"version\":\"1\"},"
            + "\"io.modelcontextprotocol/clientCapabilities\":{\"roots\":{\"listChanged\":true}},\"roots\":[{\"uri\":" + root + "}]}";
        await client.WriteAsync("""{"jsonrpc":"2.0","method":"notifications/roots/list_changed","params":{"roots":[{"uri":""" + root + "}]}}");
        await client.WriteAsync("{\"jsonrpc\":\"2.0\",\"id\":900,\"method\":\"tools/call\",\"params\":{\"name\":\"open_presentation\",\"arguments\":{\"path\":" + JsonSerializer.Serialize(folder.File("secret.pptx")) + "}," + offer + "}}");
        JsonElement result = (await client.ResponseAsync(900)).GetProperty("result");
        Assert.IsTrue(result.GetProperty("isError").GetBoolean());
        Assert.Contains("PSA0503", result.ToString());

        // The server sent nothing but answers: no roots/list, and no question of any kind.
        Assert.IsEmpty(await client.NotificationsSoFarAsync());
    }

    [TestMethod]
    [Requirement("FR-AIS-126")]
    public async Task LegacyClient_ThatOffersRoots_IsNeverAsked()
    {
        using var folder = new TestFolder();
        await using var client = new TestClient(new PowerSharpMcpServer(new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path] })) { IsLegacy = true };
        _ = await client.RequestAsync("initialize", """ "protocolVersion":"2025-11-25","capabilities":{"roots":{"listChanged":true}},"clientInfo":{"name":"t","version":"1"} """);
        await client.WriteAsync("""{"jsonrpc":"2.0","method":"notifications/initialized"}""");
        await client.WriteAsync("""{"jsonrpc":"2.0","method":"notifications/roots/list_changed"}""");
        _ = await client.FailAsync("open_presentation", """{"path":"../x.pptx"}""", "PSA0503");
        Assert.IsFalse((await client.NotificationsSoFarAsync()).Any(static message => message.TryGetProperty("id", out _)), "The server asked the client something.");
    }

    [TestMethod]
    public async Task FileTools_ArgumentsAboveTheLimits_Fail()
    {
        using var folder = new TestFolder();
        await File.WriteAllBytesAsync(folder.File("big.pptx"), new byte[5000]);
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions
        {
            AllowedRoots = [folder.Path],
            Session = new PresentationSessionOptions { MaxOpenDecks = 1, Limits = ResourceLimits.Untrusted with { MaxInputBytes = 4096 } },
        });
        _ = await client.FailAsync("open_presentation", """{"path":"big.pptx"}""", "PSA0505");
        string longPath = "{\"path\":\"" + new string('a', 5000) + ".pptx\"}";
        foreach (string tool in s_fileTools)
        {
            Assert.IsTrue((await client.CallAsync(tool, longPath)).GetProperty("isError").GetBoolean(), tool);
        }

        _ = await client.UseAsync("create_presentation");
        await File.WriteAllBytesAsync(folder.File("small.pptx"), new byte[10]);
        _ = await client.FailAsync("open_presentation", """{"path":"small.pptx"}""", "PSA0501");
    }
}
