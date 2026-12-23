// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Pipelines;
using System.Text;
using System.Text.Json;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.Ai;

namespace PowerSharp.Mcp.Tests;

/// <summary>A client that writes the JSON-RPC lines itself, over pipes in memory, so that the tests see the messages and not what an SDK makes of them.</summary>
internal sealed class TestClient : IAsyncDisposable
{
    internal const string Outline = """
        {"title":"Plan 2027","slides":[
          {"kind":"title","title":"Plan 2027","subtitle":"Draft"},
          {"kind":"bullets","title":"Goals","bullets":[{"text":"Grow in the North"},{"text":"Learn faster"}],"notes":"Speak slowly."}]}
        """;

    private const string Slides =
        """{"op":"addSlide","layout":{"hint":"title"},"placeholders":{"title":"Plan 2027","subtitle":"Draft"}},{"op":"addSlide","layout":{"hint":"bullets"},"placeholders":{"title":"Goals","body":"Grow in the North\nLearn faster"},"notes":"Speak slowly."}""";

    internal const string Meta =
        """ "_meta":{"io.modelcontextprotocol/protocolVersion":"2026-07-28","io.modelcontextprotocol/clientInfo":{"name":"test","version":"1"},"io.modelcontextprotocol/clientCapabilities":{}} """;

    private static readonly TimeSpan s_patience = TimeSpan.FromSeconds(60);

    // The deck of the outline, built once.
    private static readonly Lazy<Task<byte[]>> s_deck = new(SaveAsync);

    private readonly Pipe _input = new();
    private readonly Pipe _output = new();
    private readonly PowerSharpMcpServer? _owned;
    private readonly CancellationTokenSource _stop = new();
    private readonly StreamReader _reader;
    private readonly List<JsonElement> _waiting = [];
    private readonly Task _run;
    private int _id;

    internal TestClient(PowerSharpMcpServer server, bool owns = true, string principal = PowerSharpMcpServer.LocalPrincipal)
    {
        _owned = owns ? server : null;
        _reader = new StreamReader(_output.Reader.AsStream(), Encoding.UTF8);
        _run = RunAsync(server, principal);
    }

    /// <summary>Gets whether requests go without the metadata of revision 2026-07-28.</summary>
    internal bool IsLegacy { get; init; }

    /// <summary>Gets the capabilities that each request declares, as JSON.</summary>
    internal string Capabilities { get; init; } = "{}";

    internal static TestClient Create(PowerSharpMcpServerOptions? options = null)
    {
        return new TestClient(new PowerSharpMcpServer(options));
    }

    public async ValueTask DisposeAsync()
    {
        await _input.Writer.CompleteAsync();
        try
        {
            await _run.WaitAsync(s_patience);
        }
        finally
        {
            await _stop.CancelAsync();
            _stop.Dispose();
            _reader.Dispose();
            _owned?.Dispose();
        }
    }

    internal async Task WriteAsync(string line)
    {
        _ = await _input.Writer.WriteAsync(Encoding.UTF8.GetBytes(line + "\n"));
    }

    internal async Task<int> SendAsync(string method, string parameters = "")
    {
        int id = ++_id;
        string meta = Meta.Replace("Capabilities\":{}", "Capabilities\":" + Capabilities, StringComparison.Ordinal);
        string body = IsLegacy ? parameters : parameters.Length == 0 ? meta : parameters + "," + meta;
        await WriteAsync("{\"jsonrpc\":\"2.0\",\"id\":" + id.ToString(CultureInfo.InvariantCulture) + ",\"method\":\"" + method + "\",\"params\":{" + body + "}}");
        return id;
    }

    /// <summary>Reads until a message fits, and keeps the others in their order.</summary>
    internal async Task<JsonElement> ReadAsync(Func<JsonElement, bool> fits)
    {
        int index = _waiting.FindIndex(item => fits(item));
        if (index >= 0)
        {
            JsonElement found = _waiting[index];
            _waiting.RemoveAt(index);
            return found;
        }

        while (true)
        {
            string line = await _reader.ReadLineAsync().WaitAsync(s_patience) ?? throw new InvalidOperationException("The server ended.");
            var message = JsonElement.Parse(line, new JsonDocumentOptions { MaxDepth = 1024 });
            Assert.AreEqual("2.0", message.GetProperty("jsonrpc").GetString());
            if (fits(message))
            {
                return message;
            }

            _waiting.Add(message);
        }
    }

