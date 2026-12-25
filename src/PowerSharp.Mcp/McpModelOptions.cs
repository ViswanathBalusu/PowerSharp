// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.Extensions.AI;
using PowerSharp.Ai;
using PowerSharp.Primitives;

namespace PowerSharp.Mcp;

/// <summary>
/// The model of a <see cref="PowerSharpMcpServer"/> (FR-AIS-113). Tools that need a model run on it and are listed only when there is one. The server never asks the client for
/// its model: the prompts let that one do the same work with the other tools.
/// </summary>
/// <remarks>This version has no tool that needs a model yet, so the setting changes nothing so far.</remarks>
public sealed record McpModelOptions : OptionsBase
{
    /// <summary>Gets the client that calls the model. It belongs to the host, which disposes it after the server.</summary>
    public required IChatClient Client { get; init; }

    /// <summary>Gets the ID of the model, or <see langword="null"/> for the default of the client.</summary>
    public string? ModelId { get; init; }

    /// <summary>Gets what one call of a tool may spend.</summary>
    public AiBudget Budget { get; init; } = AiBudget.Default;

    /// <inheritdoc/>
    public override void Validate()
    {
        RequireNotNull(Client, nameof(Client));
        RequireNotNull(Budget, nameof(Budget));
        Budget.Validate();
        if (ModelId is not null && string.IsNullOrWhiteSpace(ModelId))
        {
            ThrowInvalid(nameof(ModelId), "ModelId must not be empty.");
        }
    }
}
