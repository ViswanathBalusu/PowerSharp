// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using PowerSharp.Smoke.Scenarios;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Smoke;

/// <summary>The client against the recorded conversation of <c>Fixtures/discover-and-list.txt</c> and against servers that break the framing (T02.04.07, FR-PLT-063).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PLT-063")]
public sealed class StdioMcpClientTests
{
    [TestMethod]
    public void Conversation_SendsTheRecordedLines_AndAcceptsTheRecordedAnswers()
    {
        (string sent, string received) = Recording();
        using var input = new MemoryStream();
        using StdioMcpClient client = Client(input, received);

        BinarySmoke.CheckServer(client.RequestAsync("server/discover").Result);
        BinarySmoke.CheckTools(BinarySmoke.Tools(client));

        Assert.AreEqual(sent, Encoding.UTF8.GetString(input.ToArray()));
        Assert.AreEqual(string.Empty, client.EndAsync().Result);
    }

    [TestMethod]
    public async Task Notifications_BeforeTheAnswer_ArePassedOver()
    {
        using var input = new MemoryStream();
        using StdioMcpClient client = Client(input, """{"jsonrpc":"2.0","method":"notifications/message","params":{}}""" + "\n" + """{"jsonrpc":"2.0","id":1,"result":{"text":"Grüße"}}""" + "\n");

        Assert.AreEqual("Grüße", (await client.RequestAsync("x")).GetProperty("text").GetString());
    }

    [TestMethod]
    public async Task Pages_AreAllRead()
    {
        using var input = new MemoryStream();
        using StdioMcpClient client = Client(input, """{"jsonrpc":"2.0","id":1,"result":{"tools":[{"name":"a"}],"nextCursor":"p\"2"}}""" + "\n" + """{"jsonrpc":"2.0","id":2,"result":{"tools":[{"name":"b"}]}}""" + "\n");

        Assert.AreEqual("a b", string.Join(' ', BinarySmoke.Tools(client)));
        string second = Encoding.UTF8.GetString(input.ToArray()).Split('\n')[1];
        Assert.AreEqual("p\"2", JsonElement.Parse(second).GetProperty("params").GetProperty("cursor").GetString());
        await client.EndAsync();
    }

    [TestMethod]
    [DataRow("Listening on standard input\n", "no JSON")]
    [DataRow("\n", "no JSON")]
    [DataRow("[]\n", "no message of JSON-RPC 2.0")]
    [DataRow("{\"id\":1,\"result\":{}}\n", "no message of JSON-RPC 2.0")]
    [DataRow("{\"jsonrpc\":\"2.0\",\"id\":2,\"result\":{}}\n", "does not have its id")]
    [DataRow("{\"jsonrpc\":\"2.0\",\"id\":1,\"error\":{\"code\":-32601,\"message\":\"no\"}}\n", "x failed")]
    [DataRow("{\"jsonrpc\":\"2.0\",\n\"id\":1,\"result\":{}}\n", "no JSON")]
    [DataRow("\uFEFF{\"jsonrpc\":\"2.0\",\"id\":1,\"result\":{}}\n", "no JSON")]
    [DataRow("", "closed its output")]
    public async Task Output_ThatIsNoAnswer_IsAnError(string output, string expected)
    {
        using var input = new MemoryStream();
        using StdioMcpClient client = Client(input, output);

        InvalidDataException exception = await Assert.ThrowsExactlyAsync<InvalidDataException>(() => client.RequestAsync("x"));

        Assert.Contains(expected, exception.Message);
    }

    [TestMethod]
    public void Checks_RefuseAnotherServer()
    {
        const string Other = """{"supportedVersions":["2026-07-28"],"_meta":{"io.modelcontextprotocol/serverInfo":{"name":"other"}}}""";
        const string Old = """{"supportedVersions":["2025-11-25"],"_meta":{"io.modelcontextprotocol/serverInfo":{"name":"powersharp"}}}""";

        Assert.ThrowsExactly<SmokeFailureException>(() => BinarySmoke.CheckServer(JsonElement.Parse(Other)));
        Assert.ThrowsExactly<SmokeFailureException>(() => BinarySmoke.CheckServer(JsonElement.Parse(Old)));
        Assert.ThrowsExactly<SmokeFailureException>(() => BinarySmoke.CheckTools(["describe_presentation"]));
    }

    private static StdioMcpClient Client(Stream input, string output)
    {
        return new StdioMcpClient(input, new MemoryStream(Encoding.UTF8.GetBytes(output)), TimeSpan.FromSeconds(5));
    }

    private static (string Sent, string Received) Recording()
    {
        using Stream file = typeof(StdioMcpClientTests).Assembly.GetManifestResourceStream("discover-and-list.txt")!;
        using var reader = new StreamReader(file, Encoding.UTF8);
        string[] lines = reader.ReadToEnd().Split('\n');
        return (Side("> "), Side("< "));

        string Side(string mark)
        {
            return string.Concat(lines.Where(line => line.StartsWith(mark, StringComparison.Ordinal)).Select(line => line[mark.Length..].TrimEnd('\r') + "\n"));
        }
    }
}
