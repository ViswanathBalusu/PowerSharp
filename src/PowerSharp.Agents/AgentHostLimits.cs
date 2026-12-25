// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Primitives;

namespace PowerSharp.Agents;

/// <summary>
/// The bounds of an <c>AgentHost</c> on sizes, counts and times (spec 41 section 8). A request that would go beyond one fails; the host never drops work without
/// telling. The limits for reading a deck are those of <see cref="AgentHostOptions.Session"/>.
/// </summary>
public sealed record AgentHostLimits : OptionsBase
{
    internal const string DurationMessage = "The value must be a duration above zero that a timer can wait for, or Timeout.InfiniteTimeSpan.";

    /// <summary>Gets the defaults.</summary>
    public static AgentHostLimits Default { get; } = new();

    /// <summary>Gets the most messages that a thread keeps (FR-AGT-505).</summary>
    public int MaxMessagesPerThread { get; init; } = 2_000;

    /// <summary>Gets the most threads of a workspace (FR-AGT-505).</summary>
    public int MaxThreadsPerWorkspace { get; init; } = 50;

    /// <summary>Gets the most bytes of a deck that a workspace is made from (FR-AGT-164).</summary>
    public long MaxDeckUploadBytes { get; init; } = 512L * 1024 * 1024;

    /// <summary>Gets the most bytes of an uploaded image or source document (FR-AGT-164).</summary>
    public long MaxFileUploadBytes { get; init; } = 25L * 1024 * 1024;

    /// <summary>Gets the most uploaded files of a workspace (FR-AGT-164).</summary>
    public int MaxUploadsPerWorkspace { get; init; } = 20;

    /// <summary>Gets how many files a principal may upload at the same time. Each one fills a temporary file until it is checked.</summary>
    public int MaxConcurrentUploads { get; init; } = 4;

    /// <summary>Gets the most bytes that the artifacts of a workspace take together (FR-AGT-505).</summary>
    public long MaxArtifactBytesPerWorkspace { get; init; } = 2L * 1024 * 1024 * 1024;

