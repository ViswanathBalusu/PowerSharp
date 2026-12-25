// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Text;
using PowerSharp.Mcp.Hosting;
using PowerSharp.Mcp.Server;

namespace PowerSharp.Mcp.Apps;

/// <summary>
/// The deck viewer of MCP Apps (FR-AIS-230, FR-AIS-232): one HTML document that a host shows beside the result of a tool. It is built from apps/web/src/viewer and committed next to this file; no .NET project
/// runs npm, so the <c>web</c> workflow compares it with a fresh build.
/// </summary>
internal static class DeckViewerResource
{
    internal const string Uri = "ui://powersharp/deck-viewer";

    /// <summary>The media type of a document that a host shows as an app.</summary>
    internal const string MediaType = "text/html;profile=mcp-app";

    /// <summary>The name of the extension.</summary>
    internal const string Extension = "io.modelcontextprotocol/ui";

    private const string FileName = "deck-viewer.html";
    private const string VersionLabel = "Build version: ";

    private static readonly Lazy<string> s_document = new(Load);

    /// <summary>Gets the document.</summary>
    internal static string Document => s_document.Value;

    /// <summary>Gets the version that the build wrote into the comment at the top of the document.</summary>
    internal static string BuildVersion => VersionOf(Document);

    /// <summary>Gets the entry of the list of resources.</summary>
    internal static McpResource Resource => new(
        Uri,
        "deck_viewer",
        "Deck viewer",
        "Shows the slides of a deck, what the check of the deck found and what the last call changed, in a host that supports MCP Apps. Build " + BuildVersion + ".",
        MediaType,
        Catalog.IconOfTool("render_slide"))
    { IsApp = true };

    internal static McpResourceContent Content => new(Uri, MediaType, Document, default, CacheMetadata.Shared) { IsApp = true };

    /// <summary>Reads the build version from the comment at the top of a document.</summary>
    /// <exception cref="InvalidDataException">The document is not one that the build wrote.</exception>
    internal static string VersionOf(string document)
    {
        int end = document.IndexOf("-->", StringComparison.Ordinal);
        int start = document.IndexOf(VersionLabel, StringComparison.Ordinal);
        if (start < 0 || start > end)
        {
            throw new InvalidDataException("The deck viewer has no build version.");
        }

        start += VersionLabel.Length;
        return document[start..document.IndexOf('\n', start)].TrimEnd();
    }

    private static string Load()
    {
        using Stream stream = typeof(DeckViewerResource).Assembly.GetManifestResourceStream(FileName) ?? throw new InvalidOperationException("The deck viewer is not embedded.");
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: false);
        return reader.ReadToEnd();
    }
}
