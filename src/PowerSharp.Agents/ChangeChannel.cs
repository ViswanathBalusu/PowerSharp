// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Agents;

/// <summary>The door through which a request came in. The host sets it from the front end that calls it, never from what a client or a model sends (FR-AGT-051).</summary>
public enum ChangeChannel
{
    /// <summary>The typed API of <c>PowerSharp.Agents</c>.</summary>
    Api = 0,

    /// <summary>The web app, through the REST API of the agent server.</summary>
    Web = 1,

    /// <summary>The AG-UI adapter.</summary>
    AgUi = 2,

    /// <summary>The A2A adapter.</summary>
    A2A = 3,

    /// <summary>An MCP server that shows the decks of the host.</summary>
    Mcp = 4,
}
