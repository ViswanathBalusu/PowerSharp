// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using PowerSharp.Mcp.Hosting;

namespace PowerSharp.Mcp.Protocol;

/// <summary>What <c>server/discover</c> and the legacy handshake say about the server (FR-AIS-110). The MCP Apps extension is named here when it exists.</summary>
internal static class Discovery
{
    /// <summary>The revision that the server implements.</summary>
    internal const string CurrentVersion = "2026-07-28";

    internal static McpServerOptions CreateOptions(McpServerInfo info)
    {
        return new McpServerOptions
        {
            ServerInfo = new Implementation { Name = info.Name, Title = info.Title, Version = info.Version },
            ServerInstructions = info.Instructions,
            Capabilities = new ServerCapabilities
            {
                Tools = new ToolsCapability { ListChanged = true },
                Prompts = new PromptsCapability { ListChanged = true },
                Resources = new ResourcesCapability { ListChanged = true, Subscribe = true },
                Extensions = new Dictionary<string, object> { [TaskMessages.Extension] = new JsonObject() },
            },
        };
    }
}
