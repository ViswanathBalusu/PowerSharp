// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Pipelines;
using System.Text;
using System.Text.Json;
using PowerSharp.Mcp.Hosting;

namespace PowerSharp.Mcp.Tests;

/// <summary>An application without PowerSharp, to test the protocol alone.</summary>
internal sealed class FakeApplication : IMcpApplication
{
    private static readonly McpCache s_cache = new(TimeSpan.FromSeconds(5), IsPublic: true);

    public McpServerInfo Info { get; } = new("fake", "Fake", "1.0", Description: null, "None.", AcceptLegacyClients: true);

    internal McpFailureException? Failure { get; init; }

    public ValueTask<McpPage<McpTool>> ListToolsAsync(McpCaller caller, string? cursor, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(new McpPage<McpTool>([], null, s_cache));
    }

    public ValueTask<McpToolResult> CallToolAsync(McpCaller caller, string name, IEnumerable<KeyValuePair<string, JsonElement>> arguments, CancellationToken cancellationToken)
    {
        return Failure is null ? ValueTask.FromResult(new McpToolResult("{}")) : throw Failure;
    }

    public McpTask GetTask(McpCaller caller, string id)
    {
        throw new McpFailureException(McpFailureKind.InvalidParameters, "Unknown task.");
    }

    public void CancelTask(McpCaller caller, string id)
    {
        _ = GetTask(caller, id);
    }

    public ValueTask<McpPage<McpPrompt>> ListPromptsAsync(McpCaller caller, string? cursor, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(new McpPage<McpPrompt>([], null, s_cache));
    }

    public ValueTask<string> GetPromptAsync(McpCaller caller, string name, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(string.Empty);
    }

    public ValueTask<McpPage<McpResource>> ListResourcesAsync(McpCaller caller, string? cursor, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(new McpPage<McpResource>([], null, s_cache));
    }

    public ValueTask<McpPage<McpResource>> ListResourceTemplatesAsync(McpCaller caller, string? cursor, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(new McpPage<McpResource>([], null, s_cache));
    }

    public ValueTask<McpResourceContent> ReadResourceAsync(McpCaller caller, string uri, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(new McpResourceContent(uri, "text/plain", string.Empty, default, s_cache));
    }

    public ValueTask<McpSubscription> SubscribeAsync(McpCaller caller, McpSubscriptionFilter filter, Action<McpChange> notify, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(new McpSubscription(filter, []));
    }
}

/// <summary>The SDK core with a fake application, for one request.</summary>
internal sealed class FakeServer(FakeApplication application) : IAsyncDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private readonly Pipe _input = new();
    private readonly Pipe _output = new();
    private Task? _run;

    public async ValueTask DisposeAsync()
    {
        await _input.Writer.CompleteAsync();
        await (_run ?? Task.CompletedTask).WaitAsync(TimeSpan.FromSeconds(60));
        _stop.Dispose();
    }

    internal async Task<JsonElement> RequestAsync(string method, string parameters)
    {
        _run = new SdkServerCore().RunAsync(application, "someone", _input.Reader.AsStream(), _output.Writer.AsStream(), _stop.Token);
        _ = await _input.Writer.WriteAsync(Encoding.UTF8.GetBytes("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"" + method + "\",\"params\":{" + parameters + "," + TestClient.Meta + "}}\n"));
        using var reader = new StreamReader(_output.Reader.AsStream());
        return JsonElement.Parse((await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(60)))!);
    }
}
