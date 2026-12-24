// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using Microsoft.Extensions.AI;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.TestKit;

/// <summary>
/// An <see cref="AgentHost"/> whose model is a script, whose IDs count and whose clock moves only when the test says so (TR-AGT-001). Nothing in it uses the network, a
/// real model or real time.
/// </summary>
public sealed class AgentTestHost : IAsyncDisposable
{
    private readonly ConcurrentQueue<Exception> _failures = new();

    /// <summary>Makes a host.</summary>
    /// <param name="script">What the model answers, call after call, over all runs of the host.</param>
    /// <param name="configure">Changes the settings, or <see langword="null"/>.</param>
    public AgentTestHost(ChatScript script, Func<AgentHostOptions, AgentHostOptions>? configure = null)
        : this((script ?? throw new ArgumentNullException(nameof(script))).CreateClient(), null, configure)
    {
    }

    /// <summary>Makes a host with a chat client that is no script.</summary>
    /// <param name="client">The chat client.</param>
    /// <param name="configure">Changes the settings, or <see langword="null"/>.</param>
    public AgentTestHost(IChatClient client, Func<AgentHostOptions, AgentHostOptions>? configure = null)
        : this(client as ScriptedChatClient ?? new ChatScript().CreateClient(), client, configure)
    {
    }

    private AgentTestHost(ScriptedChatClient script, IChatClient? client, Func<AgentHostOptions, AgentHostOptions>? configure)
    {
        Client = script;
        var options = new AgentHostOptions
        {
            ChatClientFactory = _ => client ?? script,
            TimeProvider = Clock,
            IdSource = new FixedIdSource(),
            RunFailure = (_, exception) => _failures.Enqueue(exception),
        };
        Host = new AgentHost(configure?.Invoke(options) ?? options);
    }

    /// <summary>Gets the host.</summary>
    public AgentHost Host { get; }

    /// <summary>Gets the clock of the host. It stands still until a test advances it.</summary>
    public TestClock Clock { get; } = new();

    /// <summary>Gets the scripted model, with the requests that it got.</summary>
    public ScriptedChatClient Client { get; }

    /// <summary>Gets what the operator was told of failed runs. An answer of the script that did not fit the request is among them.</summary>
    public IReadOnlyCollection<Exception> Failures => _failures;

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        return Host.DisposeAsync();
    }
}