    internal Task<JsonElement> ResponseAsync(int id)
    {
        return ReadAsync(message => message.TryGetProperty("id", out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.GetInt32() == id && !message.TryGetProperty("method", out _));
    }

    /// <summary>Tells whether an answer that nobody asked for has arrived so far.</summary>
    internal bool HasResponse(int id)
    {
        return _waiting.Exists(message => message.TryGetProperty("id", out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.GetInt32() == id);
    }

    internal Task<JsonElement> NotificationAsync(string method)
    {
        return ReadAsync(message => message.TryGetProperty("method", out JsonElement value) && value.ValueEquals(method));
    }

    /// <summary>Gives the notifications that arrived before the answer to a further request.</summary>
    internal async Task<JsonElement[]> NotificationsSoFarAsync()
    {
        _ = await RequestAsync("tools/list");
        JsonElement[] found = [.. _waiting.Where(static message => message.TryGetProperty("method", out _))];
        _ = _waiting.RemoveAll(static message => message.TryGetProperty("method", out _));
        return found;
    }

    internal async Task<JsonElement> RequestAsync(string method, string parameters = "")
    {
        JsonElement response = await ResponseAsync(await SendAsync(method, parameters));
        Assert.IsTrue(response.TryGetProperty("result", out JsonElement result), response.ToString());
        return result;
    }

    internal async Task<JsonElement> ErrorAsync(string method, string parameters, int code)
    {
        JsonElement response = await ResponseAsync(await SendAsync(method, parameters));
        Assert.IsTrue(response.TryGetProperty("error", out JsonElement error), response.ToString());
        Assert.AreEqual(code, error.GetProperty("code").GetInt32(), response.ToString());
        return error;
    }

    /// <summary>Calls a tool and gives the whole result.</summary>
    internal Task<JsonElement> CallAsync(string tool, string arguments = "{}")
    {
        return RequestAsync("tools/call", "\"name\":\"" + tool + "\",\"arguments\":" + arguments);
    }

    /// <summary>Calls a tool that must succeed and gives its structured content.</summary>
    internal async Task<JsonElement> UseAsync(string tool, string arguments = "{}")
    {
        JsonElement result = await CallAsync(tool, arguments);
        Assert.IsFalse(result.TryGetProperty("isError", out JsonElement failed) && failed.GetBoolean(), result.ToString());
        return result.GetProperty("structuredContent");
    }

    /// <summary>Calls a tool that must fail with a code and gives the error of the text form.</summary>
    internal async Task<JsonElement> FailAsync(string tool, string arguments, string code)
    {
        JsonElement result = await CallAsync(tool, arguments);
        Assert.IsTrue(result.TryGetProperty("isError", out JsonElement failed) && failed.GetBoolean(), result.ToString());
        Assert.IsFalse(result.TryGetProperty("structuredContent", out _), "An error does not have the form of the output schema.");
        JsonElement error = JsonElement.Parse(TextOf(result)).GetProperty("error");
        Assert.AreEqual(code, error.GetProperty("code").GetString(), result.ToString());
        return error;
    }

    internal static string TextOf(JsonElement result)
    {
        return result.GetProperty("content").EnumerateArray().Single(static item => item.GetProperty("type").ValueEquals("text")).GetProperty("text").GetString()!;
    }

    /// <summary>Makes a deck of two slides and gives its handle.</summary>
    internal async Task<string> BuildAsync()
    {
        // The slides of the outline, without the search for a layout that fits, which is most of the work of build_from_outline.
        string deck = (await UseAsync("create_presentation", """{"name":"Plan 2027"}""")).GetProperty("deck").GetString()!;
        _ = await UseAsync("apply_operations", "{\"deck\":\"" + deck + "\",\"ops\":[" + Slides + "]}");
        return deck;
    }

    internal static async Task<DeckHandle> BuildAsync(PresentationSession session)
    {
        return await session.OpenAsync(new MemoryStream(await s_deck.Value, writable: false), "Plan 2027");
    }

    private static async Task<byte[]> SaveAsync()
    {
        using var session = new PresentationSession();
        DeckHandle deck = (await session.BuildAsync(DeckOutline.FromJson(Outline))).Deck!.Value;
        using var stream = new MemoryStream();
        await session.SaveAsync(deck, stream, DocumentFormat.Pptx);
        return stream.ToArray();
    }

    private async Task RunAsync(PowerSharpMcpServer server, string principal)
    {
        try
        {
            await server.RunAsync(_input.Reader.AsStream(), _output.Writer.AsStream(), principal, _stop.Token);
        }
        finally
        {
            await _output.Writer.CompleteAsync();
        }
    }
}

/// <summary>A new directory for the files of a test.</summary>
internal sealed class TestFolder : IDisposable
{
    internal TestFolder()
    {
        Path = Directory.CreateTempSubdirectory("powersharp-mcp-").FullName;
    }

    internal string Path { get; }

    public void Dispose()
    {
        Directory.Delete(Path, recursive: true);
    }

    internal string File(string name)
    {
        return System.IO.Path.Join(Path, name);
    }
}
