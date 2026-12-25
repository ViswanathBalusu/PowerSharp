// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Formats;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Vision;

namespace PowerSharp.Ai;

/// <summary>What the MCP server shows as resources: whole views and plain slide images. Unlike the results of tools they have no token budget.</summary>
internal static class PresentationResources
{
    internal static IReadOnlyList<string> SchemaNames => AgentSchemas.Names;

    internal static bool TryGetSchema(string name, [NotNullWhen(true)] out string? schema)
    {
        return AgentSchemas.TryGetText(name, out schema);
    }

    /// <summary>The format that an extension names, or <see cref="DocumentFormat.Unknown"/>.</summary>
    internal static DocumentFormat FormatOfPath(string path)
    {
        return FormatTable.FromExtension(path);
    }

    /// <summary>Reads the image of a slide, or the view of the deck when no slide is named.</summary>
    internal static async ValueTask<ToolOutcome> ReadAsync(ToolsetOptions options, DeckHandle deck, string? slide, string? detail, CancellationToken cancellationToken)
    {
        try
        {
            return await options.Session!.UseAsync(deck, open => slide is null ? View(open, detail) : Image(open, slide, options, cancellationToken), cancellationToken).ConfigureAwait(false);
        }
        catch (DeckNotOpenException)
        {
            return ToolOutcome.Failure(ToolError.NoDeck(deck.ToString()));
        }
    }

    /// <summary>Reads the deck as one JSON document, with its pictures when all of it stays within a number of bytes.</summary>
    internal static async ValueTask<ToolOutcome> ReadCodeAsync(PresentationSession session, DeckHandle deck, int maxBytes, CancellationToken cancellationToken)
    {
        try
        {
            return await session.UseAsync(
                deck,
                open => ExportDeckAsCodeTool.Run(open.Presentation, maxBytes) is { Deck: { } code }
                    ? new ToolOutcome(code.Json)
                    : ToolOutcome.Failure(ToolError.Of(ToolError.LimitExceeded, "The deck is too large to be read as code.")),
                cancellationToken).ConfigureAwait(false);
        }
        catch (DeckNotOpenException)
        {
            return ToolOutcome.Failure(ToolError.NoDeck(deck.ToString()));
        }
    }

    private static ToolOutcome View(OpenDeck deck, string? detail)
    {
        DetailLevel level = detail switch
        {
            "outline" => DetailLevel.Outline,
            "layout" => DetailLevel.Layout,
            "style" => DetailLevel.Style,
            "full" => DetailLevel.Full,
            _ => DetailLevel.Content,
        };
        var describe = new DescribeOptions(level) { Layout = level >= DetailLevel.Layout ? new RenderingLayoutProvider(deck.Measurement) : null };
        return new ToolOutcome(deck.Presentation.Describe(describe).ToJson());
    }

    private static ToolOutcome Image(OpenDeck deck, string slide, ToolsetOptions options, CancellationToken cancellationToken)
    {
        if (!ElementRef.TryParse(slide, out ElementRef? reference, out _)
            || !RefResolver.Default.TryResolve(deck.Presentation, reference, out object? node, out _)
            || node is not Slide target)
        {
            return ToolOutcome.Failure(ToolError.UnknownRef(string.Empty, slide, null));
        }

        VisionImage image = target.RenderForVision(new VisionRenderOptions { Marks = false, MaxPixels = RenderSlideTool.PixelsOf(null, options) }, cancellationToken);
        return new ToolOutcome("{}") { Images = [new DataContent(image.Data, image.MediaType)] };
    }
}
