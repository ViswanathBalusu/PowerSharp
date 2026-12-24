// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Agents;

/// <summary>
/// The shared state of a workspace: a small document that tells any front end what there is to show (spec 41 section 5.2, FR-AGT-070). The host owns it; no client
/// changes it.
/// </summary>
/// <remarks>
/// It holds no content of the deck but its title and the titles of the slides (FR-AGT-073). A state is immutable: a change makes a new one with the next
/// <see cref="Seq"/>. The JSON Schema is published as <c>agent-ui-state</c>.
/// </remarks>
public sealed record AgentUiState
{
    /// <summary>Gets the version of the form of the document, which is 1.</summary>
    public int SchemaVersion { get; init; } = 1;

    /// <summary>
    /// Gets the number of the state. It increases by one with every update, and is the <see cref="WorkspaceEvent.Sequence"/> of the event that brings the update. The
    /// first number of a workspace that comes into memory is not 1: it is above every number that the workspace had before.
    /// </summary>
    public required long Seq { get; init; }

    /// <summary>Gets the workspace and its deck.</summary>
    public required WorkspaceSummary Workspace { get; init; }

    /// <summary>Gets the slides, in the order of the deck.</summary>
    public IReadOnlyList<SlideSummary> Slides { get; init; } = [];

    /// <summary>Gets the run that runs or waits, or the last one that ended since the workspace was loaded, or <see langword="null"/>.</summary>
    public RunSummary? Run { get; init; }

    /// <summary>Gets the open questions to a person.</summary>
    public IReadOnlyList<InteractionSummary> Interactions { get; init; } = [];

    /// <summary>Gets what lint found in the deck.</summary>
    public required LintSummary Lint { get; init; }

    /// <summary>Gets the files that were made from the deck and can be downloaded, the oldest first.</summary>
    public IReadOnlyList<ArtifactSummary> Artifacts { get; init; } = [];

    /// <summary>Gets the plan that the agent shows, or <see langword="null"/>.</summary>
    public PlanSummary? Plan { get; init; }

    /// <summary>Gets what the running run changed last, or <see langword="null"/> when no run is active or it has changed nothing (FR-AGT-075).</summary>
    public StateFocus? Focus { get; init; }

    /// <summary>Returns the document as compact JSON. The same state always gives the same text, whatever the culture and the platform.</summary>
    /// <returns>The JSON text.</returns>
    public string ToJson()
    {
        return AgentUiStateJson.ToJson(this);
    }
}

/// <summary>What the shared state tells about a workspace and its deck.</summary>
/// <param name="Id">The ID of the workspace.</param>
/// <param name="Title">The title of the workspace.</param>
/// <param name="Version">The version of the deck. It starts again when the deck is loaded again.</param>
/// <param name="Etag">The tag of the deck at this version.</param>
/// <param name="SlideSize">The size of the slides.</param>
/// <param name="CanUndo">Whether the newest change can be undone.</param>
/// <param name="CanRedo">Whether a change that was undone can be made again.</param>
/// <param name="Saved">Whether every change is in the store.</param>
/// <param name="Error"><c>PSA4114</c> when the deck could not be saved, or <see langword="null"/>.</param>
public sealed record WorkspaceSummary(
    string Id, string Title, long Version, string Etag, SlideDimensions SlideSize, bool CanUndo, bool CanRedo, bool Saved, string? Error);

/// <summary>The size of the slides of a deck.</summary>
/// <param name="WidthEmu">The width in English metric units, of which 914,400 are one inch.</param>
/// <param name="HeightEmu">The height in English metric units.</param>
public sealed record SlideDimensions(long WidthEmu, long HeightEmu);

/// <summary>A slide in the shared state.</summary>
public sealed record SlideSummary
{
    /// <summary>Gets the ref of the slide.</summary>
    public required ElementRef Ref { get; init; }

    /// <summary>Gets the place of the slide in the deck, from 1.</summary>
    public required int Index { get; init; }

    /// <summary>Gets the title on one line, at most 200 characters, or <see langword="null"/> when the slide has none. It is text of the deck.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Title { get; init; }

    /// <summary>Gets a value indicating whether the slide is left out of the show.</summary>
    public required bool Hidden { get; init; }

    /// <summary>Gets the name of the layout, or <see langword="null"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Layout { get; init; }

    /// <summary>
    /// Gets the version of the deck at the last change that affected the slide (FR-AGT-053). An image of the slide is good as long as the slide has the same.
    /// </summary>
    public required long Rev { get; init; }

    /// <summary>Gets the number of findings on the slide.</summary>
    public required LintCounts Lint { get; init; }
}

