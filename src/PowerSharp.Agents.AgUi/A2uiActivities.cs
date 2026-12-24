// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace PowerSharp.Agents.AgUi;

/// <summary>
/// Sends the surfaces of the host to a client that asked for them (FR-AGT-215), in the way that spec 41 section 6.6 defines, because neither AG-UI nor A2UI defines one. A surface
/// says nothing that the other events do not say: a client that skips it still works.
/// </summary>
internal sealed class A2uiActivities
{
    /// <summary>The type of the activities.</summary>
    internal const string ActivityType = "powersharp:a2ui";

    private const string OutlineTool = "build_from_outline";
    private const int MaxOutline = 1_000_000;

    // The arguments of the calls that build from an outline, as far as they have come.
    private readonly Dictionary<string, StringBuilder> _outlines = new(StringComparer.Ordinal);

    /// <summary>Tells whether a request asks for surfaces and names a catalog that they use.</summary>
    internal static bool IsWanted(JsonElement root)
    {
        return root.TryGetProperty("forwardedProps"u8, out JsonElement forwarded)
            && forwarded.ValueKind == JsonValueKind.Object
            && forwarded.TryGetProperty(RunAgentInputReader.PowerSharp, out JsonElement own)
            && own.ValueKind == JsonValueKind.Object
            && own.TryGetProperty("a2ui"u8, out JsonElement catalogs)
            && catalogs.ValueKind == JsonValueKind.Array
            && catalogs.EnumerateArray().Any(static id => id.ValueKind == JsonValueKind.String && id.ValueEquals(A2uiSurface.BasicCatalogId));
    }

    /// <summary>Gets the report that belongs to an event, or <see langword="null"/>.</summary>
    internal AgUiEvent? Map(AgentEvent item)
    {
        switch (item)
        {
            case ToolCallStarted { ToolName: OutlineTool } call:
                _outlines[call.ToolCallId] = new StringBuilder();
                return null;
            case ToolCallArgs call when _outlines.TryGetValue(call.ToolCallId, out StringBuilder? arguments) && arguments.Length + call.Delta.Length <= MaxOutline:
                _ = arguments.Append(call.Delta);
                return null;
            case ToolCallEnded call when _outlines.Remove(call.ToolCallId, out StringBuilder? arguments):
                return ReadOutline(arguments.ToString()) is { } outline ? Write(A2uiSurface.OfOutline(call.ToolCallId, outline)) : null;
            case ArtifactCreated created:
                return Write(A2uiSurface.OfExport(created.Artifact));
            default:
                return null;
        }
    }

    /// <summary>Gets what belongs before the last event of a segment: the forms for its questions, or the findings on the deck that the agent has finished.</summary>
    /// <param name="last">The last event.</param>
    /// <param name="lint">The findings, or <see langword="null"/> when the agent has not finished.</param>
    internal static IEnumerable<AgUiEvent> End(AgentEvent last, LintSummary? lint)
    {
        if (last is RunFinished { Outcome: RunOutcome.Waiting } waiting)
        {
            return waiting.Interactions.Select(interaction => Write(A2uiSurface.OfInteraction(interaction)));
        }

        return lint is { Counts: { } counts } && counts.Error + counts.Warning + counts.Info > 0 ? [Write(A2uiSurface.OfLint(last.RunId + "_lint", lint))] : [];
    }

    private static ActivitySnapshotEvent Write(A2uiSurface surface)
    {
        // The IDs of the surfaces are those of the host for a question, a file, a call or a run, so this one is new as well.
        return new ActivitySnapshotEvent(
            surface.SurfaceId + "_a2ui", ActivityType, Replace: true, new SurfaceContent(surface.SurfaceId, surface.InteractionId, surface.PlainText, surface.Messages));
    }

    // The model wrote it, and the tool says what is wrong with it.
    private static JsonElement? ReadOutline(string arguments)
    {
        try
        {
            var root = JsonElement.Parse(arguments);
            return root.ValueKind == JsonValueKind.Object && root.TryGetProperty("outline"u8, out JsonElement outline) && outline.ValueKind == JsonValueKind.Object ? outline : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
