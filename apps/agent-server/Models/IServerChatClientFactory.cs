// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.Extensions.AI;
using PowerSharp.Agents;

namespace PowerSharp.AgentServer.Models;

/// <summary>
/// Makes the client of the model for each run (FR-AGT-359). Whoever builds a server of their own registers another one in the services of
/// <see cref="AgentServerApplication.Build"/>, for a service with another format or to choose the model by the principal.
/// </summary>
public interface IServerChatClientFactory
{
    /// <summary>Gets the name of the model that people see (FR-AGT-513).</summary>
    string DisplayName { get; }

    /// <summary>Gives the client for a run. The host does not dispose it, so one client can serve all runs.</summary>
    /// <param name="run">The run.</param>
    /// <returns>The client.</returns>
    IChatClient CreateClient(RunContext run);
}

/// <summary>Gives the built-in client for the model of the configuration.</summary>
internal sealed class ConfiguredChatClientFactory(ModelOptions model, HttpMessageHandler? handler = null) : IServerChatClientFactory, IDisposable
{
    private readonly OpenAiCompatibleChatClient _client = new(model, handler);

    public string DisplayName => model.DisplayName ?? model.Name;

    public IChatClient CreateClient(RunContext run)
    {
        return _client;
    }

    public void Dispose()
    {
        _client.Dispose();
    }
}