/// <summary>A number of lint findings by severity.</summary>
/// <param name="Error">The errors.</param>
/// <param name="Warning">The warnings.</param>
/// <param name="Info">The remarks.</param>
public sealed record LintCounts(int Error, int Warning, int Info);

/// <summary>What lint found in the deck (FR-AGT-073).</summary>
/// <param name="Counts">The number of all findings, also of those that are not in <paramref name="Top"/>.</param>
/// <param name="Truncated">Whether there are more findings than <paramref name="Top"/> holds, or lint could not check everything.</param>
/// <param name="Top">The findings: errors first, then warnings and remarks, each in the order of the deck.</param>
public sealed record LintSummary(LintCounts Counts, bool Truncated, IReadOnlyList<LintEntry> Top);

/// <summary>A lint finding in the shared state.</summary>
/// <param name="Code">The code of the rule, for example <c>PSL3820</c>.</param>
/// <param name="Severity">The severity.</param>
/// <param name="Ref">The element that the finding is about.</param>
/// <param name="Message">The text of the code from the catalog. It has no text of the deck.</param>
public sealed record LintEntry(string Code, DiagnosticSeverity Severity, ElementRef Ref, string Message);

/// <summary>A run in the shared state.</summary>
/// <param name="Id">The ID of the run.</param>
/// <param name="ThreadId">The thread of the run.</param>
/// <param name="State">Where the run is.</param>
/// <param name="Channel">The door through which it was started.</param>
/// <param name="StartedAt">When it was started.</param>
/// <param name="Usage">What it has used so far.</param>
/// <param name="Versions">The versions of the deck that the run made, in order.</param>
public sealed record RunSummary(
    string Id, string ThreadId, RunState State, ChangeChannel Channel, DateTimeOffset StartedAt, RunUsage Usage, IReadOnlyList<long> Versions)
{
    /// <summary>Gets a value indicating whether the run runs or waits for an answer.</summary>
    [JsonIgnore]
    public bool IsActive => State is RunState.Running or RunState.Waiting;
}

/// <summary>What a run has used.</summary>
/// <param name="ModelCalls">The calls of the model.</param>
/// <param name="ToolCalls">The calls of tools.</param>
/// <param name="InputTokens">The tokens that the model read, as far as the chat client reports them.</param>
/// <param name="OutputTokens">The tokens that the model wrote, as far as the chat client reports them.</param>
public sealed record RunUsage(int ModelCalls = 0, int ToolCalls = 0, long InputTokens = 0, long OutputTokens = 0)
{
    /// <summary>Gets how many milliseconds the run took, without the time in which it waited for a person, or <see langword="null"/> while it is not over.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? DurationMs { get; init; }
}

/// <summary>An open question to a person in the shared state. The question itself comes with the event of the run, not here.</summary>
/// <param name="Id">The ID of the interaction.</param>
/// <param name="Kind">What is asked.</param>
/// <param name="Title">The title, which the host wrote.</param>
/// <param name="ExpiresAt">When the run stops to wait.</param>
public sealed record InteractionSummary(string Id, InteractionKind Kind, string Title, DateTimeOffset ExpiresAt)
{
    /// <summary>Gets the tool call that waits for the answer, or <see langword="null"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ToolCallId { get; init; }
}

/// <summary>A file for download in the shared state.</summary>
/// <param name="Id">The ID of the artifact.</param>
/// <param name="Name">The name of the file, for people.</param>
/// <param name="MediaType">The media type.</param>
/// <param name="Size">The number of bytes.</param>
public sealed record ArtifactSummary(string Id, string Name, string MediaType, long Size)
{
    /// <summary>Gets the version of the deck from which the file was made, or <see langword="null"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? Version { get; init; }
}

/// <summary>The steps that the agent says it will take. They are for people to read and have no effect.</summary>
/// <param name="Steps">The steps, at most 12.</param>
public sealed record PlanSummary(IReadOnlyList<PlanStep> Steps);

/// <summary>A step of a plan.</summary>
/// <param name="Text">What the step is, in the words of the agent.</param>
/// <param name="Status">How far it is.</param>
public sealed record PlanStep(string Text, PlanStepStatus Status);

/// <summary>How far a step of a plan is.</summary>
public enum PlanStepStatus
{
    /// <summary>It has not begun.</summary>
    Pending = 0,

    /// <summary>The agent works on it.</summary>
    Active = 1,

    /// <summary>It is finished.</summary>
    Done = 2,
}

/// <summary>What the running run changed last.</summary>
/// <param name="Slide">The slide.</param>
/// <param name="Refs">The elements on the slide that the change created or altered, at most 20.</param>
public sealed record StateFocus(ElementRef Slide, IReadOnlyList<ElementRef> Refs);
