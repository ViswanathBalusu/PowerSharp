// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Ai;
using PowerSharp.Import.Markdown.Agent;
using PowerSharp.Provenance.Agent;

namespace PowerSharp.Mcp.Server;

/// <summary>
/// The tools of spec 40 section 12 on the server (FR-ENH-902). They are the tools of <see cref="PowerSharpTools"/>, so their schemas, annotations and errors are the same everywhere; what
/// this adds are the services that the server has and PowerSharp.Ai does not reference. None of the tools takes a path, so no file is opened that the sandbox did not open:
/// decks are named by their handles, and Markdown is read without a resolver for its pictures.
/// </summary>
internal static class EnhancementMcpTools
{
    /// <summary>Turns the report and enhancement tools on, and keeps the services that the host set.</summary>
    internal static ToolsetOptions Include(ToolsetOptions options)
    {
        return options with
        {
            IncludeReportTools = true,
            IncludeEnhancementTools = true,
            MarkdownImporter = options.MarkdownImporter
                ?? (static (markdown, template, splitOn, findDeck, keepDeck, cancellationToken) =>
                    ImportMarkdownOperation.RunAsync(markdown, template, splitOn, findDeck, keepDeck, cancellationToken: cancellationToken)),
            ProvenanceReader = options.ProvenanceReader ?? (static presentation => ReadProvenanceTool.Run(presentation)),
        };
    }
}
