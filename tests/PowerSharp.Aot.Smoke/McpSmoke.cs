// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Pipelines;
using System.Text;
using System.Text.Json;
using PowerSharp.Mcp;
using PowerSharp.Smoke.Scenarios;

namespace PowerSharp.Aot.Smoke;

/// <summary>The MCP step of the NativeAOT smoke app (T39.02.01, decision D-012): the server and the SDK below it work over streams without reflection.</summary>
internal static class McpSmoke
{
    private const string Meta =
        "\"_meta\":{\"io.modelcontextprotocol/protocolVersion\":\"2026-07-28\",\"io.modelcontextprotocol/clientInfo\":{\"name\":\"smoke\",\"version\":\"1\"},\"io.modelcontextprotocol/clientCapabilities\":{}}";

    public static bool Run(ISmokeHost host)
    {
        return RunAsync(host).GetAwaiter().GetResult();
    }

    private static async Task<bool> RunAsync(ISmokeHost host)
    {
        (string Method, string Parameters)[] requests =
        [
            ("server/discover", string.Empty),
            ("tools/list", string.Empty),
            ("tools/call", "\"name\":\"create_presentation\",\"arguments\":{\"name\":\"Smoke\"},"),
            ("tools/call", "\"name\":\"save_presentation\",\"arguments\":{\"path\":\"mcp.pptx\"},"),
            ("tools/call", "\"name\":\"open_presentation\",\"arguments\":{\"path\":\"mcp.pptx\"},"),
            ("resources/templates/list", string.Empty),
            ("resources/read", "\"uri\":\"powersharp://schemas/deck-view\","),
            ("prompts/list", string.Empty),
            ("prompts/get", "\"name\":\"review_deck\","),
        ];
        var input = new Pipe();
        var output = new Pipe();
        using var server = new PowerSharpMcpServer(new PowerSharpMcpServerOptions { AllowedRoots = [Path.GetFullPath(host.TemporaryDirectory)] });
        Task run = server.RunAsync(input.Reader.AsStream(), output.Writer.AsStream());
        using var reader = new StreamReader(output.Reader.AsStream(), Encoding.UTF8);
        for (int i = 0; i < requests.Length; i++)
        {
            (string method, string parameters) = requests[i];
            string line = string.Create(CultureInfo.InvariantCulture, $"{{\"jsonrpc\":\"2.0\",\"id\":{i},\"method\":\"{method}\",\"params\":{{{parameters}{Meta}}}}}\n");
            _ = await input.Writer.WriteAsync(Encoding.UTF8.GetBytes(line)).ConfigureAwait(false);
            string answer = await reader.ReadLineAsync().ConfigureAwait(false) ?? string.Empty;
            host.WriteLine(string.Create(CultureInfo.InvariantCulture, $"mcp {method}: {answer.Length} characters"));
            if (!JsonElement.Parse(answer).TryGetProperty("result", out JsonElement result) || result.TryGetProperty("isError", out _))
            {
                host.WriteLine(answer);
                return false;
            }
        }

        await input.Writer.CompleteAsync().ConfigureAwait(false);
        await run.ConfigureAwait(false);
        return true;
    }
}
