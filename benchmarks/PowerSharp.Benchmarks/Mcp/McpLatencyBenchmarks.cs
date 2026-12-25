// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Pipelines;
using System.Text;
using System.Text.Json;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.CorpusGen;
using PowerSharp.Mcp;
using PowerSharp.Shapes;

namespace PowerSharp.Benchmarks.Mcp;

/// <summary>
/// T35.06.04: MCP latency over pipes in memory, so without transport time (NFR-NFR-088). The memory of a session (NFR-NFR-089) is a retained
/// size, which the harness does not record; it is not measured here.
/// </summary>
internal static class McpLatencyBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        var deck = Input.Deck(SizeClass.M);
        yield return Call(deck, "mcp.tools_list", static session => _ = session.Request("tools/list", ""), open: false);
        // T39.22.01: an in-process describe_slide after the deck is open (NFR-AIS-001: under 50 ms).
        yield return Call(deck, "mcp.describe_slide.M", static session => _ = session.Tool("describe_slide", "{\"slide\":\"slide#1\"}"), budgets: ["NFR-NFR-088", "NFR-AIS-001"]);
        yield return Call(deck, "mcp.apply_operations10.M", static session => _ = session.Tool("apply_operations", "{\"ops\":[" + session.Operations + "]}"));
        yield return Call(deck, "mcp.render_slide.M", static session => _ = session.Tool("render_slide", "{\"slide\":\"slide#1\"}"));
        yield return new Case<Session>(
            () => deck.Describe("mcp.open_presentation.M", "agent", "NFR-NFR-088"),
            () => new Session(deck.Bytes, open: false),
            static session => session.Opened = session.Tool("open_presentation", "{\"path\":\"deck.pptx\"}").GetProperty("structuredContent").GetProperty("deck").GetString(),
            after: static session => _ = session.Tool("close_presentation", "{\"deck\":\"" + session.Opened + "\"}"));
    }

    private static Case<Session> Call(Input deck, string id, Action<Session> call, bool open = true, string[]? budgets = null)
    {
        return new Case<Session>(
            () => deck.Describe(id, "agent", budgets ?? ["NFR-NFR-088"]),
            () => new Session(deck.Bytes, open),
            call);
    }

    /// <summary>A server with a client that writes the JSON-RPC lines of revision 2026-07-28 over pipes.</summary>
    private sealed class Session : IDisposable
    {
        private const string Meta =
            "\"_meta\":{\"io.modelcontextprotocol/protocolVersion\":\"2026-07-28\",\"io.modelcontextprotocol/clientInfo\":{\"name\":\"bench\",\"version\":\"1\"},\"io.modelcontextprotocol/clientCapabilities\":{}}";

        private readonly Pipe _input = new();
        private readonly Pipe _output = new();
        private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("powersharp-bench-");
        private readonly PowerSharpMcpServer _server;
        private readonly StreamReader _reader;
        private readonly Task _run;
        private int _id;

        public Session(byte[] deck, bool open)
        {
            File.WriteAllBytes(Path.Combine(_folder.FullName, "deck.pptx"), deck);
            _server = new PowerSharpMcpServer(new PowerSharpMcpServerOptions { AllowedRoots = [_folder.FullName] });
            _reader = new StreamReader(_output.Reader.AsStream(), Encoding.UTF8);
            _run = Task.Run(() => _server.RunAsync(_input.Reader.AsStream(), _output.Writer.AsStream()));
            if (!open)
            {
                return;
            }

            _ = Tool("open_presentation", "{\"path\":\"deck.pptx\"}");
            using var presentation = Presentation.Load(deck);
            Operations = string.Join(',', Enumerable.Range(0, 10).Select(i =>
            {
                Slide slide = presentation.Slides[i];
                uint shape = slide.Shapes.Shapes.OfType<AutoShape>().First().Id;
                return string.Create(CultureInfo.InvariantCulture, $"{{\"op\":\"setText\",\"target\":\"slide:{slide.Id}/shape:{shape}\",\"text\":\"edited {i}\"}}");
            }));
        }

        public string Operations { get; } = "";

        public string? Opened { get; set; }

        public JsonElement Tool(string name, string arguments)
        {
            JsonElement result = Request("tools/call", "\"name\":\"" + name + "\",\"arguments\":" + arguments);
            return result.TryGetProperty("isError", out JsonElement failed) && failed.GetBoolean()
                ? throw new InvalidOperationException(name + " failed: " + result)
                : result;
        }

        public JsonElement Request(string method, string parameters)
        {
            int id = ++_id;
            string body = parameters.Length == 0 ? Meta : parameters + "," + Meta;
            string line = "{\"jsonrpc\":\"2.0\",\"id\":" + id.ToString(CultureInfo.InvariantCulture) + ",\"method\":\"" + method + "\",\"params\":{" + body + "}}\n";
            _ = _input.Writer.WriteAsync(Encoding.UTF8.GetBytes(line)).AsTask().GetAwaiter().GetResult();
            while (true)
            {
                string reply = _reader.ReadLine() ?? throw new InvalidOperationException("The server ended.");
                var message = JsonElement.Parse(reply, new JsonDocumentOptions { MaxDepth = 1024 });
                if (message.TryGetProperty("id", out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.GetInt32() == id && !message.TryGetProperty("method", out _))
                {
                    return message.TryGetProperty("result", out JsonElement result) ? result : throw new InvalidOperationException(reply);
                }
            }
        }

        public void Dispose()
        {
            _input.Writer.Complete();
            _ = _run.Wait(TimeSpan.FromSeconds(30));
            _server.Dispose();
            _reader.Dispose();
            _folder.Delete(recursive: true);
        }
    }
}
