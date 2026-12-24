// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Agents;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentServer.Api;

/// <summary>A finding. The title is text of the server; the message can quote the deck.</summary>
/// <param name="RuleId">The code of the rule.</param>
/// <param name="Severity">How bad it is.</param>
/// <param name="Ref">The element that it is about.</param>
/// <param name="Title">What the rule is about.</param>
/// <param name="Message">What was found.</param>
/// <param name="SuggestedOps">The operations that fix it, for <see cref="LintResource.DeckVersion"/>.</param>
internal sealed record FindingResource(string RuleId, DiagnosticSeverity Severity, string Ref, string Title, string Message, IReadOnlyList<JsonElement> SuggestedOps)
{
    internal static FindingResource Of(LintItem item, OperationRegistry registry)
    {
        LintFinding finding = item.Finding;
        JsonElement[] operations = finding.SuggestedOps.Count == 0
            ? []
            : [.. JsonElement.Parse(finding.ToJson(registry)).GetProperty("suggestedOps").EnumerateArray()];
        return new FindingResource(finding.RuleId, finding.Severity, finding.Ref.ToString(), item.Title, finding.Message, operations);
    }
}

internal sealed record LintResource(long DeckVersion, int Total, LintCounts Counts, bool IsIncomplete, IReadOnlyList<FindingResource> Findings);

internal sealed record ChangeOriginResource(ChangeOriginKind Kind, ChangeChannel Channel, string? RunId);

/// <summary>A change. The kinds are for a front end that has words of its own; the summary says the same in English.</summary>
internal sealed record ChangeResource(
    long Sequence,
    DateTimeOffset Time,
    ChangeOriginResource Origin,
    long VersionBefore,
    long VersionAfter,
    IReadOnlyList<ChangeKind> Kinds,
    string Summary,
    IReadOnlyList<string> Slides,
    ChangeStatus Status,
    int? UndoSteps,
    int? Snapshot)
{
    internal static ChangeResource Of(ChangeEntry change)
    {
        return new ChangeResource(
            change.Sequence,
            change.Time,
            new ChangeOriginResource(change.Origin, change.Channel, change.RunId),
            change.VersionBefore,
            change.VersionAfter,
            change.Kinds,
            change.Summary,
            [.. change.Slides.Select(static slide => slide.ToString())],
            change.Status,
            change.UndoSteps,
            change.Snapshot);
    }
}

internal sealed record ChangeListResource(long DeckVersion, int Total, IReadOnlyList<ChangeResource> Changes);

/// <summary>An image inside of a JSON document. The two images of a comparison come together, because a change between two requests would make them of different decks.</summary>
internal sealed record ImageResource(string MediaType, int Width, int Height, ReadOnlyMemory<byte> Data)
{
    internal static ImageResource? Of(SlideImage? image)
    {
        return image is null ? null : new ImageResource(image.MediaType, image.Width, image.Height, image.Data);
    }
}

internal sealed record SlideDiffResource(string Slide, long DeckVersion, bool IsSame, IReadOnlyList<string> Changed, ImageResource? Before, ImageResource? After);

internal sealed record SnapshotResource(int Number, DateTimeOffset CreatedAt, SnapshotReason Reason, int SlideCount, string? Name, string? RunId)
{
    internal static SnapshotResource Of(WorkspaceSnapshot snapshot)
    {
        return new SnapshotResource(snapshot.Number, snapshot.CreatedAt, snapshot.Reason, snapshot.SlideCount, snapshot.Name, snapshot.RunId);
    }
}

internal sealed record SnapshotList(IReadOnlyList<SnapshotResource> Snapshots);

internal sealed record RestoreRequest(long? IfMatchVersion = null);
