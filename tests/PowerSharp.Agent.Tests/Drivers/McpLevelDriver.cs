// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Pipelines;
using System.Text.Json;
using Microsoft.Extensions.AI;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using PowerSharp.Agent.Scenarios;
using PowerSharp.Agent.Tests.Scenarios;
using PowerSharp.Agent.Tests.Suite;
using PowerSharp.Ai;
using PowerSharp.Ai.TestKit;
using PowerSharp.Mcp;

namespace PowerSharp.Agent.Tests.Drivers;

/// <summary>
/// The driver of the MCP level (T36.10.01, FR-TST-412): the server runs in this process and talks to a client over two pipes, as it does over standard input and output. The scripted model gets the
/// tools that the server lists, and each of its calls is a message to the server. The server has the same model for the tools that need one, so the script has their answers between its own turns.
/// </summary>
internal sealed class McpLevelDriver : IAgentLevelDriver
{
    // Only for a server that hangs: the clock of the test run ends everything else.
    private static readonly TimeSpan s_patience = TimeSpan.FromSeconds(60);

    public AgentScenarioLevel Level => AgentScenarioLevel.Mcp;

    /// <summary>Gets the names of the tools that the server listed in the last run.</summary>
    internal IReadOnlyList<string> ListedTools { get; private set; } = [];

    public Task<AgentLevelRun> RunAsync(AgentScenario scenario, byte[]? corpusDeck)
    {
        return ToolLevelDriver.RunAsync(scenario, corpusDeck, async (session, defects) =>
        {
            using ScriptedChatClient model = scenario.Turns!.CreateClient();
            using var server = new PowerSharpMcpServer(new PowerSharpMcpServerOptions
            {
                Sessions = new OneSession(session),
                Tools = new ToolsetOptions { UnexpectedError = (exception, _) => defects.Add(exception.ToString()) },
                Model = new McpModelOptions { Client = model },
            });
            await ServeAsync(server, scenario, model).ConfigureAwait(false);
        });
    }

    private async Task ServeAsync(PowerSharpMcpServer server, AgentScenario scenario, ScriptedChatClient model)
    {
        var input = new Pipe();
        var output = new Pipe();
        using var stop = new CancellationTokenSource();
        Task serving = server.RunAsync(input.Reader.AsStream(), output.Writer.AsStream(), PowerSharpMcpServer.LocalPrincipal, stop.Token);
        try
        {
            var transport = new StreamClientTransport(input.Writer.AsStream(), output.Reader.AsStream());
            McpClient client = await McpClient.CreateAsync(transport, cancellationToken: stop.Token).WaitAsync(s_patience, stop.Token).ConfigureAwait(false);
            await using (client.ConfigureAwait(false))
            {
                IList<McpClientTool> tools = await client.ListToolsAsync(cancellationToken: stop.Token).AsTask().WaitAsync(s_patience, stop.Token).ConfigureAwait(false);
                ListedTools = [.. tools.Select(static tool => tool.Name)];
                await ToolLevelDriver.ConverseAsync(scenario, model, [.. tools.Select(static tool => new RemoteTool(tool))]).ConfigureAwait(false);
            }

            // The end of its input is what ends a server on standard input and output.
            await input.Writer.CompleteAsync().ConfigureAwait(false);
            await serving.WaitAsync(s_patience, stop.Token).ConfigureAwait(false);
        }
        finally
        {
            await stop.CancelAsync().ConfigureAwait(false);
        }
    }

    // The model reads the text of an answer, as it does at the tool level, and not the message around it.
    private sealed class RemoteTool(McpClientTool tool) : DelegatingAIFunction(tool)
    {
        protected override async ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
        {
            CallToolResult result = await tool.CallAsync(new Dictionary<string, object?>(arguments), cancellationToken: cancellationToken).AsTask().WaitAsync(s_patience, cancellationToken).ConfigureAwait(false);
            string text = string.Concat(result.Content.OfType<TextContentBlock>().Select(static block => block.Text));
            if (result.Content.All(static block => block is TextContentBlock))
            {
                return text.StartsWith('{') ? JsonElement.Parse(text) : text;
            }

            return result.Content.Select(static block => block.ToAIContent()).ToList();
        }
    }

    private sealed class OneSession(PresentationSession session) : IPresentationSessionProvider
    {
        public ValueTask<PresentationSession> GetSessionAsync(string principal, CancellationToken cancellationToken)
        {
            return ValueTask.FromResult(session);
        }
    }
}
