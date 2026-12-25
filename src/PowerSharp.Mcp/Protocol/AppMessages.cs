// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Nodes;
using PowerSharp.Mcp.Apps;

namespace PowerSharp.Mcp.Protocol;

/// <summary>The metadata of the MCP Apps extension, revision 2026-01-26 (FR-AIS-230, FR-AIS-231).</summary>
internal static class AppMessages
{
    private const string Key = "ui";

    /// <summary>What the server says of the extension: the kind of document that it has.</summary>
    internal static JsonObject Capability()
    {
        return new JsonObject { ["mimeTypes"] = new JsonArray(DeckViewerResource.MediaType) };
    }

    /// <summary>The metadata of a tool: the document that shows its result.</summary>
    internal static JsonObject? MetaOf(string? view)
    {
        return view is null ? null : new JsonObject { [Key] = new JsonObject { ["resourceUri"] = view } };
    }

    /// <summary>The metadata of a document: it loads nothing from another domain, and it asks for no permission of the device.</summary>
    internal static JsonObject? MetaOf(bool isApp)
    {
        return isApp
            ? new JsonObject
            {
                [Key] = new JsonObject
                {
                    ["csp"] = new JsonObject
                    {
                        ["connectDomains"] = new JsonArray(),
                        ["resourceDomains"] = new JsonArray(),
                        ["frameDomains"] = new JsonArray(),
                        ["baseUriDomains"] = new JsonArray(),
                    },
                },
            }
            : null;
    }
}
