// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using PowerSharp.Mcp.Hosting;

namespace PowerSharp.Mcp.Protocol;

/// <summary>What <c>server/discover</c> and the legacy handshake say about the server (FR-AIS-110). The Tasks and MCP Apps extensions are named here when they exist.</summary>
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
            },
        };
    }
}