    /// <summary>Gets how long one export may take. The default is 5 minutes; <see cref="Timeout.InfiniteTimeSpan"/> stands for no end. The deck cannot be changed in the meantime.</summary>
    public TimeSpan MaxExportTime { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>Gets the most snapshots of a workspace; the oldest goes first (FR-AGT-030).</summary>
    public int MaxSnapshotsPerWorkspace { get; init; } = 20;

    /// <summary>
    /// Gets the most bytes of the operation log of a workspace (FR-AGT-054). When there are more, the oldest entries go; the numbers of the others stay, so the gap can be seen.
    /// </summary>
    public long MaxOperationLogBytes { get; init; } = 32L * 1024 * 1024;

    /// <summary>Gets how many events of a workspace are kept for a subscriber that comes back (FR-AGT-052).</summary>
    public int MaxRetainedWorkspaceEvents { get; init; } = 1_000;

    /// <summary>
    /// Gets how many bytes of events of a workspace are kept for a subscriber that comes back. The oldest events go when there are more of them than this or than
    /// <see cref="MaxRetainedWorkspaceEvents"/>; a subscriber that needs one of them gets the whole state.
    /// </summary>
    public long MaxRetainedWorkspaceBytes { get; init; } = 4L * 1024 * 1024;

    /// <summary>
    /// Gets the most workspaces of a principal, whichever door makes them: an AG-UI request with a new thread makes one, too (FR-AGT-204, FR-AGT-358). There is no bound by
    /// default. A host that strangers can reach should set one.
    /// </summary>
    public int MaxWorkspacesPerPrincipal { get; init; } = int.MaxValue;

    /// <summary>Gets how many events of a run are kept for a subscriber that comes back (FR-AGT-104).</summary>
    public int MaxRetainedRunEvents { get; init; } = 2_000;

    /// <summary>
    /// Gets how many bytes of events of a run are kept for a subscriber that comes back. The oldest events go when there are more of them than this or than
    /// <see cref="MaxRetainedRunEvents"/>; a subscriber that needs one of them gets the whole state and goes on from there.
    /// </summary>
    public long MaxRetainedRunBytes { get; init; } = 8L * 1024 * 1024;

    /// <summary>
    /// Gets the most bytes of one answer of a model: its text, its reasoning and the arguments of its tool calls. A run whose model writes more ends with <c>PSA4108</c>,
    /// whether the chat client reports its usage or not.
    /// </summary>
    public long MaxModelAnswerBytes { get; init; } = 4L * 1024 * 1024;

    /// <summary>Gets how many events wait for a slow subscriber before it is disconnected (FR-AGT-510).</summary>
    public int MaxQueuedEvents { get; init; } = 1_000;

    /// <summary>Gets how many bytes of events wait for a slow subscriber before it is disconnected (FR-AGT-510).</summary>
    public long MaxQueuedBytes { get; init; } = 4L * 1024 * 1024;

    /// <summary>Gets the most lint findings in the shared state (FR-AGT-073).</summary>
    public int MaxLintFindings { get; init; } = 50;

    /// <summary>Gets the most pixels of a slide image that a client asks for (FR-AGT-160).</summary>
    public long MaxCanvasPixels { get; init; } = 4_000_000;

    /// <summary>Gets the most bytes of a request without its uploads (FR-AGT-504).</summary>
    public long MaxRequestBytes { get; init; } = 4L * 1024 * 1024;

    /// <summary>Gets the most messages of a request (FR-AGT-504).</summary>
    public int MaxRequestMessages { get; init; } = 500;

    /// <summary>Gets the deepest nesting of the JSON of a request (FR-AGT-504).</summary>
    public int MaxJsonDepth { get; init; } = 64;

    /// <summary>Gets the most bytes of one text in the JSON of a request, as it is written there (FR-AGT-504).</summary>
    public int MaxJsonStringBytes { get; init; } = 1024 * 1024;

    /// <summary>Gets the most items of an array, and members of an object, in the JSON of a request (FR-AGT-504).</summary>
    public int MaxJsonArrayItems { get; init; } = 10_000;

    /// <summary>Gets the most bytes that the descriptions and values of <see cref="RunRequest.Context"/> take together (FR-AGT-220).</summary>
    public int MaxClientContextBytes { get; init; } = 8 * 1024;

    /// <summary>Gets the most tools that a client brings to a run (FR-AGT-107).</summary>
    public int MaxClientTools { get; init; } = 32;

    /// <summary>Gets the most bytes that the descriptions and schemas of <see cref="RunRequest.ClientTools"/> take together (FR-AGT-107).</summary>
    public int MaxClientToolBytes { get; init; } = 64 * 1024;

    /// <summary>Gets the most bytes of one result of a tool of the client (FR-AGT-107). <see cref="AgentHostOptions.Tools"/> bounds its tokens, too.</summary>
    public int MaxClientToolResultBytes { get; init; } = 256 * 1024;

    /// <summary>Gets how long after the last change a workspace is saved (FR-AGT-027). The default is 5 seconds.</summary>
    public TimeSpan SaveDelay { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Gets how long nobody uses a workspace before it leaves the memory (FR-AGT-028); its undo history is lost with that. The default is 30 minutes; <see cref="Timeout.InfiniteTimeSpan"/> stands for no end.</summary>
    public TimeSpan IdleUnloadTime { get; init; } = TimeSpan.FromMinutes(30);

    /// <summary>Gets how long a run waits for the answer of a person (FR-AGT-133). The default is 30 minutes; <see cref="Timeout.InfiniteTimeSpan"/> stands for no end.</summary>
    public TimeSpan InteractionTimeout { get; init; } = TimeSpan.FromMinutes(30);

    /// <summary>Gets how long a run goes on that nobody listens to (FR-AGT-104). The default is 10 minutes; <see cref="Timeout.InfiniteTimeSpan"/> stands for no end.</summary>
    public TimeSpan SubscriberTimeout { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>Gets how long an artifact is kept (FR-AGT-167). The default is 7 days; <see cref="Timeout.InfiniteTimeSpan"/> stands for no end.</summary>
    public TimeSpan ArtifactRetention { get; init; } = TimeSpan.FromDays(7);

    /// <inheritdoc/>
    public override void Validate()
    {
        RequireAtLeast(MaxMessagesPerThread, 1, nameof(MaxMessagesPerThread));
        RequireAtLeast(MaxThreadsPerWorkspace, 1, nameof(MaxThreadsPerWorkspace));
        RequireAtLeast(MaxWorkspacesPerPrincipal, 1, nameof(MaxWorkspacesPerPrincipal));
        RequireAtLeast(MaxDeckUploadBytes, 1, nameof(MaxDeckUploadBytes));
        RequireAtLeast(MaxFileUploadBytes, 1, nameof(MaxFileUploadBytes));
        RequireAtLeast(MaxUploadsPerWorkspace, 1, nameof(MaxUploadsPerWorkspace));
        RequireAtLeast(MaxConcurrentUploads, 1, nameof(MaxConcurrentUploads));
        RequireAtLeast(MaxArtifactBytesPerWorkspace, 1, nameof(MaxArtifactBytesPerWorkspace));
        RequireAtLeast(MaxSnapshotsPerWorkspace, 0, nameof(MaxSnapshotsPerWorkspace));
        RequireAtLeast(MaxOperationLogBytes, 1, nameof(MaxOperationLogBytes));
        RequireAtLeast(MaxRetainedWorkspaceEvents, 1, nameof(MaxRetainedWorkspaceEvents));
        RequireAtLeast(MaxRetainedWorkspaceBytes, 1, nameof(MaxRetainedWorkspaceBytes));
        RequireAtLeast(MaxRetainedRunEvents, 1, nameof(MaxRetainedRunEvents));
        RequireAtLeast(MaxRetainedRunBytes, 1, nameof(MaxRetainedRunBytes));
        RequireAtLeast(MaxModelAnswerBytes, 1, nameof(MaxModelAnswerBytes));
        RequireAtLeast(MaxQueuedEvents, 1, nameof(MaxQueuedEvents));
        RequireAtLeast(MaxQueuedBytes, 1, nameof(MaxQueuedBytes));
        RequireAtLeast(MaxLintFindings, 0, nameof(MaxLintFindings));
        RequireAtLeast(MaxCanvasPixels, 1, nameof(MaxCanvasPixels));
        RequireAtLeast(MaxRequestBytes, 1, nameof(MaxRequestBytes));
        RequireAtLeast(MaxRequestMessages, 1, nameof(MaxRequestMessages));
        RequireAtLeast(MaxJsonDepth, 1, nameof(MaxJsonDepth));
        RequireAtLeast(MaxJsonStringBytes, 1, nameof(MaxJsonStringBytes));
        RequireAtLeast(MaxJsonArrayItems, 1, nameof(MaxJsonArrayItems));
        RequireAtLeast(MaxClientContextBytes, 0, nameof(MaxClientContextBytes));
        RequireAtLeast(MaxClientTools, 1, nameof(MaxClientTools));
        RequireAtLeast(MaxClientToolBytes, 1, nameof(MaxClientToolBytes));
        RequireAtLeast(MaxClientToolResultBytes, 1, nameof(MaxClientToolResultBytes));
        if (SaveDelay == Timeout.InfiniteTimeSpan)
        {
            ThrowInvalid(nameof(SaveDelay), "A workspace must be saved some time after a change.");
        }

        RequireDuration(SaveDelay, nameof(SaveDelay));
        RequireDuration(IdleUnloadTime, nameof(IdleUnloadTime));
        RequireDuration(InteractionTimeout, nameof(InteractionTimeout));
        RequireDuration(SubscriberTimeout, nameof(SubscriberTimeout));
        RequireDuration(ArtifactRetention, nameof(ArtifactRetention));
        RequireDuration(MaxExportTime, nameof(MaxExportTime));
    }

    /// <summary>Tells whether a value is a time that a timer can wait for, or no end.</summary>
    internal static bool IsDuration(TimeSpan value)
    {
        return value == Timeout.InfiniteTimeSpan || (value > TimeSpan.Zero && value.TotalMilliseconds <= uint.MaxValue - 1);
    }

    private static void RequireDuration(TimeSpan value, string name)
    {
        if (!IsDuration(value))
        {
            ThrowInvalid(name, DurationMessage);
        }
    }
}
