// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Mcp.Apps;

/// <summary>
/// The tools whose results are shown with the deck viewer (FR-AIS-231). A tool names the viewer and is otherwise the same: its text and its structure are complete, so a host without MCP Apps loses nothing.
/// Every tool is there for the model; none is only for the viewer.
/// </summary>
internal static class ViewerToolMetadata
{
    private static readonly HashSet<string> s_tools = new(StringComparer.Ordinal)
    {
        "open_presentation",
        "create_presentation",
        "describe_presentation",
        "describe_slide",
        "render_slide",
        "render_contact_sheet",
        "apply_operations",
        "build_from_outline",
        "lint_presentation",
    };

    /// <summary>Gives the document that shows the result of a built-in tool, or <see langword="null"/>.</summary>
    internal static string? ViewOf(string tool)
    {
        return s_tools.Contains(tool) ? DeckViewerResource.Uri : null;
    }
}
